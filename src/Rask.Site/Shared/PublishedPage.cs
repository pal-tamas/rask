using System.Globalization;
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

    /// <summary>What is in each element whose id begins with <paramref name="start" />, by the rest of its id, in reading order.</summary>
    internal static Dictionary<string, string> InsideAll(string start)
    {
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        using var found = FindAll($"[id^=\"{start}\"]");
        for (var at = 0; at < found.GetPropertyAsInt32("length"); at++)
        {
            using var element = found.GetPropertyAsJSObject(at.ToString(CultureInfo.InvariantCulture))!;
            all.Add(element.GetPropertyAsString("id")![start.Length..], element.GetPropertyAsString("innerHTML") ?? "");
        }

        return all;
    }

    /// <summary>A file of the site, by the browser's own fetch: .NET's client is 60 KB more for the app to begin with.</summary>
    /// <exception cref="IOException">It cannot be had: no connection, or no such file.</exception>
    internal static async Task<string> Get(string address)
    {
        try
        {
            using var answer = await Fetch(address).ConfigureAwait(true);
            return answer.GetPropertyAsBoolean("ok") ? await Text(answer).ConfigureAwait(true) : throw new IOException($"{address} answers {answer.GetPropertyAsInt32("status")}.");
        }
        catch (JSException refused)
        {
            throw new IOException($"{address} cannot be had.", refused);
        }
    }

    [JSImport("globalThis.document.getElementById")]
    private static partial JSObject? Find(string id);

    [JSImport("globalThis.document.querySelectorAll")]
    private static partial JSObject FindAll(string selector);

    [JSImport("globalThis.fetch")]
    private static partial Task<JSObject> Fetch(string address);

    [JSImport("globalThis.Response.prototype.text.call")]
    private static partial Task<string> Text(JSObject answer);
}
