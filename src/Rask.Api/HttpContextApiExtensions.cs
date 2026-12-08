using Microsoft.AspNetCore.Http;

namespace Rask.Api;

/// <summary>Says whether a request is for an API, and whether for an external one, which callers outside the app may reach.</summary>
public static class HttpContextApiExtensions
{
    /// <summary>
    ///     Whether the request's address is an API: a path with an <c>api</c> segment (<c>/api/orders</c>,
    ///     <c>/external/api/wells</c>). An API answers JSON and problem documents, never a page.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>True for an API address.</returns>
    public static bool IsRaskApi(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ApiAddress.IsApi(context.Request.Path);
    }

    /// <summary>
    ///     Whether the request is for an external API, which any caller may reach (its own <c>[Authorize]</c> decides): one
    ///     under <c>/external/</c>, or — once routing has chosen it — an endpoint carrying <see cref="ExternalAttribute" />.
    ///     Every other API answers only the app's own page.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>True for an external API.</returns>
    public static bool IsExternalApi(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ApiAddress.IsExternal(context.Request.Path)
               || context.GetEndpoint()?.Metadata.GetMetadata<ExternalAttribute>() is not null;
    }
}
