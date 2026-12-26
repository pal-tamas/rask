using System.Runtime.InteropServices.JavaScript;

namespace Rask.Wasm.Authentication;

// Every request this tab sends to its own origin says it comes from the app's own page: the page cookie the server
// handed the page, echoed in the `rask-page` header. Rask's own inside endpoints answer nothing else — the app's own
// page only, same origin plus the cookie plus its echo, no IP rule (W7) — so the accounts client and anything else on
// the container's HttpClient reach them with no line of the app's own; the data channel carries the same echo in its
// hello (DataMode/DataChannelClient.cs). Read at each request, not once: a page load in another tab may have handed a new value.
internal sealed class OwnPageProof(Uri origin, Func<string?>? cookies = null) : DelegatingHandler
{
    private const string Header = Rask.Core.Live.DataModeWire.ProofHeader;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (IsOwnOrigin(request.RequestUri) && !request.Headers.Contains(Header) && Pick(cookies is null ? BrowserCookies() : cookies()) is { Length: > 0 } value)
        {
            request.Headers.TryAddWithoutValidation(Header, value);
        }

        return base.SendAsync(request, cancellationToken);
    }

    private bool IsOwnOrigin(Uri? uri) =>
        uri is { IsAbsoluteUri: true } absolute
        && Uri.Compare(absolute, origin, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private static string? BrowserCookies()
    {
        if (!OperatingSystem.IsBrowser())
        {
            return null;
        }

        using var document = JSHost.GlobalThis.GetPropertyAsJSObject("document");
        return document?.GetPropertyAsString("cookie");
    }

    private static string? Pick(string? cookies)
    {
        if (string.IsNullOrEmpty(cookies))
        {
            return null;
        }

        string? plain = null;
        foreach (var part in cookies.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith("__Host-rask-page=", StringComparison.Ordinal))
            {
                return part["__Host-rask-page=".Length..];
            }

            if (part.StartsWith("rask-page=", StringComparison.Ordinal))
            {
                plain = part["rask-page=".Length..];
            }
        }

        return plain;
    }
}
