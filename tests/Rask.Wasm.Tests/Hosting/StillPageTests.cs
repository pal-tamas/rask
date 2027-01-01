using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Browser;
using Rask.Core.Globalization;
using Rask.Core.Routing;
using Rask.Values;

namespace Rask.Wasm.Tests.Hosting;

/// <summary>
///     Which prerendered pages never start the app: those with nothing in them that would come alive. Whatever could be, keeps its page as every page was, and the
///     publish says how many there are of each and why.
/// </summary>
[Collection("RaskPrerenderEnvironment")]
public sealed class StillPageTests
{
    private const string Shell = """
        <!doctype html><html lang="en"><head><meta charset="utf-8"/><base href="/"/>
        <link href="_framework/dotnet.abc123defg.js" rel="preload" as="script" fetchpriority="high" crossorigin="anonymous" integrity="sha256-x="/>
        <link rel="preload" href="/fonts/text.woff2" as="font"/><script type="importmap">{}</script></head>
        <body data-rask-root="wasm"><div class="rask-boot"></div><script src="main.js" type="module"></script></body></html>
        """;

    [Fact]
    public async Task A_page_of_words_and_links_is_still_and_fetches_no_runtime_ahead()
    {
        var (page, said) = await Publish(typeof(WordsPage));

        Assert.Matches("<html[^>]* data-rask-still", page);
        Assert.Contains("data-rask-prerendered", page, StringComparison.Ordinal);
        Assert.DoesNotContain("_framework/", page, StringComparison.Ordinal);
        Assert.Contains("/fonts/text.woff2", page, StringComparison.Ordinal);
        Assert.Contains("main.js", page, StringComparison.Ordinal);
        Assert.Contains("1 of 1 page(s) are still", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_still_page_carries_the_apps_web_manifest_which_its_start_would_link()
    {
        var (page, _) = await Publish(typeof(WordsPage), static host => host.UsePwa(new WebAppManifest { Name = "Tea & <b>" }));

        Assert.Contains("<script type=\"application/json\" data-rask-manifest>{\"name\":\"Tea ", page, StringComparison.Ordinal);
        Assert.DoesNotContain("<b>", page, StringComparison.Ordinal);
    }

    public static TheoryData<string> WaysToRunIt() => ["its type", "one made already", "a factory"];

    [Theory]
    [MemberData(nameof(WaysToRunIt))]
    public async Task An_app_that_runs_something_of_its_own_starts_on_every_page(string registered)
    {
        var (page, said) = await Publish(typeof(WordsPage), host => _ = registered switch
        {
            "its type" => host.Services.AddHostedService<Watering>(),
            "one made already" => host.Services.AddSingleton<Microsoft.Extensions.Hosting.IHostedService>(new Watering()),
            _ => host.Services.AddHostedService(static _ => new Watering()),
        });

        Assert.DoesNotContain("data-rask-still", page, StringComparison.Ordinal);
        Assert.Contains("the app runs Watering", said, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(typeof(PressPage), "it answers what a reader does")]
    [InlineData(typeof(NestedPressPage), "it answers what a reader does")]
    [InlineData(typeof(MountPage), "MountPage has an OnMount")]
    [InlineData(typeof(InheritedPage), "InheritedPage has an OnRendered")]
    [InlineData(typeof(NestedMountPage), "MountPage has an OnMount")]
    [InlineData(typeof(QueryPage), "QueryPage reads data")]
    [InlineData(typeof(DisposablePage), "DisposablePage has something to let go of")]
    [InlineData(typeof(TimerPage), "TimerPage has a timer")]
    [InlineData(typeof(BasketPage), "it asks for Basket")]
    [InlineData(typeof(AskingPage), "it asks for Basket")]
    [InlineData(typeof(ShelfPage), "it asks for Shelf<Basket>")]
    [InlineData(typeof(KeyedPage), "it asks for Basket")]
    [InlineData(typeof(MaybeKeyedPage), "it asks for Basket")]
    [InlineData(typeof(ClockPage), "it says what time it is")]
    [InlineData(typeof(HandedClockPage), "it asks for TimeProvider")]
    [InlineData(typeof(QueryParamPage), "QueryParamPage reads Tab from the address's query")]
    [InlineData(typeof(RouteQueryPage), "it reads the address's query")]
    [InlineData(typeof(SignedInPage), "it asks for IUserProvider")]
    [InlineData(typeof(BrowserPage), "BrowserPage has an OnFirstRender")]
    public async Task A_page_with_anything_that_could_come_alive_starts_the_app_and_the_publish_says_why(Type live, string why)
    {
        var (page, said) = await Publish(live);

        Assert.DoesNotContain("data-rask-still", page, StringComparison.Ordinal);
        Assert.Contains("_framework/dotnet.abc123defg.js", page, StringComparison.Ordinal);
        Assert.Contains("0 of 1 page(s) are still", said, StringComparison.Ordinal);
        Assert.Contains("1 start(s) it: " + why, said, StringComparison.Ordinal);
    }

    // What is the reader's and yet the same page: the stylesheet, or the browser, makes the difference, and the app's zone is no reader's.
    [Theory]
    [InlineData(typeof(LooksPage), "dark:bg-black")]
    [InlineData(typeof(ZonePage), "14:00 in Budapest")]
    [InlineData(typeof(PathPage), "/page/")]
    [InlineData(typeof(SeededPage), "drawn with a seed")]
    public async Task A_page_that_is_the_same_for_every_reader_is_still(Type still, string says)
    {
        using var zone = AmbientClock.UseZone(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest"));

        var (page, _) = await Publish(still);

        Assert.Contains("data-rask-still", page, StringComparison.Ordinal);
        Assert.Contains(says, page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_that_keeps_a_language_as_it_is_drawn_is_published_where_no_browser_can_remember_it()
    {
        var (page, _) = await Publish(typeof(KeepingPage));

        Assert.Contains("kept hu", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_drawn_after_one_that_reads_the_query_is_still_all_the_same()
    {
        var (page, said) = await Publish(typeof(WordsPage), before: typeof(RouteQueryPage));

        Assert.Contains("data-rask-still", page, StringComparison.Ordinal);
        Assert.Contains("1 of 2 page(s) are still", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_that_asks_for_what_the_app_does_not_have_is_still()
    {
        var (page, _) = await Publish(typeof(NobodyPage));

        Assert.Contains("data-rask-still", page, StringComparison.Ordinal);
        Assert.Contains("nobody, nobody, 0", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_of_an_app_in_one_language_is_still()
    {
        var (page, _) = await Publish(typeof(WordsPage), static host => host.UseCulture(static c => c.SupportedCultures.Add(Culture.Hu)));

        Assert.Contains("data-rask-still", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_read_in_several_languages_at_one_address_starts_the_app_to_find_the_readers()
    {
        var (page, said) = await Publish(typeof(WordsPage), static host => host.UseCulture(static c =>
        {
            c.SupportedCultures.Add(Culture.Hu);
            c.SupportedCultures.Add(Culture.En);
        }));

        Assert.DoesNotContain("data-rask-still", page, StringComparison.Ordinal);
        Assert.Contains("several languages at one address", said, StringComparison.Ordinal);
    }

    private static async Task<(string Page, string Said)> Publish(Type page, Action<WasmHostBuilder>? configure = null, Type? before = null)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rask-still-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "index.html"), Shell, TestContext.Current.CancellationToken);
        using var off = RaskCulture.UseInFlow(false);
        using var routes = RouteTable.Isolate();
        routes.Replace("StillPages", [.. before is null ? [] : new[] { new RouteRegistration(before, "/before", null) }, new RouteRegistration(page, "/page", null)]);
        Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, dir);
        var console = Console.Out;
        await using var said = new StringWriter();
        Console.SetOut(said);
        try
        {
            var host = WasmHostBuilder.CreateDefault();
            host.Services.AddSingleton<Basket>();
            host.Services.AddSingleton<Shelf<Basket>>();
            host.Services.AddSingleton(TimeProvider.System);
            host.Services.AddSingleton<IUserProvider, NobodySignedIn>();
            host.Services.AddKeyedSingleton<Basket>("gifts");
            configure?.Invoke(host);
            await host.Run<RoutedApp>();

            return (await File.ReadAllTextAsync(Path.Combine(dir, "page", "index.html"), TestContext.Current.CancellationToken), said.ToString());
        }
        finally
        {
            Console.SetOut(console);
            Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, null);
            Directory.Delete(dir, recursive: true);
        }
    }
}

/// <summary>A service that runs for as long as the app is open.</summary>
public sealed class Watering : Microsoft.Extensions.Hosting.BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.CompletedTask;
}

/// <summary>What an app holds for as long as it runs.</summary>
public sealed class Basket
{
    public int Count { get; set; }
}

public sealed partial class RoutedApp : Component
{
    protected override Component? Render() => Main[Router];
}

public sealed partial class WordsPage : Component
{
    protected override Component? Render() => [H1["Words"], P["Nothing here moves."], A.Href("/page")["Again"], Details[Summary["More"], P["The browser folds it."]]];
}

public sealed partial class PressPage : Component
{
    private int _presses;

    protected override Component? Render() => Button.OnClick(() => _presses++)[_presses];
}

public sealed partial class NestedPressPage : Component
{
    protected override Component? Render() => Div[P["Around it"], PressPage];
}

public partial class MountPage : Component
{
    private string _words = "";

    protected override Task OnMount()
    {
        _words = "mounted";
        return Task.CompletedTask;
    }

    protected override Component? Render() => P[_words];
}

public abstract partial class RenderedBase : Component
{
    protected override Task OnRendered() => Task.CompletedTask;
}

public sealed partial class InheritedPage : RenderedBase
{
    protected override Component? Render() => P["Its base does the work."];
}

public sealed partial class NestedMountPage : Component
{
    protected override Component? Render() => Div[MountPage];
}

public sealed partial class QueryPage : Component
{
    private Query<string> Words => Query(() => Task.FromResult("read"));

    protected override Component? Render() => P[Words.Data];
}

public sealed partial class DisposablePage : Component, IDisposable
{
    public void Dispose() => GC.SuppressFinalize(this);

    protected override Component? Render() => P["Held"];
}

public sealed partial class TimerPage : Component
{
#pragma warning disable CS0169, CA1823, S1144 // that it is there is what is asked
    private readonly PeriodicTimer? _tick;
#pragma warning restore CS0169, CA1823, S1144

    protected override Component? Render() => P["Ticks"];
}

public sealed partial class BasketPage(Basket basket) : Component
{
    protected override Component? Render() => P[basket.Count];
}

public sealed partial class AskingPage(IServiceProvider services) : Component
{
    protected override Component? Render() => P[services.GetRequiredService<Basket>().Count];
}

/// <summary>A service of several kinds.</summary>
public sealed class Shelf<T>
    where T : new()
{
    public T First { get; } = new();
}

public sealed partial class ShelfPage(Shelf<Basket> shelf) : Component
{
    protected override Component? Render() => P[shelf.First.Count];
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

public sealed partial class KeyedPage(IServiceProvider services) : Component
{
    protected override Component? Render() => P[services.GetRequiredKeyedService<Basket>("gifts").Count];
}

public sealed partial class MaybeKeyedPage(IServiceProvider services) : Component
{
    protected override Component? Render() => P[services.GetKeyedService<Basket>("gifts")?.Count ?? 0];
}

/// <summary>What no app registers.</summary>
public sealed class Nobody;

public sealed partial class NobodyPage(IServiceProvider services) : Component
{
    protected override Component? Render() =>
        P[$"{Name(services.GetService<Nobody>())}, {Name(services.GetRequiredService<IServiceProvider>().GetKeyedService<Nobody>("gifts"))}, {services.GetServices<Nobody>().Count()}"];

    private static string Name(Nobody? one) => one is null ? "nobody" : "somebody";
}

public sealed partial class ZonePage : Component
{
    protected override Component? Render() =>
        P[string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{TimeZoneInfo.ConvertTimeFromUtc(new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Utc), Clock.Zone):HH:mm} in Budapest")];
}

/// <summary>An app where nobody has signed in, which the publish can't know of a reader.</summary>
public sealed class NobodySignedIn : IUserProvider
{
    public System.Security.Claims.ClaimsPrincipal Current { get; } = new(new System.Security.Claims.ClaimsIdentity());

    public bool IsLoading => false;

    public event EventHandler? Changed
    {
        add { }
        remove { }
    }
}

public sealed partial class SignedInPage : Component
{
    protected override Component? Render() => Authorize()[P["For one who has signed in"]];
}

public sealed partial class LooksPage : Component
{
    protected override Component? Render() => Div.Class("bg-white dark:bg-black md:flex")["By the scheme and the width"];
}

public sealed partial class PathPage(RouteState route) : Component
{
    protected override Component? Render() => P[route.Path];
}

public sealed partial class SeededPage : Component
{
    protected override Component? Render() => P[new Random(42).Next() >= 0 ? "drawn with a seed" : ""];
}

public sealed partial class HandedClockPage(TimeProvider clock) : Component
{
    protected override Component? Render() => P[clock.GetUtcNow().Year];
}

[Route("/still/tabbed")]
public sealed partial class QueryParamPage : Component
{
    [QueryParam]
    public string? Tab { get; set; }

    protected override Component? Render() => P[Tab ?? "first"];
}

public sealed partial class RouteQueryPage(RouteState route) : Component
{
    protected override Component? Render() => P[route.Query.Count];
}

/// <summary>What the browser keeps or measures, its storage or its width, is asked once the page is painted: a call to it has no answer before.</summary>
public sealed partial class BrowserPage : Component
{
    private string _kept = "nothing kept";

    protected override Task OnFirstRender()
    {
        _kept = "asked";
        return Task.CompletedTask;
    }

    protected override Component? Render() => P[_kept];
}

public sealed partial class ClockPage : Component
{
    protected override Component? Render() => P[Clock.Today.Year];
}
