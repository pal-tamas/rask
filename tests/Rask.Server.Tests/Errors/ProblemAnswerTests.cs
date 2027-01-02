using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Core.Diagnostics;
using Rask.Server.Tests.App;
using Rask.Wire;

namespace Rask.Server.Tests.Errors;

// Errors by default: a request that is not a page — a minimal endpoint here — answers a problem document when it
// throws, on a host wired by hand with AddRask and MapRask and on RaskApp. A fault says nothing of itself and
// carries the reference the error page would show for it; a refusal says its own sentence.
[Collection(RaskAppCollection.Name)]
public sealed class ProblemAnswerTests
{
    private const string Secret = "Server=db.internal;Password=hunter2";
    private const string Closed = "The invoice is already closed.";
    private const string Taken = "That invoice number is taken.";

    [Fact]
    public async Task A_fault_on_an_endpoint_is_a_500_problem_with_no_word_of_the_exception_and_the_error_pages_reference()
    {
        var thrown = new InvalidOperationException(Secret);
        await using var app = await HandWired(thrown);

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(HttpStatusCode.InternalServerError, answer.Status);
        Assert.Equal("application/problem+json", answer.MediaType);
        Assert.DoesNotContain("hunter2", answer.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", answer.Body, StringComparison.Ordinal);
        Assert.False(answer.Json.TryGetProperty("detail", out _));
        Assert.Equal(500, answer.Json.GetProperty("status").GetInt32());
        Assert.Equal(ErrorReference.Of(thrown), answer.Json.GetProperty("reference").GetString());
    }

    [Fact]
    public async Task A_refusal_on_an_endpoint_is_a_400_problem_whose_detail_is_its_message()
    {
        await using var app = await HandWired(new TestRefusal(Closed));

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(HttpStatusCode.Conflict, answer.Status);
        Assert.Equal(Closed, answer.Json.GetProperty("detail").GetString());
        Assert.False(answer.Json.TryGetProperty("reference", out _));
        Assert.False(answer.Json.TryGetProperty("errors", out _));
    }

    [Fact]
    public async Task A_refusal_that_names_its_fields_carries_them_in_errors()
    {
        await using var app = await HandWired(new FieldsRefused([new FieldFailure("That number is taken.", ["Year", "Number"])]));

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.Status);
        Assert.Equal("That number is taken.", answer.Json.GetProperty("detail").GetString());
        var errors = answer.Json.GetProperty("errors");
        Assert.Equal("That number is taken.", errors.GetProperty("Year")[0].GetString());
        Assert.Equal("That number is taken.", errors.GetProperty("Number")[0].GetString());
    }

    [Fact]
    public async Task A_field_refused_in_one_line_is_a_422_problem_with_its_sentence_under_that_field()
    {
        await using var app = await HandWired(Running(static () => Renumber(number: 7)));

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, answer.Status);
        Assert.Equal(Taken, answer.Json.GetProperty("detail").GetString());
        var errors = answer.Json.GetProperty("errors");
        Assert.Equal(Taken, Assert.Single(errors.GetProperty("Number").EnumerateArray()).GetString());
        Assert.Single(errors.EnumerateObject());
    }

    [Fact]
    public async Task A_row_refused_in_one_line_is_a_409_problem_whose_detail_is_its_sentence()
    {
        await using var app = await HandWired(Running(static () => Conflict.When(true, Closed)));

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(HttpStatusCode.Conflict, answer.Status);
        Assert.Equal(Closed, answer.Json.GetProperty("detail").GetString());
        Assert.False(answer.Json.TryGetProperty("errors", out _));
    }

    public static TheoryData<Exception, int> RasksOwn => new()
    {
        { new RowMissing("No such invoice: 42."), 404 },
        { new TestRefusal(Closed), 409 },
        { new FieldsRefused([new RequestValidationError("Name", "Required.")]), 422 },
        { new NotAdmitted("Admins only.", isAuthenticated: true), 403 },
        { new NotAdmitted("Sign in first.", isAuthenticated: false), 401 },
        { new BadHttpRequestException("Malformed.", StatusCodes.Status400BadRequest), 400 },
        { new TimeoutException(Secret), 500 },
        { new AggregateException(new NotAdmitted("Admins only.", isAuthenticated: true)), 403 },
    };

    [Theory]
    [MemberData(nameof(RasksOwn))]
    public async Task Rasks_own_exceptions_answer_their_status_and_anything_else_is_a_500(Exception thrown, int expected)
    {
        await using var app = await HandWired(thrown);

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(expected, (int)answer.Status);
    }

    [Fact]
    public async Task Not_found_on_an_endpoint_is_a_404_problem_whose_detail_is_its_message()
    {
        await using var app = await HandWired(new RowMissing("No such invoice: 42.") { Subject = "Invoice", Key = 42 });

        var answer = await Send(app, HttpMethod.Get, "/external/api/throws");

        Assert.Equal(HttpStatusCode.NotFound, answer.Status);
        Assert.Equal("application/problem+json", answer.MediaType);
        Assert.Equal("No such invoice: 42.", answer.Json.GetProperty("detail").GetString());
        Assert.False(answer.Json.TryGetProperty("reference", out _));
    }

    [Fact]
    public async Task In_development_the_host_leaves_the_exception_to_the_developer_exception_page()
    {
        await using var app = await HandWired(new TestRefusal(Closed), environment: "Development");

        var answer = await Send(app, HttpMethod.Post, "/external/api/throws");

        Assert.Equal(HttpStatusCode.InternalServerError, answer.Status);
        Assert.Contains(Closed, answer.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task On_RaskApp_an_endpoints_refusal_is_a_409_problem_too()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"))
            .MapEndpoints(e => e.MapPost("/external/api/throws", () => Throw(new TestRefusal(Closed))))
            .Build<MinimalApp>();

        var answer = await Kestrel(app, HttpMethod.Post, accept: "application/json");

        Assert.Equal(HttpStatusCode.Conflict, answer.Status);
        Assert.Equal(Closed, answer.Json.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task On_RaskApp_a_browsers_navigation_that_throws_is_still_answered_by_the_error_page()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"))
            .MapEndpoints(e => e.MapGet("/external/api/throws", () => Throw(new InvalidOperationException(Secret))))
            .Build<MinimalApp>();

        var answer = await Kestrel(app, HttpMethod.Get, accept: "text/html,application/xhtml+xml,*/*;q=0.8");

        Assert.Equal("text/html", answer.MediaType);
        Assert.DoesNotContain("hunter2", answer.Body, StringComparison.Ordinal);
    }

    private static IResult Throw(Exception thrown) => throw thrown;

    // A host wired by hand, the way an app adopting Rask has one: AddRask, an endpoint of its own, MapRask.
    // A reader who has left the page cancels the reads made for it; SQL Server says a read cancelled between two rows as a
    // failure of its own.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_read_cancelled_because_its_caller_has_gone_is_no_error_and_a_failed_one_is(bool gone)
    {
        var log = new ErrorLog();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders().AddProvider(log);
        builder.AddRask();
        await using var app = builder.Build();
        app.MapGet("/external/api/reads", (HttpContext context) =>
        {
            if (gone)
            {
                context.RequestAborted = new CancellationToken(canceled: true);
            }

            throw new ReadFailed("Operation cancelled by user.");
        });
        app.MapRask<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var response = await app.GetTestClient().GetAsync("/external/api/reads", TestContext.Current.CancellationToken);

        Assert.Equal(gone ? 499 : 500, (int)response.StatusCode);
        Assert.Equal(gone, log.Errors.IsEmpty);
    }

    private sealed class ReadFailed(string message) : DbException(message);

    // Every entry at Error and above, whoever wrote it.
    private sealed class ErrorLog : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Errors { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Errors.Enqueue(formatter(state, exception));
            }
        }

        public void Dispose()
        {
        }
    }

    private static Task<WebApplication> HandWired(Exception thrown, string environment = "Production") =>
        HandWired(() => Throw(thrown), environment);

    // An endpoint that runs a step and answers nothing of its own.
    private static Func<IResult> Running(Action step) => () =>
    {
        step();
        return Results.NoContent();
    };

    // A step an endpoint runs, refusing as an app's own would: the number given is under its field.
    private static void Renumber(int number) => UnprocessableContent.When(number == 7, () => number, Taken);

    private static async Task<WebApplication> HandWired(Func<IResult> step, string environment = "Production")
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.WebHost.UseTestServer();
        builder.AddRask();
        var app = builder.Build();
        app.MapPost("/external/api/throws", step);
        app.MapGet("/external/api/throws", step);
        app.MapRask<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static async Task<Answer> Send(WebApplication app, HttpMethod method, string path)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Accept.ParseAdd("application/json");
        if (method == HttpMethod.Post)
        {
            request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        }

        using var response = await app.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);
        return await Answer.Read(response);
    }

    private static async Task<Answer> Kestrel(WebApplication app, HttpMethod method, string accept)
    {
        await app.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            using var request = new HttpRequestMessage(method, "/external/api/throws");
            request.Headers.Accept.ParseAdd(accept);
            if (method == HttpMethod.Post)
            {
                request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
            }

            using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);
            return await Answer.Read(response);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
            await app.DisposeAsync();
        }
    }

    private sealed record Answer(HttpStatusCode Status, string? MediaType, string Body, JsonElement Json)
    {
        internal static async Task<Answer> Read(HttpResponseMessage response)
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var mediaType = response.Content.Headers.ContentType?.MediaType;
            var json = mediaType is "application/problem+json" or "application/json"
                ? JsonDocument.Parse(body).RootElement.Clone()
                : default;
            return new Answer(response.StatusCode, mediaType, body, json);
        }
    }
}
