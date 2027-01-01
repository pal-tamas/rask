using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     A prerendered page is read first and comes alive after: its runtime is asked for once the page is painted, at low priority, and taking over changes nothing
///     the reader has done. What he presses meanwhile is answered, once.
/// </summary>
public sealed class LateStartTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private readonly TaskCompletionSource _arrives = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    // The page as it is before its runtime, for as long as a test wants it.
    private async Task OpenWithNoRuntimeYetAsync(string address)
    {
        await Page.RouteAsync("**/_framework/dotnet.native.*.wasm", async route =>
        {
            await _arrives.Task;
            await route.ContinueAsync();
        });
        await Page.GotoAsync(address);
        await Expect(Page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);
        // What needs no .NET, the overlays and the folds, is there by now.
        await Page.WaitForFunctionAsync("() => window.__raskHost !== undefined");
    }

    private async Task TheRuntimeArrivesAsync()
    {
        _arrives.SetResult();
        await WaitForInteractiveAsync(60_000);
        await Expect(Page.Locator("html[data-rask-busy]")).ToHaveCountAsync(0);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/docs/guides/getting-started/")]
    public Task The_runtime_is_asked_for_after_the_page_is_painted_and_gives_way(string address) => RunAsync(async () =>
    {
        var priorities = new List<string>();
        var network = await Page.Context.NewCDPSessionAsync(Page);
        network.Event("Network.requestWillBeSent").OnEvent += (_, sent) =>
        {
            var request = sent!.Value.GetProperty("request");
            if (request.GetProperty("url").GetString()!.EndsWith(".wasm", StringComparison.Ordinal))
            {
                lock (priorities)
                {
                    priorities.Add(request.GetProperty("initialPriority").GetString()!);
                }
            }
        };
        await network.SendAsync("Network.enable");

        await Page.GotoAsync(address);
        await Expect(Page.Locator("link[href*='_framework/'][rel*='preload']")).ToHaveCountAsync(0);
        await WaitForInteractiveAsync(60_000);

        Assert.True(await Page.EvaluateAsync<bool>(
            """
            () => {
                const painted = performance.getEntriesByName('first-contentful-paint')[0].startTime;
                const loaded = performance.getEntriesByType('navigation')[0].loadEventStart;
                const asked = Math.min(...performance.getEntriesByType('resource').filter(e => e.name.includes('/_framework/')).map(e => e.startTime));
                return asked > painted && asked > loaded;
            }
            """));
        lock (priorities)
        {
            Assert.NotEmpty(priorities);
            Assert.All(priorities, static priority => Assert.Equal("Low", priority));
        }
    });

    [Fact]
    public Task Taking_over_leaves_the_reader_where_he_is() => RunAsync(async () =>
    {
        await OpenWithNoRuntimeYetAsync($"{Docs}/guides/routing/");
        var link = Page.Locator("main .markdown-body a").Nth(3);
        await link.EvaluateAsync("a => a.focus({ preventScroll: true })");
        await Page.EvaluateAsync("() => scrollTo({ top: 1200, behavior: 'instant' })");
        var at = await Page.EvaluateAsync<double>("() => scrollY");

        await TheRuntimeArrivesAsync();

        Assert.Equal(at, await Page.EvaluateAsync<double>("() => scrollY"));
        await Expect(link).ToBeFocusedAsync();
    });

    [Fact]
    public Task A_dialog_opened_and_typed_in_before_the_runtime_stays_as_it_is() => RunAsync(async () =>
    {
        await OpenWithNoRuntimeYetAsync("/ui/components/dialog/");
        await Page.Locator("[data-slot=dialog-trigger]:visible").First.ClickAsync();
        var typed = Page.Locator("dialog[open] input").First;
        await typed.FillAsync("typed early");

        await TheRuntimeArrivesAsync();

        await Expect(Page.Locator("dialog[open]")).ToHaveCountAsync(1);
        await Expect(typed).ToHaveValueAsync("typed early");
    });

    [Fact]
    public Task A_button_pressed_before_the_runtime_is_answered_once() => RunAsync(async () =>
    {
        await OpenWithNoRuntimeYetAsync($"{Docs}/guides/routing/");
        var button = Page.Locator("#nav-set-page1");
        await button.ClickAsync();
        await button.ClickAsync();
        await Expect(button).ToHaveAttributeAsync("aria-busy", "true");
        Assert.Equal("", new Uri(Page.Url).Query);

        await TheRuntimeArrivesAsync();

        await Expect(Page.Locator("#nav-query")).ToContainTextAsync("page=1");
        await Expect(button).Not.ToHaveAttributeAsync("aria-busy", "true");
    });
}
