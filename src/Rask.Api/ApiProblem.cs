using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Template;
using Microsoft.Extensions.DependencyInjection;
using Rask.Wire;

namespace Rask.Api;

// RFC 9457, written by hand rather than through a serializer: a handful of known fields, and the package stays free of
// a JSON options dependency it would otherwise have to keep in step. The `errors` member is ASP.NET's own
// (ValidationProblemDetails): each message under every field its failure names, the request as a whole under "".
internal static class ApiProblem
{
    internal static async Task Write(HttpContext context, int status, string detail, IReadOnlyList<FieldFailure> failures)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        context.Response.Headers.CacheControl = "no-store";

        var writer = new Utf8JsonWriter(context.Response.BodyWriter);
        await using (writer.ConfigureAwait(false))
        {
            writer.WriteStartObject();
            writer.WriteString("type", TypeOf(status));
            writer.WriteNumber("status", status);
            writer.WriteString("detail", detail);
            if (failures.Any(static f => f.Fields.Count > 0))
            {
                writer.WriteStartObject("errors");
                foreach (var field in failures
                             .SelectMany(static f => (f.Fields.Count > 0 ? f.Fields : [string.Empty]).Select(field => (Field: field, f.Message)))
                             .GroupBy(static p => p.Field, StringComparer.Ordinal))
                {
                    writer.WriteStartArray(field.Key);
                    foreach (var message in field.Select(static p => p.Message).Distinct(StringComparer.Ordinal))
                    {
                        writer.WriteStringValue(message);
                    }

                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }

            writer.WriteEndObject();
        }

        await context.Response.BodyWriter.FlushAsync(context.RequestAborted).ConfigureAwait(false);
    }

    internal static Task NotFound(HttpContext context) =>
        Write(context, StatusCodes.Status404NotFound, $"No endpoint answers {context.Request.Method} {context.Request.Path}.", []);

    // The guard under an API root: 404 for an address nothing answers, and 405 (with Allow) for one a route answers with
    // other methods — a POST to a GET-only route is "not like that", not "not here". Reached only by a caller the
    // address lets in, so an inside route's existence is never told to a stranger.
    internal static Task Unmatched(HttpContext context)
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
            $"{context.Request.Path} does not answer {context.Request.Method}; it answers {methods}.",
            []);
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
        StatusCodes.Status401Unauthorized => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.2",
        StatusCodes.Status403Forbidden => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
        StatusCodes.Status404NotFound => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
        StatusCodes.Status405MethodNotAllowed => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.6",
        StatusCodes.Status409Conflict => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
        _ => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.21",
    };
}
