using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Globalization;
using Rask.Core.Routing;

namespace Rask.Wasm.Tests.Hosting;

/// <summary>A page as the publish writes it into the app's shell: read first, its runtime asked for after.</summary>
[Collection("RaskPrerenderEnvironment")]
public sealed class PublishedPageTests
{
    private const string Shell = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"/><base href="/"/>
        <link href="_framework/dotnet.abc123defg.js" rel="preload" as="script" fetchpriority="high" crossorigin="anonymous" integrity="sha256-x="/>
        <link rel="preload" href="/fonts/text.woff2" as="font"/><script type="importmap">{}</script></head>
        <body data-rask-root="wasm"><div class="rask-boot"></div><script src="main.js" type="module"></script></body></html>
        """;

    [Fact]
    public async Task A_page_fetches_no_runtime_ahead_and_the_empty_shell_beside_it_does()
    {
        var (page, shell) = await Publish(typeof(WordsPage));

        Assert.DoesNotContain("_framework/", page, StringComparison.Ordinal);
        Assert.Contains("/fonts/text.woff2", page, StringComparison.Ordinal);
        Assert.Contains("main.js", page, StringComparison.Ordinal);
        Assert.Contains("_framework/dotnet.abc123defg.js", shell, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(WordsPage), false)]
    [InlineData(typeof(PressPage), true)]
    public async Task A_page_with_a_handler_keeps_what_is_pressed_before_its_runtime(Type page, bool keeps) =>
        Assert.Equal(keeps, (await Publish(page)).Page.Contains("__raskEarly", StringComparison.Ordinal));

    [Fact]
    public async Task A_language_kept_while_a_page_is_drawn_leaves_the_publish_whole_where_no_browser_can_remember_it() =>
        Assert.Contains("kept hu", (await Publish(typeof(KeepingPage))).Page, StringComparison.Ordinal);

    private static async Task<(string Page, string Shell)> Publish(Type page)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rask-published-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "index.html"), Shell, TestContext.Current.CancellationToken);
        using var off = RaskCulture.UseInFlow(false);
        using var routes = RouteTable.Isolate();
        routes.Replace("PublishedPages", [new RouteRegistration(page, "/page", null)]);
        Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, dir);
        try
        {
            await WasmHostBuilder.CreateDefault().Run<RoutedApp>();

            return (await File.ReadAllTextAsync(Path.Combine(dir, "page", "index.html"), TestContext.Current.CancellationToken),
                await File.ReadAllTextAsync(Path.Combine(dir, "404.html"), TestContext.Current.CancellationToken));
        }
        finally
        {
            Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, null);
            Directory.Delete(dir, recursive: true);
        }
    }
}

public sealed partial class RoutedApp : Component
{
    protected override Component? Render() => Main[Router];
}

public sealed partial class WordsPage : Component
{
    protected override Component? Render() => [H1["Words"], P["Nothing here moves."]];
}

public sealed partial class PressPage : Component
{
    private int _presses;

    protected override Component? Render() => Button.OnClick(() => _presses++)[_presses];
}

public sealed partial class KeepingPage(IRaskCulturePersistence language) : Component
{
    private string _kept = "";

    protected override async Task OnMount()
    {
        await language.Save("hu", "hu");
        _kept = "kept hu";
    }

    protected override Component? Render() => P[_kept];
}
