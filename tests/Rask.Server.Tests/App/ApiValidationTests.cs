using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Forms;

namespace Rask.Server.Tests.App;

/// <summary>
///     Validation on the two HTTP seams: a controller action and a minimal API endpoint.
/// </summary>
/// <remarks>
///     <para>
///         Every test here asks a running server, over real HTTP, and every one of them asserts on the
///         REJECTION and its contents rather than on a request succeeding. A rule that silently never
///         runs is this repo's worst failure mode, and a test that only checks a 200 is exactly how one
///         ships: the endpoint answers, the validator never executed, and nothing anywhere says so.
///     </para>
///     <para>
///         The asynchronous rule gets the same treatment twice over. <c>OrderRules.Runs</c> counts the
///         body's own <c>Rules()</c> runs, so "a 422 came back" and "the async rule ran" are two separate
///         assertions.
///     </para>
/// </remarks>
[Collection(RaskAppCollection.Name)]
public sealed class ApiValidationTests
{
    private const string DocumentedProblemType =
        "https://github.com/pal-tamas/rask/blob/main/docs/validation.md#rejected";

    private static RaskApp NewApp(Action<RaskApp>? arrange = null)
    {
        // The application name is what seeds MVC's ApplicationPartManager, and without it a controller
        // declared in a test assembly is never discovered — the route 404s and every assertion below
        // becomes a test of the not-found guard instead. RaskAppTests names it the same way.
        var app = RaskApp.Create(
            ["--applicationName", typeof(OrdersController).Assembly.GetName().Name!],
            builder =>
            {
                builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
                builder.Services.AddSingleton<Ledger>();
                builder.Services.AddControllers();
            });

        arrange?.Invoke(app);

        // The minimal API half. Mapped through MapEndpoints, which is where an app writes them and where
        // the validation convention is attached — an endpoint filter reaches only what is mapped into the
        // group carrying it, so this seam is the one that has to be proven.
        app.MapEndpoints(endpoints =>
        {
            endpoints.MapControllers();

            endpoints.MapPost("/external/api/minimal-orders", (Order body) => TypedResults.Ok(body.Reference));

            // The guard for "a service is not a body": Ledger's rules always refuse, so an endpoint injecting it
            // answers 422 the moment the container's objects get asked.
            endpoints.MapPost(
                "/external/api/minimal-orders-with-service",
                (Order body, Ledger ledger) => TypedResults.Ok(body.Reference));
        });

        return app;
    }

    private static async Task<WebApplication> StartAsync(Action<RaskApp>? arrange = null)
    {
        var app = NewApp(arrange).Build<MinimalApp>();
        await app.StartAsync();
        return app;
    }

    private static string BaseAddress(WebApplication app) =>
        app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!
            .Addresses.First();

    private static async Task<HttpResponseMessage> PostAsync(WebApplication app, string path, string json)
    {
        using var client = new HttpClient { BaseAddress = new Uri(BaseAddress(app)) };
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.PostAsync(path, content);
    }

    private static async Task<JsonElement> ProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(body);
        return document.RootElement.Clone();
    }

    private static string[] MessagesFor(JsonElement problem, string field)
    {
        Assert.Equal(DocumentedProblemType, problem.GetProperty("type").GetString());
        Assert.Equal("Validation failed", problem.GetProperty("title").GetString());
        Assert.Equal(422, problem.GetProperty("status").GetInt32());

        var errors = problem.GetProperty("errors");
        Assert.True(
            errors.TryGetProperty(field, out var messages),
            $"no '{field}' in errors: {errors}");

        return [.. messages.EnumerateArray().Select(message => message.GetString()!)];
    }

    // ---- the documented failure shape, from both seams -----------------------------------------

    [Fact]
    public async Task A_controller_rejects_an_invalid_body_with_the_documented_problem_document()
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, "/external/api/orders", """{"quantity":5}""");
            var problem = await ProblemAsync(response);

            Assert.NotEmpty(MessagesFor(problem, nameof(Order.Reference)));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_controller_body_that_will_not_deserialize_is_rejected_without_the_serializers_own_words()
    {
        var app = await StartAsync();
        try
        {
            var response = await PostAsync(app, "/external/api/orders", """{"reference":"ok","quantity":"many"}""");

            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Contains("The value is not valid.", body, StringComparison.Ordinal);
            Assert.DoesNotContain("System.", body, StringComparison.Ordinal);
            Assert.DoesNotContain("could not be converted", body, StringComparison.Ordinal);
            Assert.DoesNotContain("LineNumber", body, StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_minimal_api_endpoint_rejects_an_invalid_body_with_the_documented_problem_document()
    {
        // A minimal API runs no rules of its own: the body's Rules() is asked here as on the controller.
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, "/external/api/minimal-orders", """{"quantity":5}""");
            var problem = await ProblemAsync(response);

            Assert.NotEmpty(MessagesFor(problem, nameof(Order.Reference)));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task Both_seams_answer_a_rejection_in_the_same_shape()
    {
        // The claim the issue is actually about: one client handles a rejection from either seam. Asserted
        // by comparing the two documents rather than by two separate schema checks, because "same shape"
        // is the property and two passing schema checks can still disagree.
        var app = await StartAsync();

        try
        {
            var fromController = await ProblemAsync(
                await PostAsync(app, "/external/api/orders", """{"reference":"ok","quantity":900}"""));
            var fromMinimal = await ProblemAsync(
                await PostAsync(app, "/external/api/minimal-orders", """{"reference":"ok","quantity":900}"""));

            Assert.Equal(
                fromController.GetProperty("type").GetString(),
                fromMinimal.GetProperty("type").GetString());
            Assert.Equal(
                MessagesFor(fromController, nameof(Order.Quantity)),
                MessagesFor(fromMinimal, nameof(Order.Quantity)));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void The_problem_type_is_the_documented_one()
    {
        // Pinned as a literal on purpose: a client branching on `type` is the documented way to detect a
        // rejection, so the string must not drift from docs/validation.md.
        Assert.Equal(DocumentedProblemType, RaskApiValidation.ProblemType);
    }

    // ---- the asynchronous rule, on both seams --------------------------------------------------

    [Fact]
    public async Task An_async_rule_runs_on_a_controller_action()
    {
        var app = await StartAsync();
        var before = OrderRules.Runs;

        try
        {
            var response = await PostAsync(
                app, "/external/api/orders", $$"""{"reference":"{{OrderRules.TakenReference}}","quantity":1}""");
            var problem = await ProblemAsync(response);

            Assert.Contains(Order.Taken, MessagesFor(problem, nameof(Order.Reference)));

            // Not merely "a 422 came back": the asynchronous rule itself executed.
            Assert.True(OrderRules.Runs > before, "the asynchronous rule never ran");
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_async_rule_runs_on_a_minimal_api_endpoint()
    {
        var app = await StartAsync();
        var before = OrderRules.Runs;

        try
        {
            var response = await PostAsync(
                app,
                "/external/api/minimal-orders",
                $$"""{"reference":"{{OrderRules.TakenReference}}","quantity":1}""");
            var problem = await ProblemAsync(response);

            Assert.Contains(Order.Taken, MessagesFor(problem, nameof(Order.Reference)));
            Assert.True(OrderRules.Runs > before, "the asynchronous rule never ran");
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task The_rules_a_form_asks_are_the_ones_the_endpoint_asks()
    {
        // Written once, asked in both places: the validator a form over an IRules model registers by itself.
        var app = await StartAsync();

        try
        {
            var context = new EditContext(new Order { Reference = OrderRules.TakenReference, Quantity = 1 });
            context.AddValidator(new RulesFieldValidator());
            await context.Validate(TestContext.Current.CancellationToken);
            var fromForm = context.GetValidationEntries()
                .Where(entry => entry.Field == nameof(Order.Reference))
                .Select(entry => entry.Message)
                .ToArray();

            var problem = await ProblemAsync(await PostAsync(
                app,
                "/external/api/minimal-orders",
                $$"""{"reference":"{{OrderRules.TakenReference}}","quantity":1}"""));

            Assert.Equal([Order.Taken], fromForm);
            Assert.Equal(fromForm, MessagesFor(problem, nameof(Order.Reference)));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    // ---- what must still get through -----------------------------------------------------------

    [Fact]
    public async Task A_valid_body_reaches_the_handler_on_both_seams()
    {
        var app = await StartAsync();

        try
        {
            var controller = await PostAsync(app, "/external/api/orders", """{"reference":"ok","quantity":2}""");

            Assert.Equal(HttpStatusCode.OK, controller.StatusCode);

            var minimal = await PostAsync(app, "/external/api/minimal-orders", """{"reference":"ok","quantity":2}""");

            Assert.Equal(HttpStatusCode.OK, minimal.StatusCode);
            Assert.Equal("\"ok\"", await minimal.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task An_injected_service_is_not_mistaken_for_a_body()
    {
        // Ledger's rules always refuse, so if the filter asked the container's objects this answers 422.
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(
                app, "/external/api/minimal-orders-with-service", """{"reference":"ok","quantity":2}""");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }
}
