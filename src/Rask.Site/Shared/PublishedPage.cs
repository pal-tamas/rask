using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Rask.Site;

/// <summary>The page as it stands in the browser, asked at once: before the app's first frame, a text is either there or not.</summary>
[SupportedOSPlatform("browser")]
internal static partial class PublishedPage
{
    /// <summary>How far down the reader is.</summary>
    internal static double ScrolledTo => JSHost.GlobalThis.GetPropertyAsDouble("scrollY");

    internal static bool Has(string id)
    {
        using var element = Find(id);
        return element is not null;
    }

    /// <summary>What is in an element, as HTML.</summary>
    internal static string? Inside(string id)
    {
        using var element = Find(id);
        return element?.GetPropertyAsString("innerHTML");
    }

    /// <summary>Scrolls to the section the address names, if it names one.</summary>
    internal static void GoToSection()
    {
        using var location = JSHost.GlobalThis.GetPropertyAsJSObject("location");
        if (location?.GetPropertyAsString("hash") is not { Length: > 1 } hash)
        {
            return;
        }

        using var section = Find(Uri.UnescapeDataString(hash[1..]));
        if (section is not null)
        {
            ScrollTo(section);
        }
    }

    [JSImport("globalThis.document.getElementById")]
    private static partial JSObject? Find(string id);

    [JSImport("globalThis.Element.prototype.scrollIntoView.call")]
    private static partial void ScrollTo(JSObject section);
}
