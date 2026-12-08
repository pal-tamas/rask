using System.Text.Json;
using Microsoft.AspNetCore.Http;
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

    private static string TypeOf(int status) => status switch
    {
        StatusCodes.Status401Unauthorized => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.2",
        StatusCodes.Status403Forbidden => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.4",
        StatusCodes.Status404NotFound => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.5",
        StatusCodes.Status409Conflict => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.10",
        _ => "https://datatracker.ietf.org/doc/html/rfc9110#section-15.5.21",
    };
}
