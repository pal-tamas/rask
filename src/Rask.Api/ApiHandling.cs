using System.ComponentModel;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Rask.Wire;

namespace Rask.Api;

/// <summary>
///     What the handler generated for an <see cref="Api" /> class calls: read an input, write an answer, say a refusal.
/// </summary>
/// <remarks>Called by generated code only. Kept here so each API's generated handler stays a few lines.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class ApiHandling
{
    /// <summary>The method a client sends a query too long for an address with: HTTP's safe method with a body.</summary>
    public const string QueryMethod = "QUERY";

    // Larger than any input an API takes as JSON, small enough that a caller cannot make the host buffer a file.
    private const int MaxBody = 4 * 1024 * 1024;

    private const string Json = "application/json; charset=utf-8";

    /// <summary>The files a JSON input never carries, shared rather than allocated per request.</summary>
    public static IReadOnlyList<RemoteFile> NoFiles { get; } = [];

    /// <summary>The route value <paramref name="name" /> holds, or null.</summary>
    /// <param name="context">The request.</param>
    /// <param name="name">The route token.</param>
    /// <returns>The value, unescaped, or null when the route has none.</returns>
    public static string? Route(HttpContext context, string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Request.RouteValues.TryGetValue(name, out var value) ? Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    /// <summary>The query string's values under <paramref name="name" />.</summary>
    /// <param name="context">The request.</param>
    /// <param name="name">The key.</param>
    /// <returns>Its values, empty when the key is absent.</returns>
    public static StringValues Query(HttpContext context, string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Request.Query[name];
    }

    /// <summary>Whether a query's inputs came in the body, sent with <see cref="QueryMethod" />, not in the address.</summary>
    /// <param name="context">The request.</param>
    /// <returns>True for a <c>QUERY</c> request.</returns>
    public static bool QueriedInBody(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return string.Equals(context.Request.Method, QueryMethod, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The request body, or null when there is none.</summary>
    /// <param name="context">The request.</param>
    /// <returns>Its bytes, or null for an empty body.</returns>
    /// <exception cref="BadHttpRequestException">The body is larger than an API's JSON input may be.</exception>
    public static async Task<byte[]?> Body(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Request.ContentLength is > MaxBody)
        {
            throw new BadHttpRequestException("The request body is too large.", StatusCodes.Status413PayloadTooLarge);
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16 * 1024];
        int read;
        while ((read = await context.Request.Body.ReadAsync(chunk, context.RequestAborted).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > MaxBody)
            {
                throw new BadHttpRequestException("The request body is too large.", StatusCodes.Status413PayloadTooLarge);
            }

            await buffer.WriteAsync(chunk.AsMemory(0, read), context.RequestAborted).ConfigureAwait(false);
        }

        return buffer.Length == 0 ? null : buffer.ToArray();
    }

    /// <summary>Records that a value read from the address is not one the property can hold.</summary>
    /// <param name="refusals">The request's refusals.</param>
    /// <param name="member">The property.</param>
    public static void Unreadable(WireRefusals refusals, string member)
    {
        ArgumentNullException.ThrowIfNull(refusals);
        refusals.Require(member, "The value is not valid.");
    }

    /// <summary>Records that the body could not be read at <paramref name="member" />.</summary>
    /// <param name="refusals">The request's refusals.</param>
    /// <param name="member">The property being read, or empty for the body as a whole.</param>
    /// <param name="error">What the reader said.</param>
    public static void Malformed(WireRefusals refusals, string member, JsonException error)
    {
        ArgumentNullException.ThrowIfNull(refusals);
        ArgumentNullException.ThrowIfNull(error);

        if (member.Length == 0)
        {
            refusals.Refuse([new FieldFailure("The request body is not a JSON object.", [])]);
            return;
        }

        refusals.Require(member, error.Message);
    }

    /// <summary>Answers <paramref name="status" /> with <paramref name="value" /> as JSON.</summary>
    /// <typeparam name="T">The answer's type.</typeparam>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    /// <param name="value">The answer.</param>
    /// <param name="write">The generated writer for <typeparamref name="T" />.</param>
    /// <returns>When the answer is written.</returns>
    public static async Task Answer<T>(HttpContext context, int status, T value, Action<Utf8JsonWriter, T> write)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(write);

        context.Response.StatusCode = status;
        context.Response.ContentType = Json;
        var writer = new Utf8JsonWriter(context.Response.BodyWriter, ApiJson.WriterOptions(context));
        await using (writer.ConfigureAwait(false))
        {
            write(writer, value);
        }

        await context.Response.BodyWriter.FlushAsync(context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>
    ///     Answers <paramref name="status" /> with the text <paramref name="value" /> in the content type the request's
    ///     <c>Accept</c> chooses among <paramref name="produces" /> — the operation's <c>[Produces]</c> — as MVC's
    ///     <c>StringOutputFormatter</c> would: <c>text/plain</c> as the raw text, a JSON type as a JSON string.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    /// <param name="value">The answer.</param>
    /// <param name="produces">The content types the operation declares, in its order.</param>
    /// <returns>When the answer is written.</returns>
    public static async Task Answer(HttpContext context, int status, string? value, IReadOnlyList<string> produces)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(produces);

        var chosen = ApiContentTypes.Choose(context.Request, produces);
        context.Response.StatusCode = status;
        context.Response.ContentType = chosen + "; charset=utf-8";
        if (!ApiContentTypes.IsJson(chosen))
        {
            if (value is { Length: > 0 })
            {
                await context.Response.WriteAsync(value, context.RequestAborted).ConfigureAwait(false);
            }

            return;
        }

        var writer = new Utf8JsonWriter(context.Response.BodyWriter, ApiJson.WriterOptions(context));
        await using (writer.ConfigureAwait(false))
        {
            if (value is null)
            {
                writer.WriteNullValue();
            }
            else
            {
                writer.WriteStringValue(value);
            }
        }

        await context.Response.BodyWriter.FlushAsync(context.RequestAborted).ConfigureAwait(false);
    }

    /// <summary>Answers <paramref name="status" /> with no body.</summary>
    /// <param name="context">The request.</param>
    /// <param name="status">The status.</param>
    public static void Empty(HttpContext context, int status)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Response.StatusCode = status;
    }

    /// <summary>Whether <paramref name="error" /> is a refusal — an answer for the caller rather than a fault.</summary>
    /// <param name="error">What the operation threw.</param>
    /// <returns>True for a <see cref="Conflict" />, <see cref="NotFound" />, <see cref="Forbidden" /> or <see cref="UnprocessableContent" />.</returns>
    public static bool IsRefusal(Exception error) => error is Conflict or NotFound or Forbidden or UnprocessableContent;

    /// <summary>Answers a refusal as a problem document (RFC 9457) with its status, its sentence and the fields it names.</summary>
    /// <param name="context">The request.</param>
    /// <param name="error">The refusal.</param>
    /// <returns>When the answer is written.</returns>
    public static Task Refuse(HttpContext context, Exception error)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(error);

        var status = error switch
        {
            NotAdmitted { IsAuthenticated: false } => StatusCodes.Status401Unauthorized,
            Forbidden => StatusCodes.Status403Forbidden,
            NotFound => StatusCodes.Status404NotFound,
            Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status422UnprocessableEntity,
        };

        var failures = error is IFieldFailures named ? named.Failures : [];
        return ApiProblem.Write(context, status, Sentence(error), failures, error);
    }

    private static string Sentence(Exception error) => error switch
    {
        Conflict conflict => conflict.Sentence,
        NotFound missing => missing.Sentence,
        Forbidden forbidden => forbidden.Sentence,
        UnprocessableContent unprocessable => unprocessable.Sentence,
        _ => error.Message,
    };
}
