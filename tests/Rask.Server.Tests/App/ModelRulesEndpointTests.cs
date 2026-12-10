using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Server.Tests.App;

/// <summary>
///     A request's own rules (<see cref="Values.IRules" />) and its value objects' rules, asked on every seam with nothing
///     registered: a minimal API and a controller answer the documented 422 with each problem under its field, a value
///     object refused as the body is read included, and a dispatched command is refused before its handler runs.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class ModelRulesEndpointTests
{
    private const string Minimal = "/external/api/minimal-shipments";
    private const string Controller = "/external/api/shipments";

    // Mapped on the app itself, outside MapEndpoints' validation group.
    private const string Loose = "/external/api/loose-shipments";

    public static TheoryData<string> Both => new() { Minimal, Controller };

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_body_its_rules_refuse_is_answered_422_under_the_member_they_name(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"pickup":"2026-06-05","delivery":"2026-06-01"}""");

            var errors = await ErrorsAsync(response);
            Assert.Equal([Shipment.Late], Messages(errors, nameof(Shipment.Delivery)));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_rule_about_the_whole_body_is_answered_under_the_empty_key(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"goods":" "}""");

            var errors = await ErrorsAsync(response);
            Assert.Equal([Shipment.Empty], Messages(errors, string.Empty));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_value_object_refused_as_the_body_is_read_is_answered_422_under_its_field(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"seats":0}""");

            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var errors = await ErrorsAsync(response);
            Assert.NotEmpty(Messages(errors, nameof(Shipment.Seats)));
            Assert.DoesNotContain("System.", body, StringComparison.Ordinal);
            Assert.DoesNotContain("LineNumber", body, StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_body_its_rules_let_through_reaches_the_handler(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"seats":2,"goods":"Crates"}""");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("Crates", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Every_problem_is_told_at_once_each_under_its_own_field(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"pickup":"2026-06-05","delivery":"2026-06-01","goods":""}""");

            var errors = await ErrorsAsync(response);
            Assert.Equal([Shipment.Late], Messages(errors, nameof(Shipment.Delivery)));
            Assert.Equal([Shipment.Empty], Messages(errors, string.Empty));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_delivery_on_its_pickup_day_is_refused_at_the_boundary(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"pickup":"2026-06-01","delivery":"2026-06-01"}""");

            var errors = await ErrorsAsync(response);
            Assert.Equal([Shipment.Late], Messages(errors, nameof(Shipment.Delivery)));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_rule_about_a_row_is_answered_under_that_rows_member(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"legs":[{"seats":2},{"seats":2},{"seats":3}]}""");

            var errors = await ErrorsAsync(response);
            Assert.Equal([Shipment.Grows], Messages(errors, "Legs[2].Seats"));
            Assert.False(errors.TryGetProperty("Legs[1].Seats", out _), errors.ToString());
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_conditional_problem_is_told_only_while_its_condition_holds(string path)
    {
        var app = await StartAsync();

        try
        {
            var three = await PostAsync(app, path, """{"legs":[{"seats":1},{"seats":1},{"seats":1}]}""");
            var four = await PostAsync(app, path, """{"legs":[{"seats":1},{"seats":1},{"seats":1},{"seats":1}]}""");

            Assert.Equal(HttpStatusCode.OK, three.StatusCode);
            Assert.Equal([Shipment.TooManyLegs], Messages(await ErrorsAsync(four), string.Empty));
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_value_object_refused_inside_a_row_is_answered_under_that_rows_member(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"legs":[{"seats":1},{"seats":0}]}""");

            var errors = await ErrorsAsync(response);
            Assert.NotEmpty(Messages(errors, "Legs[1].Seats"));
            Assert.False(errors.TryGetProperty(nameof(Shipment.Legs), out _), errors.ToString());
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_value_object_at_its_lowest_allowed_value_is_taken(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"seats":1,"goods":"Boxes"}""");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_body_that_is_not_json_at_all_stays_a_bad_request_on_a_minimal_api()
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, Minimal, """{"seats":""");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_command_its_rules_let_through_reaches_its_handler()
    {
        var app = await StartAsync();
        var before = ShipmentHandler.Handled;

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var work = Ambient.Enter(scope.ServiceProvider);
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

            await dispatcher.Send(new Shipment(), TestContext.Current.CancellationToken);

            Assert.True(ShipmentHandler.Handled > before);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_refused_command_carries_every_problem_and_the_whole_one_under_the_empty_key()
    {
        var app = await StartAsync();

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var work = Ambient.Enter(scope.ServiceProvider);
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var both = new Shipment { Pickup = new DateOnly(2026, 6, 5), Delivery = new DateOnly(2026, 6, 1), Goods = " " };

            var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => dispatcher.Send(both, TestContext.Current.CancellationToken));

            Assert.Equal([Shipment.Late], refused.Errors[nameof(Shipment.Delivery)]);
            Assert.Equal([Shipment.Empty], refused.Errors[string.Empty]);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_value_object_refused_in_the_body_of_an_endpoint_outside_the_validation_group_is_a_422_too()
    {
        var app = await StartAsync();

        try
        {
            var refused = await PostAsync(app, Loose, """{"legs":[{"seats":0}]}""");
            var taken = await PostAsync(app, Loose, """{"seats":1,"goods":"Boxes"}""");

            Assert.NotEmpty(Messages(await ErrorsAsync(refused), "Legs[0].Seats"));
            Assert.Equal(HttpStatusCode.OK, taken.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_body_that_is_not_json_at_all_stays_a_bad_request_outside_the_validation_group_too()
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, Loose, """{"seats":""");

            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task Rules_that_throw_are_a_server_error_and_never_a_pass(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, $$"""{"goods":"{{Shipment.Unaskable}}"}""");

            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.DoesNotContain($"\"{Shipment.Unaskable}\"", body, StringComparison.Ordinal);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_command_whose_rules_throw_is_not_handled()
    {
        var app = await StartAsync();
        var before = ShipmentHandler.Handled;

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var work = Ambient.Enter(scope.ServiceProvider);
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();

            await Assert.ThrowsAnyAsync<InvalidOperationException>(
                () => dispatcher.Send(new Shipment { Goods = Shipment.Unaskable }, TestContext.Current.CancellationToken));

            Assert.Equal(before, ShipmentHandler.Handled);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [MemberData(nameof(Both))]
    public async Task A_value_refused_under_a_renamed_json_member_is_named_by_its_csharp_member_as_a_rule_would_name_it(string path)
    {
        var app = await StartAsync();

        try
        {
            var response = await PostAsync(app, path, """{"return_seats":0}""");

            var errors = await ErrorsAsync(response);
            Assert.NotEmpty(Messages(errors, nameof(Shipment.ReturnSeats)));
            Assert.False(errors.TryGetProperty("Return_seats", out _), errors.ToString());
            Assert.False(errors.TryGetProperty("return_seats", out _), errors.ToString());
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_command_its_rules_refuse_is_refused_before_its_handler_runs()
    {
        var app = await StartAsync();
        var before = ShipmentHandler.Handled;

        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            using var work = Ambient.Enter(scope.ServiceProvider);
            var dispatcher = scope.ServiceProvider.GetRequiredService<IDispatcher>();
            var late = new Shipment { Pickup = new DateOnly(2026, 6, 5), Delivery = new DateOnly(2026, 6, 1) };

            var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => dispatcher.Send(late, TestContext.Current.CancellationToken));

            Assert.Equal([Shipment.Late], refused.Errors[nameof(Shipment.Delivery)]);
            Assert.Equal(before, ShipmentHandler.Handled);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
        }
    }

    private static async Task<WebApplication> StartAsync()
    {
        var app = RaskApp.Create(
            ["--applicationName", typeof(ShipmentsController).Assembly.GetName().Name!],
            builder =>
            {
                builder.WebHost.UseSetting("urls", "http://127.0.0.1:0");
                builder.Services.AddControllers();
            });

        app.MapEndpoints(endpoints =>
        {
            endpoints.MapControllers();
            endpoints.MapPost(Minimal, (Shipment body) => TypedResults.Ok(body.Goods));
        });

        var built = app.Build<MinimalApp>();
        built.MapPost(Loose, (Shipment body) => TypedResults.Ok(body.Goods));
        await built.StartAsync();
        return built;
    }

    private static async Task<HttpResponseMessage> PostAsync(WebApplication app, string path, string json)
    {
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        return await client.PostAsync(path, content);
    }

    // The documented rejection: application/problem+json, the stable type, 422, and the errors by field.
    private static async Task<JsonElement> ErrorsAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.UnprocessableEntity, $"{(int)response.StatusCode}: {body}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var problem = document.RootElement.Clone();
        Assert.Equal("https://github.com/pal-tamas/rask/blob/main/docs/validation.md#rejected", problem.GetProperty("type").GetString());
        Assert.Equal(422, problem.GetProperty("status").GetInt32());
        return problem.GetProperty("errors");
    }

    private static string[] Messages(JsonElement errors, string field)
    {
        Assert.True(errors.TryGetProperty(field, out var messages), $"no '{field}' in errors: {errors}");
        return [.. messages.EnumerateArray().Select(static message => message.GetString()!)];
    }
}
