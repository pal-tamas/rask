using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Rask.Api.Client;
using Rask.Core.Routing;

namespace Rask.Api.Tests;

/// <summary>
///     What an <see cref="Api" /> class answers over real HTTP: its inputs read from the address and the body, its
///     status, a refusal as the same refusal at the generated client, a value of the wrong type as 422 naming the field,
///     and a query too long for an address sent as HTTP <c>QUERY</c>.
/// </summary>
public sealed class ApiClassTests
{
    [Fact]
    public async Task A_query_reads_a_repeated_query_key()
    {
        await using var app = await CallerTests.StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };

        var sum = await client.GetStringAsync("/external/api/sum?numbers=1&numbers=2&numbers=3", TestContext.Current.CancellationToken);

        Assert.Equal("6", sum);
    }

    [Fact]
    public async Task A_QUERY_request_with_its_inputs_in_the_body_reaches_Query()
    {
        await using var app = await CallerTests.StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var request = new HttpRequestMessage(new HttpMethod("QUERY"), "/external/api/sum")
        {
            Content = new StringContent("{\"numbers\":[4,5,6]}", System.Text.Encoding.UTF8, "application/json"),
        };

        using var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("15", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_generated_client_sends_a_query_too_long_for_an_address_as_QUERY()
    {
        await using var app = await CallerTests.StartAsync();
        using var http = new HttpClient { BaseAddress = CallerTests.Address(app) };
        var api = new ApiClient(http, new ApiClientOptions());
        var numbers = Enumerable.Range(1, 1000).ToList();

        var sum = await api.Sum(numbers, TestContext.Current.CancellationToken);

        Assert.Equal(500500, sum);
    }

    [Fact]
    public async Task A_create_reads_its_route_token_and_body_and_answers_201()
    {
        await using var app = await CallerTests.StartAsync();
        using var http = new HttpClient { BaseAddress = CallerTests.Address(app) };
        var api = new ApiClient(http, new ApiClientOptions());

        var line = await api.AddLine(7, "bread", 2, TestContext.Current.CancellationToken);

        Assert.Equal(new OrderLine(7, "bread", 2), line);
    }

    [Fact]
    public async Task A_conflict_thrown_by_the_work_is_a_conflict_at_the_client()
    {
        await using var app = await CallerTests.StartAsync();
        using var http = new HttpClient { BaseAddress = CallerTests.Address(app) };
        var api = new ApiClient(http, new ApiClientOptions());

        var refused = await Assert.ThrowsAnyAsync<Conflict>(() => api.AddLine(13, "bread", 1, TestContext.Current.CancellationToken));

        Assert.Equal("Order 13 is closed.", refused.Sentence);
    }

    [Fact]
    public async Task A_value_of_the_wrong_type_answers_422_naming_the_field()
    {
        await using var app = await CallerTests.StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var body = new StringContent("{\"text\":\"bread\",\"quantity\":\"many\"}", System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/external/api/orders/7/lines", body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Quantity", out _));
    }

    [Fact]
    public async Task A_route_value_of_the_wrong_type_answers_422_naming_the_field()
    {
        await using var app = await CallerTests.StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };
        using var body = new StringContent("{\"text\":\"bread\",\"quantity\":1}", System.Text.Encoding.UTF8, "application/json");

        using var response = await client.PostAsync("/external/api/orders/seven/lines", body, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.True(problem.RootElement.GetProperty("errors").TryGetProperty("Id", out _));
    }

    [Fact]
    public async Task The_outside_apis_are_described_by_an_OpenAPI_document()
    {
        await using var app = await CallerTests.StartAsync();
        using var client = new HttpClient { BaseAddress = CallerTests.Address(app) };

        var document = await client.GetStringAsync("/external/api/openapi.json", TestContext.Current.CancellationToken);

        using var parsed = JsonDocument.Parse(document);
        var paths = parsed.RootElement.GetProperty("paths");
        Assert.Equal("Sum", paths.GetProperty("/external/api/sum").GetProperty("get").GetProperty("operationId").GetString());
        Assert.False(paths.TryGetProperty("/api/inside-class", out _));
    }
}

/// <summary>Adds numbers given in the query string, or in a QUERY request's body.</summary>
[Rask.Core.Routing.Route("/external/api/sum")]
[AllowAnonymous]
public sealed class Sum : Api
{
    /// <summary>The numbers to add.</summary>
    [QueryParam] public IReadOnlyList<int> Numbers { get; set; } = [];

    /// <summary>Adds them.</summary>
    /// <returns>Their sum.</returns>
    public int Query() => Numbers.Sum();
}

/// <summary>A line of an order, as it is answered.</summary>
/// <param name="Order">The order's id.</param>
/// <param name="Text">What is ordered.</param>
/// <param name="Quantity">How many.</param>
public sealed record OrderLine(int Order, string Text, int Quantity);

/// <summary>Order 13 is closed: the refusal a client sees as the same type.</summary>
public sealed class OrderClosed(int order) : Conflict
{
    /// <inheritdoc />
    public override string Sentence => $"Order {order} is closed.";
}

/// <summary>Adds a line to an order.</summary>
[Rask.Core.Routing.Route("/external/api/orders/{Id}/lines")]
[AllowAnonymous]
public sealed class AddLine : Api
{
    /// <summary>The order, from the address.</summary>
    public int Id { get; set; }

    /// <summary>What is ordered.</summary>
    public string Text { get; set; } = "";

    /// <summary>How many.</summary>
    public int Quantity { get; set; }

    /// <summary>Adds it.</summary>
    /// <returns>The line.</returns>
    /// <exception cref="OrderClosed">Order 13.</exception>
    public Task<OrderLine> Create() =>
        Id == 13 ? throw new OrderClosed(Id) : Task.FromResult(new OrderLine(Id, Text, Quantity));
}
