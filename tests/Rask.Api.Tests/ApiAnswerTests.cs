using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Rask.Api.Client;

namespace Rask.Api.Tests;

/// <summary>
///     An <see cref="Api" /> class answers as ASP.NET would: a <c>Post</c> is an action (200, 204 with nothing),
///     <c>[Produces]</c> chooses a string's content type by <c>Accept</c>, an app's <see cref="IProblemDetailsWriter" />
///     writes the refusals it says it can, and JSON is written with the app's <c>JsonOptions</c> encoder — by default
///     every letter as itself.
/// </summary>
public sealed class ApiAnswerTests
{
    private const string Kovacs = "Kovács Árpád";

    [Fact]
    public async Task A_post_answers_200_with_what_it_returns()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = SignInRequest("application/json");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(Encoding.UTF8.GetBytes("\"token for " + Kovacs + "\""), await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_post_that_returns_nothing_answers_204()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };

        using var response = await client.PostAsync("/external/api/ping", null, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Produces_answers_text_plain_as_the_raw_text_when_the_caller_accepts_it()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = SignInRequest("text/plain");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(Encoding.UTF8.GetBytes("token for " + Kovacs), await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("*/*")]
    [InlineData("application/xml")]
    public async Task Produces_answers_text_plain_when_the_caller_states_no_preference_it_can_have(string? accept)
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = SignInRequest(accept);

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("text/plain; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("token for " + Kovacs, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Produces_follows_the_quality_the_caller_gives_each_type()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = SignInRequest(null);
        request.Headers.Accept.ParseAdd("text/plain;q=0.5");
        request.Headers.Accept.ParseAdd("application/json");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal("application/json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
    }

    [Fact]
    public async Task The_generated_client_calls_a_post_and_reads_its_answer()
    {
        await using var app = await StartAsync();
        using var http = new HttpClient { BaseAddress = CallerTests.Address(app) };
        var api = new ApiClient(http, new ApiClientOptions());

        var token = await api.LegacySignIn(Kovacs, "secret", TestContext.Current.CancellationToken);

        Assert.Equal("token for " + Kovacs, token);
    }

    [Fact]
    public async Task The_generated_client_reads_a_text_only_answer_as_its_text()
    {
        await using var app = await StartAsync();
        using var http = new HttpClient { BaseAddress = CallerTests.Address(app) };
        var api = new ApiClient(http, new ApiClientOptions());

        var greeting = await api.Greeting(Kovacs, TestContext.Current.CancellationToken);

        Assert.Equal("Szia, " + Kovacs + "!", greeting);
    }

    [Fact]
    public async Task Json_keeps_every_letter_as_itself_and_escapes_what_html_reads()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };

        var body = await client.GetByteArrayAsync("/external/api/signer", TestContext.Current.CancellationToken);

        Assert.Equal(Encoding.UTF8.GetBytes("{\"name\":\"Kovács Árpád \\u003Cb\\u003E\"}"), body);
    }

    [Fact]
    public async Task Json_takes_the_encoder_the_app_gave_ASP_NET()
    {
        await using var app = await StartAsync(static s => s.ConfigureHttpJsonOptions(static o => o.SerializerOptions.Encoder = JavaScriptEncoder.Default));
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };

        var body = await client.GetStringAsync("/external/api/signer", TestContext.Current.CancellationToken);

        Assert.Equal("{\"name\":\"Kov\\u00E1cs \\u00C1rp\\u00E1d \\u003Cb\\u003E\"}", body);
    }

    [Fact]
    public async Task A_refusal_is_Rask_s_problem_document_with_ASP_NET_s_own_writers_registered()
    {
        await using var app = await StartAsync(static s => s.AddProblemDetails());
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = SignInRequest("application/json", password: "wrong");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.ToString());
        Assert.Equal(
            Encoding.UTF8.GetBytes("{\"type\":\"https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4\",\"status\":403,\"detail\":\"Kovács Árpád may not sign in.\"}"),
            await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_app_s_problem_writer_answers_the_refusal_it_can_write_with_its_own_status_and_body()
    {
        await using var app = await StartAsync(static s => s.AddProblemDetails().AddSingleton<IProblemDetailsWriter, LegacySignInAnswer>());
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = SignInRequest("application/json", password: "wrong");

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("text/plain; charset=utf-8", response.Content.Headers.ContentType?.ToString());
        Assert.Equal("bad credentials", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_refusal_an_app_s_problem_writer_declines_is_still_Rask_s_problem_document()
    {
        await using var app = await StartAsync(static s => s.AddSingleton<IProblemDetailsWriter, LegacySignInAnswer>());
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var body = new StringContent("{\"name\":7}", Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/api/legacy/auth", body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Name", out _));
    }

    [Fact]
    public async Task OpenAPI_says_a_post_answers_200_in_the_types_it_produces()
    {
        await using var app = await StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };

        var document = await client.GetStringAsync("/external/api/openapi.json", TestContext.Current.CancellationToken);

        using var parsed = JsonDocument.Parse(document);
        var post = parsed.RootElement.GetProperty("paths").GetProperty("/api/legacy/auth").GetProperty("post");
        var content = post.GetProperty("responses").GetProperty("200").GetProperty("content");
        Assert.Equal(new[] { "text/plain", "application/json" }, content.EnumerateObject().Select(static p => p.Name).ToArray());
        Assert.Equal("LegacySignIn", post.GetProperty("operationId").GetString());
    }

    private static HttpRequestMessage SignInRequest(string? accept, string password = "secret")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/legacy/auth")
        {
            Content = new StringContent(
                "{\"name\":\"" + Kovacs + "\",\"password\":\"" + password + "\"}",
                Encoding.UTF8,
                "application/json"),
        };
        if (accept is not null)
        {
            request.Headers.Accept.Add(MediaTypeWithQualityHeaderValue.Parse(accept));
        }

        return request;
    }

    private static async Task<WebApplication> StartAsync(Action<IServiceCollection>? services = null)
    {
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ApplicationName = typeof(ApiAnswerTests).Assembly.GetName().Name });
        builder.WebHost.UseKestrel().UseUrls("http://127.0.0.1:0");
        builder.Services.AddRaskApi();
        services?.Invoke(builder.Services);
        var app = builder.Build();
        app.MapRaskApi();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }
}

/// <summary>A sign-in a program outside already calls at <c>/api/legacy/auth</c>: an action answering the token.</summary>
[Rask.Core.Routing.Route("/api/legacy/auth")]
[External]
[AllowAnonymous]
public sealed class LegacySignIn : Api
{
    /// <summary>Who signs in.</summary>
    public string Name { get; set; } = "";

    /// <summary>The password.</summary>
    public string Password { get; set; } = "";

    /// <summary>Signs in.</summary>
    /// <returns>The token.</returns>
    /// <exception cref="WrongPassword">Any password but <c>secret</c>.</exception>
    [Produces("text/plain", "application/json")]
    public Task<string> Post() =>
        string.Equals(Password, "secret", StringComparison.Ordinal) ? Task.FromResult("token for " + Name) : throw new WrongPassword(Name);
}

/// <summary>A wrong password: the refusal a legacy caller is answered 400 for.</summary>
public sealed class WrongPassword(string name) : Forbidden
{
    /// <inheritdoc />
    public override string Sentence => $"{name} may not sign in.";
}

/// <summary>A greeting answered as text only.</summary>
[Rask.Core.Routing.Route("/external/api/greeting")]
[AllowAnonymous]
public sealed class Greeting : Api
{
    /// <summary>Whom to greet.</summary>
    public string Name { get; set; } = "";

    /// <summary>Greets.</summary>
    /// <returns>The greeting.</returns>
    [Produces("text/plain")]
    public string Post() => $"Szia, {Name}!";
}

/// <summary>An action answering nothing.</summary>
[Rask.Core.Routing.Route("/external/api/ping")]
[AllowAnonymous]
public sealed class Ping : Api
{
    /// <summary>Does nothing.</summary>
    /// <returns>When done.</returns>
    public Task Post() => Task.CompletedTask;
}

/// <summary>Someone, answered as JSON.</summary>
/// <param name="Name">Their name.</param>
public sealed record Signer(string Name);

/// <summary>Answers a signer whose name has letters beyond ASCII and characters HTML reads.</summary>
[Rask.Core.Routing.Route("/external/api/signer")]
[AllowAnonymous]
public sealed class SignerQuery : Api
{
    /// <summary>The signer.</summary>
    /// <returns>Kovács Árpád.</returns>
    public Signer Query() => new("Kovács Árpád <b>");
}

/// <summary>An app's problem writer that answers a wrong password as its old clients expect: 400 and a sentence.</summary>
public sealed class LegacySignInAnswer : IProblemDetailsWriter
{
    /// <inheritdoc />
    public bool CanWrite(ProblemDetailsContext context) => context.Exception is WrongPassword;

    /// <inheritdoc />
    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        context.HttpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        context.HttpContext.Response.ContentType = "text/plain; charset=utf-8";
        return new ValueTask(context.HttpContext.Response.WriteAsync("bad credentials", context.HttpContext.RequestAborted));
    }
}
