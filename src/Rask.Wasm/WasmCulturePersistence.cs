using System.Runtime.InteropServices.JavaScript;
using Rask.Core.Globalization;

namespace Rask.Wasm;

/// <summary>Remembers a chosen culture in a cookie, as the server's host does.</summary>
/// <remarks>
///     Straight on the page's <c>document</c>, not through <c>Rask.Web</c>: its first call brings the wire format of every web type with it, which an app that
///     calls none would download for one cookie.
/// </remarks>
internal sealed class WasmCulturePersistence(RaskCultureOptions options) : IRaskCulturePersistence
{
    public Task Save(string culture, string uiCulture, CancellationToken cancellationToken = default)
    {
        // Off the browser (the publish that draws the pages) there is no page to remember it.
        if (OperatingSystem.IsBrowser())
        {
            using var document = JSHost.GlobalThis.GetPropertyAsJSObject("document");
            document?.SetProperty("cookie", RaskCultureCookie.Written(options, culture, uiCulture));
        }

        return Task.CompletedTask;
    }
}
