using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Rask.Api.Tests;

/// <summary>
///     The guard that keeps a wrong URL under an API root from being answered with a web page. Asked under
///     <c>/external/api</c>, which any caller reaches; an inside API answers 404 to a caller that is not the app's
///     own page before routing is reached (<see cref="CallerTests" />).
/// </summary>
/// <remarks>
///     Every test here stands up a real server with a stand-in for Rask's catch-all — a plain
///     <c>MapGet("/{**path}")</c> returning HTML, which is exactly what <c>MapRask</c> registers. Nothing
///     is asserted by reading the endpoint table: the whole point is which endpoint a request reaches,
///     and route precedence is the sort of thing that reads correct in a list and answers wrong over
///     HTTP. That mistake is what this feature exists to correct, so this suite does not repeat it.
/// </remarks>
public sealed class NotFoundGuardTests
{
    private const string AppMarker = "<!DOCTYPE html><p>the app</p>";

    private static async Task<IHost> StartAsync(
        Action<IEndpointRouteBuilder>? map = null,
        Action<ApiOptions>? configure = null)
    {
        var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddRaskApi(configure);
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseEndpoints(endpoints =>
                    {
                        map?.Invoke(endpoints);
                        endpoints.MapRaskApi();

                        // Stands in for MapRask's catch-all: an ordinary MapGet at the default order,
                        // serving the app for anything unmatched.
                        endpoints.MapGet("/{**path}", () => Results.Content(AppMarker, "text/html"));
                    });
                }))
            .StartAsync();

        return host;
    }

    [Fact]
    public async Task An_unmatched_api_path_answers_404_as_a_problem_document()
    {
        // The defect this guard exists for. Without it the catch-all renders the app, so a typo answers
        // 200 with HTML and the caller's JSON parse fails a long way from the cause.
        using var host = await StartAsync();

        var response = await host.GetTestClient().GetAsync("/external/api/typo", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("\"status\":404", body, StringComparison.Ordinal);
        Assert.Contains("/external/api/typo", body, StringComparison.Ordinal);
        Assert.DoesNotContain("DOCTYPE", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_real_api_route_still_wins_over_the_guard()
    {
        // The guard is a catch-all of its own, so the thing to prove is that it yields to everything
        // underneath it. If it did not, it would be a far worse bug than the one it fixes.
        using var host = await StartAsync(e => e.MapGet("/external/api/items/{id}", (int id) => Results.Json(new { id })));

        var response = await host.GetTestClient().GetAsync("/external/api/items/7", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("{\"id\":7}", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_wrong_verb_on_an_api_path_answers_404_rather_than_405()
    {
        // Rask's catch-all is a MapGet, so a POST to a wrong API path would otherwise reach nothing at
        // all and 405 -- a status meaning "this route exists, not like that", which is the wrong thing
        // to tell someone whose URL is simply mistyped. The guard names every verb for that reason.
        using var host = await StartAsync();

        var response = await host.GetTestClient().PostAsync("/external/api/typo", content: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task A_method_a_real_route_does_not_answer_is_405_naming_the_ones_it_does()
    {
        // Not 404: the address is right and the method is not, and a caller fixing a typo in the URL would look in the
        // wrong place.
        using var host = await StartAsync(e => e.MapGet("/external/api/items/{id}", (int id) => Results.Json(new { id })));

        var response = await host.GetTestClient().PostAsync("/external/api/items/7", content: null, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(["GET"], response.Content.Headers.Allow);
    }

    [Fact]
    public async Task A_path_that_is_no_api_still_reaches_the_app()
    {
        // The other half: the guard must not swallow page routes. If it did, every page in the app
        // would 404 -- so this is the test that would fail if the pattern were widened by accident.
        using var host = await StartAsync();

        var response = await host.GetTestClient().GetAsync("/some/deep/page", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AppMarker, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task The_guard_can_be_turned_off()
    {
        using var host = await StartAsync(configure: o => o.NotFound = false);

        var response = await host.GetTestClient().GetAsync("/external/api/typo", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(AppMarker, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Mapping_the_api_after_the_catch_all_works_just_the_same()
    {
        // Registration order is not what makes any of this work -- precedence is. This pins that for the
        // guard specifically, because the guard is the one endpoint here whose whole job is to beat
        // another catch-all, and "it happened to be registered first" would be a false reason for it to
        // pass. See RaskAppTests.An_endpoint_mapped_after_UseRask_still_runs for the same point about
        // an app's own endpoints.
        using var host = await new HostBuilder()
            .ConfigureWebHost(web => web
                .UseTestServer()
                .ConfigureServices(services =>
                {
                    services.AddRouting();
                    services.AddRaskApi();
                })
                .Configure(app =>
                {
                    app.UseRouting();
                    app.UseEndpoints(endpoints =>
                    {
                        endpoints.MapGet("/{**path}", () => Results.Content(AppMarker, "text/html"));
                        endpoints.MapRaskApi();
                    });
                }))
            .StartAsync(cancellationToken: TestContext.Current.CancellationToken);

        var response = await host.GetTestClient().GetAsync("/external/api/typo", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
