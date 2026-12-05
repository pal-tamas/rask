using Microsoft.AspNetCore.Http;

namespace Rask.Server;

/// <summary>
///     What a minimal API endpoint answers that is not a write's outcome. A write's refusal needs nothing here: an
///     endpoint lets the <see cref="Conflict" />, <see cref="NotFound" />, <see cref="UnprocessableContent" /> or
///     <see cref="Forbidden" /> it meets go, and Rask answers its status with a problem document carrying its sentence.
/// </summary>
public static class Response
{
    /// <summary>
    ///     303 See Other to <paramref name="url" />: after a POST, the browser GETs <paramref name="url" /> — a sign-in
    ///     form's next page, say. HTTP only.
    /// </summary>
    /// <param name="url">Where the browser goes next.</param>
    public static IResult SeeOther(string url)
    {
        ArgumentException.ThrowIfNullOrEmpty(url);
        return new SeeOtherResult(url);
    }

    private sealed class SeeOtherResult(string url) : IResult
    {
        public Task ExecuteAsync(HttpContext httpContext)
        {
            ArgumentNullException.ThrowIfNull(httpContext);
            httpContext.Response.StatusCode = StatusCodes.Status303SeeOther;
            httpContext.Response.Headers.Location = url;
            return Task.CompletedTask;
        }
    }
}
