using Rask.Core;
using Rask.Core.Routing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated chain entries

namespace Rask.Wasm.Tests.Hosting;

/// <summary>
///     The WASM host writes the document around the App — the charset, the dark-mode script and the app's
///     stylesheet — into the page it bakes, so an App is a title and a router here as on the server.
/// </summary>
/// <remarks>
///     Driven through <c>RunAsync</c>'s prerender branch rather than the boot path: it is the one that
///     writes a file this test can read, and it is the path a crawler sees, where a missing stylesheet
///     would publish an unstyled page with a green build.
/// </remarks>
[Collection("RaskPrerenderEnvironment")]
public class PrerenderDocumentTests
{
    private const string RouteGroup = "PrerenderDocument";

    [Fact]
    public async Task A_baked_page_has_its_document_with_nothing_in_its_App()
    {
        var html = await BakeAsync(WasmHostBuilder.CreateDefault());

        Assert.Contains("charset=\"utf-8\"", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-appearance=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("rel=\"stylesheet\"", html, StringComparison.Ordinal);
    }

    private static async Task<string> BakeAsync(WasmHostBuilder host)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rask-prerender-doc-" + Guid.NewGuid().ToString("N")[..8]);
        using var routes = RouteTable.Isolate(withTheProcess: true);
        routes.Replace(RouteGroup, [new RouteRegistration(typeof(PlainPage), "/plain", null)]);
        Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, dir);

        try
        {
            await host.Run<PlainPage>();
            return File.ReadAllText(Path.Combine(dir, "plain", "index.html"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, null);
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { /* best effort */ }
        }
    }

    private sealed class PlainPage : Component
    {
        protected override Component? Render() => Div["plain"];
    }
}
