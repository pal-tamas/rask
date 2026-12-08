using Microsoft.AspNetCore.Http;

namespace Rask.Api;

/// <summary>Says whether a request is for an API, and whether for one callers outside the app may reach.</summary>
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
    ///     Whether the request is for an outside API — one under <c>/external/</c>, which any caller may reach (its own
    ///     <c>[Authorize]</c> decides). Every other API answers only the app's own page.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>True for an API under <c>/external/</c>.</returns>
    public static bool IsOutsideApi(this HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return ApiAddress.IsOutside(context.Request.Path);
    }
}
