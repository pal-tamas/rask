using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     A sidebar group folded on the prerendered page, before WebAssembly has taken it over, stays folded once it has. The
///     group is a native <c>&lt;details&gt;</c>, so it folds with no runtime at all; the first frame is the same render the
///     prerender wrote, and it used to write <c>open</c> back over the reader's fold — the docs journey's sidebar step
///     failed whenever its click beat the boot.
/// </summary>
public sealed class PrerenderedFoldWasmTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_group_folded_before_the_app_takes_over_stays_folded_after() => RunAsync(async () =>
    {
        // The runtime's binary is held until the reader has folded the group, so the takeover cannot come first.
        var fold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteAsync("**/_framework/dotnet.native.*.wasm", async route =>
        {
            await fold.Task;
            await route.ContinueAsync();
        });
        await Page.GotoAsync($"{Docs}/guides/forms/", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await Expect(Page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);

        var group = Page.Locator(".side-nav .nav-group:has(> summary:has-text(\"Frontend\"))").First;
        var routing = Page.Locator($".side-nav a.side-nav-link[href=\"{Docs}/guides/routing/\"]");
        await Expect(group).ToHaveAttributeAsync("open", "");
        await group.Locator("> summary").ClickAsync();
        await Expect(routing).ToBeHiddenAsync();

        fold.SetResult();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html[data-rask-busy]")).ToHaveCountAsync(0);

        await Expect(group).Not.ToHaveAttributeAsync("open", new System.Text.RegularExpressions.Regex(".*"));
        await Expect(routing).ToBeHiddenAsync();

        // Still the reader's to unfold, and the next render leaves that alone too.
        await group.Locator("> summary").ClickAsync();
        await Expect(routing).ToBeVisibleAsync();
    });

    [Fact]
    public Task A_menu_narrowed_before_the_app_takes_over_stays_narrowed_after() => RunAsync(async () =>
    {
        var typed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Page.RouteAsync("**/_framework/dotnet.native.*.wasm", async route =>
        {
            await typed.Task;
            await route.ContinueAsync();
        });
        await Page.GotoAsync($"{Docs}/guides/forms/", new PageGotoOptions { WaitUntil = WaitUntilState.DOMContentLoaded });
        await Expect(Page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);
        var filter = Page.Locator(".side-nav .side-nav-search input");
        var entries = Page.Locator(".side-nav").GetByRole(AriaRole.Link);

        await filter.FillAsync("long lists");
        await Expect(entries).ToHaveTextAsync(["Long lists"]);
        typed.SetResult();
        await WaitForInteractiveAsync();
        await Expect(Page.Locator("html[data-rask-busy]")).ToHaveCountAsync(0);

        await Expect(filter).ToHaveValueAsync("long lists");
        await Expect(entries).ToHaveTextAsync(["Long lists"]);
    });
}
