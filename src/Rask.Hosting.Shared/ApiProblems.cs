using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Hosting.Shared;

// The problem answers (RFC 9457) the host gives under an API address itself: 404 for an address nothing answers — or a
// caller the address does not let in — and 405 (with Allow) for one a route answers with other methods. Offered to the
// app's own problem writers first (AppProblems); otherwise a handful of known fields, written by hand.
internal static class ApiProblems
{
    // Every verb the guard answers for. The host's page catch-all is a MapGet, so without naming the verbs here a POST
    // to a wrong /api path would 405 rather than 404 — "this route exists, not like that", the wrong thing for a typo.
    private static readonly string[] GuardedMethods = ["GET", "POST", "PUT", "PATCH", "DELETE", "HEAD", "OPTIONS", "QUERY"];

    private static readonly string[] Roots = ["/api", "/external/api"];

    // One guard per host: RaskApp, MapRask and MapRaskSpa each map it, and a host reaching two of them must not map it
    // twice (an ambiguous match on every unmatched call). Rask.Server and Rask.Spa.Hosting each compile their own copy
    // of this class, so the "mapped" flag is a BCL type in the host's container, which both copies resolve alike; a
    // host that registered neither falls back to this copy's own table.
    private const string MappedKey = "Rask.ApiGuard.Mapped";

    private static readonly ConditionalWeakTable<IServiceProvider, StrongBox<bool>> Mapped = new();

    /// <summary>The host's one "guard mapped" flag. Safe to call more than once.</summary>
    internal static void Register(IServiceCollection services) =>
        services.TryAddKeyedSingleton<StrongBox<bool>>(MappedKey, static (_, _) => new StrongBox<bool>());

    /// <summary>
    ///     Maps the guard that keeps a wrong URL under <c>/api</c> or <c>/external/api</c> from reaching the app's
    ///     catch-all and answering 200 with a web page.
    /// </summary>
    /// <remarks>
    ///     An ordinary endpoint at the default order rather than a fallback, deliberately: a fallback sits at
    ///     <c>int.MaxValue</c> and would lose to the catch-all, whereas at the same order <c>/api/{**rest}</c> simply
    ///     outranks <c>/{**path}</c> — and loses in turn to every real route under it.
    /// </remarks>
    internal static void MapGuard(IEndpointRouteBuilder endpoints)
    {
        var mapped = endpoints.ServiceProvider.GetKeyedService<StrongBox<bool>>(MappedKey)
                     ?? Mapped.GetValue(endpoints.ServiceProvider, static _ => new StrongBox<bool>());
        lock (mapped)
        {
            if (mapped.Value)
            {
                return;
            }

            mapped.Value = true;
        }

        foreach (var root in Roots)
        {
            endpoints.MapMethods(root + "/{**rest}", GuardedMethods, Unmatched).WithDisplayName("Rask API guard " + root);
        }
    }

    internal static Task NotFound(HttpContext context) =>
        Write(context, StatusCodes.Status404NotFound, $"No endpoint answers {context.Request.Method} {context.Request.Path}.");

    private static Task Unmatched(HttpContext context)
    {
        // A route of this shape that answers this very method, and still was not chosen, refused the value (a
        // constraint): that is an address nothing answers.
        var allowed = AllowedMethods(context);
        if (allowed.Count == 0 || allowed.Contains(context.Request.Method))
        {
            return NotFound(context);
        }

        var methods = string.Join(", ", allowed);
        context.Response.Headers.Allow = methods;
        return Write(
            context,
            StatusCodes.Status405MethodNotAllowed,
            $"{context.Request.Path} does not answer {context.Request.Method}; it answers {methods}.");
    }

    private static async Task Write(HttpContext context, int status, string detail)
    {
        context.Response.StatusCode = status;
        context.Response.Headers.CacheControl = "no-store";

        var asked = new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = new ProblemDetails { Type = TypeOf(status), Status = status, Detail = detail },
        };

        // The app's own writers only: ASP.NET's serializes through the app's JsonOptions, whose resolver may know no
        // ProblemDetails (a source-generated context), and this document is a handful of known fields.
        if (await AppProblems.TryWrite(asked, aspNetToo: false).ConfigureAwait(false))
        {
            return;
        }

        context.Response.ContentType = "application/problem+json";
        var writer = new Utf8JsonWriter(context.Response.BodyWriter);
        await using (writer.ConfigureAwait(false))
        {
            writer.WriteStartObject();
            writer.WriteString("type", TypeOf(status));
            writer.WriteNumber("status", status);
            writer.WriteString("detail", detail);
            writer.WriteEndObject();
        }

        await context.Response.BodyWriter.FlushAsync(context.RequestAborted).ConfigureAwait(false);
    }

    // The methods the app's routes answer at this path: every route but a catch-all (the guard's own, the app's
    // page catch-all, a fallback), which would claim every path.
    private static SortedSet<string> AllowedMethods(HttpContext context)
    {
        var allowed = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        if (context.RequestServices.GetService<EndpointDataSource>() is not { } source)
        {
            return allowed;
        }

        var path = context.Request.Path;
        allowed.UnionWith(source.Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => Answers(endpoint, path))
            .SelectMany(static endpoint => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods));
        return allowed;
    }

    private static bool Answers(RouteEndpoint endpoint, PathString path) =>
        endpoint.Metadata.GetMetadata<IHttpMethodMetadata>() is { HttpMethods.Count: > 0 }
        && !endpoint.RoutePattern.Parameters.Any(static p => p.IsCatchAll)
        && new TemplateMatcher(new RouteTemplate(endpoint.RoutePattern), new RouteValueDictionary())
            .TryMatch(path, new RouteValueDictionary());

    private static string TypeOf(int status) => status switch
    {
        StatusCodes.Status404NotFound => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
        _ => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.6",
    };
}
