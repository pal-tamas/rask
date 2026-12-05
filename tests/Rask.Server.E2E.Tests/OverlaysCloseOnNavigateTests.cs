using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     What a layout opens over the page — a dropdown's popover, a controlled flyout — closes by itself when a link
///     inside it navigates, though the layout itself is not drawn again; and stays open for a filter inside it that only
///     moves the page's query. One journey: a popover's link to another page, the flyout's (its page hears OnClose), Back, a link
///     to the page already shown, and a filter that sets the page's query.
/// </summary>
/// <remarks>
///     Found in eszaf (2026-12-02): the bell's flyout stayed open over the products page its "Besorolás" link opened.
///     The runtime half is <c>rask-close-on-navigate.ts</c> (CloseOnNavigateTests on Jint); the WASM host shares the
///     module and the signal, and the site's journey covers it there.
/// </remarks>
public sealed class OverlaysCloseOnNavigateTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Popover = "[data-ui-popover]";
    private const string Flyout = "#bell-flyout";

    [Fact]
    public async Task A_layouts_popover_and_flyout_close_when_a_link_inside_them_navigates()
    {
        await using var session = await HookSession.OpenAsync<ShutApp>(
            playwright, path: "/shut/one", journey: nameof(OverlaysCloseOnNavigateTests));
        var page = session.Page;

        await session.StepAsync("a popover's link to another page closes the popover on the page it opened", async () =>
        {
            await LoadAsync(session);
            await OpenPopoverAsync(session);

            await page.ClickAsync("#pop-to-two");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Two");

            await WaitClosedAsync(page, Popover);
        });

        await session.StepAsync("a controlled flyout's link to another page closes it and its page hears OnClose", async () =>
        {
            await LoadAsync(session);
            await OpenFlyoutAsync(page);

            await page.ClickAsync("#flyout-to-two");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Two");

            await WaitClosedAsync(page, Flyout);
            await Expect(page.Locator("#flyout-state")).ToHaveTextAsync("open=False");
        });

        await session.StepAsync("Back to another page closes an open flyout", async () =>
        {
            await LoadAsync(session);
            await page.ClickAsync("#to-two");
            await Expect(page.Locator("#heading")).ToHaveTextAsync("Two");
            await OpenFlyoutAsync(page);

            await page.GoBackAsync();
            await Expect(page.Locator("#heading")).ToHaveTextAsync("One");

            await WaitClosedAsync(page, Flyout);
        });

        await session.StepAsync("a link to the page already shown closes the popover it is in", async () =>
        {
            await LoadAsync(session);
            await OpenPopoverAsync(session);

            await page.ClickAsync("#pop-to-one");

            await WaitClosedAsync(page, Popover);
            await Expect(page.Locator("#heading")).ToHaveTextAsync("One");
        });

        await session.StepAsync("a filter in the popover that sets the page's query leaves the popover open", async () =>
        {
            await LoadAsync(session);
            await OpenPopoverAsync(session);

            await page.ClickAsync("#pop-filter");
            // A replaced entry: no load for WaitForURL to wait on.
            await page.WaitForFunctionAsync("() => location.search === '?q=1'");
            await page.WaitForTimeoutAsync(300);

            Assert.True(await session.ShownAsync(Popover));
            Assert.Empty(session.PageErrors);
        });
    }

    private static async Task LoadAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/shut/one");
        await session.HooksLoadedAsync();
    }

    private static async Task OpenPopoverAsync(HookSession session)
    {
        await session.Page.ClickAsync("#pop-open");
        await session.Page.WaitForFunctionAsync("s => document.querySelector(s).matches(':popover-open')", Popover);
    }

    private static async Task OpenFlyoutAsync(IPage page)
    {
        await page.ClickAsync("#bell");
        await page.WaitForFunctionAsync("s => document.querySelector(s).matches(':modal')", Flyout);
        await Expect(page.Locator("#flyout-state")).ToHaveTextAsync("open=True");
    }

    private static Task WaitClosedAsync(IPage page, string selector) =>
        page.WaitForFunctionAsync(
            "s => { const e = document.querySelector(s); return !e.matches(':popover-open') && !e.matches(':modal'); }", selector);
}

/// <summary>A small app: a layout with a dropdown's popover and a bell's flyout, both full of links, and two pages.</summary>
public sealed partial class ShutApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Shut"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

/// <summary>
///     The layout: drawn once, so a navigation does not draw its overlays again — the shape of eszaf's notification
///     bell.
/// </summary>
[Route("/shut")]
public sealed partial class ShutLayout : Component
{
    private bool _open;

    protected override Component? Render() => Div[
        Header[
            Ui.Dropdown[
                Button.Id("pop-open")["Filters"],
                Ui.Popover[
                    NavLink.Href(Routes.ShutTwoPage()).Id("pop-to-two")["Two"],
                    NavLink.Href(Routes.ShutOnePage()).Id("pop-to-one")["One again"],
                    Button.Id("pop-filter").OnClick(() => { Go.With("q", "1"); })["Filter"]
                ]
            ],
            Button.Id("bell").OnClick(() => { _open = true; })["Bell"],
            P.Id("flyout-state")[$"open={_open}"],
            Ui.Dialog.Name("bell-flyout").Flyout().Open(_open).OnClose(() => { _open = false; })[
                NavLink.Href(Routes.ShutTwoPage()).Id("flyout-to-two")["Two"]
            ],
            Nav[NavLink.Href(Routes.ShutTwoPage()).Id("to-two")["Two"]]
        ],
        Main[Outlet]
    ];
}

[Route("one")]
[ParentRoute(typeof(ShutLayout))]
public sealed partial class ShutOnePage : Component
{
    protected override Component? Render() => H1.Id("heading")["One"];
}

[Route("two")]
[ParentRoute(typeof(ShutLayout))]
public sealed partial class ShutTwoPage : Component
{
    protected override Component? Render() => H1.Id("heading")["Two"];
}
