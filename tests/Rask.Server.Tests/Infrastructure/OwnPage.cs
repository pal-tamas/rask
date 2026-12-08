namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     What a page this host served sends with a request to an inside API: the page cookie, echoed in the
///     <c>rask-page</c> header. Without it an API under <c>/api</c> answers 404.
/// </summary>
internal static class OwnPage
{
    private const string Proof = "test-page";

    /// <summary>Marks the request as the app's own page's.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The same request.</returns>
    internal static HttpRequestMessage FromOwnPage(this HttpRequestMessage request)
    {
        request.Headers.Add("Cookie", "rask-page=" + Proof);
        request.Headers.Add("rask-page", Proof);
        return request;
    }
}
