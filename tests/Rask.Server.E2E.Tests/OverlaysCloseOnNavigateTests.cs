using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     What a layout opens over the page — a dropdown's popover, a controlled flyout — closes by itself when a link
///     inside it navigates, though the layout itself is not drawn again; and stays open for a filter inside it that only
///     moves the page's query. One journey: a popover's link to another page, the flyout's (its page hears OnClose), Back, a link
///     to the page already shown, and a filter that sets the page's query.
/// </summary>
/// <remarks>
///     The bell's flyout stayed open over the page its link opened.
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

    // One page's dialog open, the next page's own drawn in its place by the same frame: a press, a link, Back and Forward over both.
    [Fact]
    public async Task The_new_pages_own_dialog_is_open_when_a_navigation_leads_to_it()
    {
        await using var session = await HookSession.OpenAsync<ShutApp>(
            playwright, path: "/shut/asks", journey: nameof(OverlaysCloseOnNavigateTests) + "New");
        var page = session.Page;
        var asks = page.Locator("dialog:modal #on");
        var edits = page.Locator("dialog:modal #here");
        await session.HooksLoadedAsync();
        await Expect(asks).ToBeVisibleAsync();

        await session.StepAsync("a handler leads to a page with its dialog open", async () =>
        {
            await page.ClickAsync("#on");

            await Stays(edits, "/shut/edits?edit=new");
        });

        await session.StepAsync("Back shows the first page's again, and Forward the second's", async () =>
        {
            await page.GoBackAsync();
            await Stays(asks, "/shut/asks");

            await page.GoForwardAsync();
            await Stays(edits, "/shut/edits?edit=new");
        });

        await session.StepAsync("a link leads there as well", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/shut/asks");
            await session.HooksLoadedAsync();
            await page.ClickAsync("#to-edits");

            await Stays(edits, "/shut/edits?edit=5");
        });

        await session.StepAsync("closed by the reader it is told to its page, which takes it off the address", async () =>
        {
            await page.Keyboard.PressAsync("Escape");

            await page.WaitForFunctionAsync("() => location.pathname + location.search === '/shut/edits'");
            await Expect(edits).ToHaveCountAsync(0);
            Assert.Empty(session.PageErrors);
        });

        // Seen, and still there once whatever the page would have heard of it has been answered.
        async Task Stays(ILocator dialog, string address)
        {
            await Expect(dialog).ToBeVisibleAsync();
            await page.WaitForTimeoutAsync(400);
            await Expect(dialog).ToBeVisibleAsync();
            Assert.Equal(address, await page.EvaluateAsync<string>("() => location.pathname + location.search"));
        }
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
///     The layout: drawn once, so a navigation does not draw its overlays again — the shape of an app's notification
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

/// <summary>A page that opens with a dialog, whose button and link lead to another one's.</summary>
[Route("asks")]
[ParentRoute(typeof(ShutLayout))]
public sealed partial class ShutAsksPage : Component
{
    protected override Component? Render() => Dialog.Id("asks").Data(("rask-modal", "any"), ("rask-modal-open", "true"))[
        Button.Id("on").OnClick(() => Routes.ShutEditsPage(Edit: "new").Go())["On"],
        NavLink.Href(Routes.ShutEditsPage(Edit: "5")).Id("to-edits")["Edit 5"]];
}

/// <summary>A list whose editor is open while the address says so.</summary>
[Route("edits")]
[ParentRoute(typeof(ShutLayout))]
public sealed partial class ShutEditsPage : Component
{
    [QueryParam] public string? Edit { get; set; }

    protected override Component? Render() => Edit is null
        ? P["The list"]
        : Dialog.Id("edits").Data(("rask-modal", "any"), ("rask-modal-open", "true")).OnClose(() => Edit = null)[P.Id("here")[$"Editing {Edit}"]];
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
