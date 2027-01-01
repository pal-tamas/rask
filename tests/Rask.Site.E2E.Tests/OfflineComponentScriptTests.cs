using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     A WebAssembly app opened again and then taken offline draws a component it has never drawn online: the behaviour each
///     component brings is a script of its own (<c>rask-hook-table.ts</c>), and the service worker keeps them all with the first.
/// </summary>
public sealed class OfflineComponentScriptTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_first_calendar_drawn_offline_picks_a_day() => RunAsync(async () =>
    {
        // The first visit registers the worker; the second is the one it hears.
        // A page that starts the app: a still one brings no runtime for the pages after it.
        await OpenUiPageAsync("button", "Button");
        await Page.WaitForFunctionAsync("() => navigator.serviceWorker.controller !== null");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Page.WaitForFunctionAsync("async () => !!(await caches.match(new URL('rask-hooks/calendar.js', document.baseURI)))");
        var asked = await Page.EvaluateAsync<int>("() => performance.getEntriesByType('resource').filter(e => e.name.endsWith('/rask-hooks/calendar.js')).length");

        await Page.Context.SetOfflineAsync(true);
        await Page.Locator("a[href*='/ui/calendar']").First.ClickAsync();
        await Expect(Page.Locator("main h1")).ToContainTextAsync("Calendar");
        await Page.Locator("[data-testid='ui-calendar'] td[data-date] button:not([disabled])").Nth(10).ClickAsync();

        await Expect(Page.GetByTestId("ui-calendar-state")).ToContainTextAsync("Chosen: ");
        Assert.Equal(0, asked);
        await Page.Context.SetOfflineAsync(false);
    });

    /// <summary>An address opened for the first time with no network draws itself, not the home page whose file every address once got.</summary>
    [Fact]
    public Task An_address_never_seen_before_opens_offline_as_itself() => RunAsync(async () =>
    {
        // A page that starts the app: a still one brings no runtime for the pages after it.
        await OpenUiPageAsync("button", "Button");
        await Page.WaitForFunctionAsync("() => navigator.serviceWorker.controller !== null");
        await Page.ReloadAsync();
        await WaitForInteractiveAsync();
        await Page.WaitForFunctionAsync("async () => !!(await caches.match(new URL('404.html', document.baseURI)))");
        var unseen = await Page.Locator("a[href*='/ui/calendar']").First.EvaluateAsync<string>("a => a.href");

        await Page.Context.SetOfflineAsync(true);
        await Page.GotoAsync(unseen);
        // The empty shell: nothing of the page is there before .NET has started and drawn its first frame.
        await Page.WaitForFunctionAsync("() => window.__raskPainted === true");

        await Expect(Page.Locator("main h1")).ToContainTextAsync("Calendar");
        await Page.Context.SetOfflineAsync(false);
    });
}
