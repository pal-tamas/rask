using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Api;

/// <summary>
///     Maps a Rask app's HTTP endpoints.
/// </summary>
public static class RaskApiEndpointExtensions
{
    // Every verb the guard answers for. Rask's own catch-all is a MapGet, so without naming the verbs
    // here a POST to a wrong /api path would 405 rather than 404 — a status that says "this route
    // exists, not like that", which is exactly the wrong thing to tell someone with a typo.
    private static readonly string[] GuardedMethods =
        ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", ApiHandling.QueryMethod];

    // One mapping per app: RaskApp, MapRask and MapRaskSpa each call this, and a host that reaches two of them must
    // not map every API twice (an ambiguous match on every call).
    private static readonly ConditionalWeakTable<IServiceProvider, IEndpointConventionBuilder> Mapped = new();

    /// <summary>
    ///     Maps this app's API: every <see cref="Api" /> class, the OpenAPI document of the ones under
    ///     <c>/external/</c>, controllers when <see cref="ApiOptions.Controllers" /> is on, and the guard that keeps a
    ///     wrong URL under an API root from being answered with the app.
    /// </summary>
    /// <param name="endpoints">The endpoint route builder.</param>
    /// <returns>
    ///     The endpoint group, so an app can attach conventions to the whole API in one line —
    ///     <c>.RequireRateLimiting(...)</c>, CORS, output caching.
    /// </returns>
    /// <remarks>
    ///     <para>
    ///         <c>RaskApp</c>, <c>MapRask</c> and <c>MapRaskSpa</c> call it, so an app never does; calling it again
    ///         returns the group the first call mapped.
    ///     </para>
    ///     <para>
    ///         A request under an API root matching <b>nothing</b> would otherwise reach the app's catch-all and answer
    ///         <c>200</c> with a web page. The guard is an ordinary endpoint at the default order rather than a fallback,
    ///         deliberately: a fallback sits at <c>int.MaxValue</c> and would lose to the catch-all, whereas at the same
    ///         order <c>/api/{**path}</c> simply outranks <c>/{**path}</c> — and loses in turn to every real route under it.
    ///     </para>
    /// </remarks>
    public static IEndpointConventionBuilder MapRaskApi(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        if (Mapped.TryGetValue(endpoints.ServiceProvider, out var mapped))
        {
            return mapped;
        }

        var options = endpoints.ServiceProvider.GetService<ApiOptions>() ?? new ApiOptions();
        var group = endpoints.MapGroup(string.Empty);
        var routes = ApiRegistry.All;

        // An inside address an [External] class's shape let a stranger through to: checked after routing for every
        // endpoint where the host lets Rask add a step there, and by each inside Api class's own handler always.
        if (endpoints is IApplicationBuilder app)
        {
            app.Use(static (context, next) => ApiCallers.AfterRouting(context, next));
        }

        foreach (var route in routes)
        {
            var handler = route.Handler;
            RequestDelegate guarded = route.External
                ? handler
                : context => ApiCallers.Unproven(context) ? ApiProblem.NotFound(context) : handler(context);
            group.MapMethods(route.Pattern, route.Methods, guarded)
                .WithMetadata(route.Type.GetCustomAttributes(inherit: true))
                .WithDisplayName(route.Type.FullName ?? route.Type.Name);
        }

        if (ApiRegistry.OpenApi is { } document)
        {
            group.MapGet(OpenApiPath, (RequestDelegate)(context =>
            {
                context.Response.ContentType = "application/json; charset=utf-8";
                return context.Response.WriteAsync(document, context.RequestAborted);
            })).WithDisplayName("Rask OpenAPI document");
        }

        if (options.Controllers)
        {
            group.MapControllers();
        }

        if (options.NotFound)
        {
            foreach (var root in Roots(routes))
            {
                group.MapMethods(root + "/{**rest}", GuardedMethods, ApiProblem.Unmatched);
            }
        }

        Mapped.AddOrUpdate(endpoints.ServiceProvider, group);
        return group;
    }

    /// <summary>Where the OpenAPI document of the app's outside APIs is served.</summary>
    internal const string OpenApiPath = "/external/api/openapi.json";

    // /api and /external/api always, and the root of every API class: the path up to and including its `api` segment.
    private static SortedSet<string> Roots(IReadOnlyList<ApiRoute> routes)
    {
        var roots = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { "/api", "/external/api" };
        foreach (var route in routes)
        {
            var segments = route.Pattern.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var at = Array.FindIndex(segments, static s => string.Equals(s, ApiAddress.Segment, StringComparison.OrdinalIgnoreCase));
            if (at >= 0 && segments.Take(at + 1).All(static s => !s.Contains('{', StringComparison.Ordinal)))
            {
                roots.Add("/" + string.Join('/', segments.Take(at + 1)));
            }
        }

        return roots;
    }
}
