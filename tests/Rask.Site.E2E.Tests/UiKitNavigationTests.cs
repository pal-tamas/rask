using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's navigation components (brand, breadcrumbs, navbar, navlist, pagination, profile and tabs) on their pages in
///     the UI tab, in a browser: where a link is actually a link. Three journeys — the tabs page, the pagination page and
///     the rest — each page loaded once.
/// </summary>
/// <remarks>
///     What a page renders before anything is pressed — the first tab selected, a disabled tab, a pager's links, its
///     current page, its spent Previous and its gaps — is <c>Rask.Old.Tests</c>' <c>UiTabsTests</c> and
///     <c>UiPaginationTests</c>.
/// </remarks>
public sealed class UiKitNavigationTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string RowsTop = "() => document.querySelector('#ui-pagination-rows').getBoundingClientRect().top";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_old_navigation_page_leads_to_tabs_whose_rows_answer_the_pointer_and_the_arrow_keys() => RunAsync(async () =>
    {
        var scope = Page.Locator("[data-testid='ui-tabs']");
        var state = scope.Locator("[data-testid='ui-tabs-state']");

        await StepAsync("the old navigation page sends the reader on to the tabs page", async () =>
        {
            await Page.GotoAsync($"{Docs}/ui/navigation/");

            await Expect(Page).ToHaveURLAsync(new Regex("/ui/tabs/$"),
                new PageAssertionsToHaveURLOptions { Timeout = 30_000 });
            await Expect(Page.Locator("main h1")).ToContainTextAsync("Tabs",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await WaitForInteractiveAsync();
        });

        await StepAsync("every Flux tabs example renders with a real size and shows its row", async () =>
        {
            await AssertRealSizesAsync("ui-tabs|ui-tabs-findable|ui-tabs-icons|ui-tabs-padded|ui-tabs-scrollable|ui-tabs-fade|ui-tabs-segmented|ui-tabs-segmented-icons|ui-tabs-segmented-sm|ui-tabs-pills|ui-tabs-dynamic|ui-tabs-disabled");

            foreach (var example in new[]
                     {
                         "ui-tabs", "ui-tabs-findable", "ui-tabs-icons", "ui-tabs-padded", "ui-tabs-scrollable", "ui-tabs-fade",
                         "ui-tabs-segmented", "ui-tabs-segmented-icons", "ui-tabs-segmented-sm", "ui-tabs-pills", "ui-tabs-dynamic",
                     })
            {
                await Expect(Page.Locator($"[data-testid='{example}'] [role='tablist']")).ToBeVisibleAsync();
            }
        });

        await StepAsync("clicking a tab shows its panel, tells the page its name and makes it the row's one tab stop", async () =>
        {
            await scope.GetByRole(AriaRole.Tab, new LocatorGetByRoleOptions { Name = "Account" }).ClickAsync();

            await Expect(state).ToHaveTextAsync("Selected: account.");
            await Expect(scope.GetByRole(AriaRole.Tabpanel)).ToHaveTextAsync("Your email address and how you sign in.");
            await Expect(Tab(scope, "Account")).ToHaveAttributeAsync("tabindex", "0");
            await Expect(Tab(scope, "Profile")).ToHaveAttributeAsync("tabindex", "-1");
        });

        await StepAsync("the arrow keys move focus and select as they go, around the ends", async () =>
        {
            await Tab(scope, "Account").FocusAsync();

            // Selection follows focus, as it does in Flux: no Enter, no Space.
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Expect(state).ToHaveTextAsync("Selected: profile.");
            await Expect(Tab(scope, "Profile")).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(state).ToHaveTextAsync("Selected: account.");
            await Expect(Tab(scope, "Account")).ToBeFocusedAsync();
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(state).ToHaveTextAsync("Selected: billing.");

            // Past the last tab is the first, and back again.
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(state).ToHaveTextAsync("Selected: profile.");
            await Page.Keyboard.PressAsync("ArrowLeft");
            await Expect(state).ToHaveTextAsync("Selected: billing.");
            await Page.Keyboard.PressAsync("ArrowUp");
            await Expect(state).ToHaveTextAsync("Selected: account.");
            await Expect(Tab(scope, "Account")).ToBeFocusedAsync();
        });

        await StepAsync("Tab leaves the row for the panel it opened", async () =>
        {
            // The focus is on the selected tab, where the arrows left it. One tab stop in the row: the next is the
            // panel, not the tab beside it.
            await Page.Keyboard.PressAsync("Tab");

            await Expect(scope.GetByRole(AriaRole.Tabpanel)).ToBeFocusedAsync();
        });

        await StepAsync("the arrow keys pass over a disabled tab", async () =>
        {
            var tabs = Page.Locator("[data-testid='ui-tabs-disabled'] [role='tab']");
            var (open, archived, failed) = (tabs.Nth(0), tabs.Nth(1), tabs.Nth(2));
            await open.FocusAsync();

            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(failed).ToBeFocusedAsync();
            await Expect(failed).ToHaveAttributeAsync("aria-selected", "true");
            await Page.Keyboard.PressAsync("ArrowLeft");

            await Expect(open).ToBeFocusedAsync();
            await Expect(open).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(archived).ToHaveAttributeAsync("aria-selected", "false");
        });

        await StepAsync("a bound segmented row selects what was clicked and the page has the last word", async () =>
        {
            var segmented = Page.Locator("[data-testid='ui-tabs-segmented']");
            var board = Tab(segmented, "Board");
            var list = Tab(segmented, "List");

            await board.ClickAsync();
            await Expect(board).ToHaveAttributeAsync("aria-selected", "true");

            // Bound to a property of the example: a handler that sets it re-renders the row, which reads the selection
            // back from the property and shows what the page chose.
            await segmented.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Back to the list" }).ClickAsync();
            await Expect(list).ToHaveAttributeAsync("aria-selected", "true");
            await Expect(board).ToHaveAttributeAsync("aria-selected", "false");

            await board.ClickAsync();
            await Expect(board).ToHaveAttributeAsync("aria-selected", "true");
        });

        await StepAsync("the add action adds a tab, selects nothing, and the arrows reach the new tab", async () =>
        {
            var dynamic = Page.Locator("[data-testid='ui-tabs-dynamic']");
            await Expect(dynamic.GetByRole(AriaRole.Tab)).ToHaveCountAsync(2);

            await dynamic.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add tab" }).ClickAsync();

            await Expect(dynamic.GetByRole(AriaRole.Tab)).ToHaveCountAsync(3);
            await Expect(dynamic.Locator("[role='tab'][aria-selected='true']")).ToHaveTextAsync("Tab #1");

            // The new tab has a panel of its own, and the arrows reach it without stopping on the action.
            await Tab(dynamic, "Tab #3").ClickAsync();
            await Expect(dynamic.GetByRole(AriaRole.Tabpanel)).ToHaveTextAsync("What Tab #3 holds.");
            await Page.Keyboard.PressAsync("ArrowRight");
            await Expect(dynamic.Locator("[role='tab'][aria-selected='true']")).ToHaveTextAsync("Tab #1");
        });
    });

    [Fact]
    public Task A_pager_moves_its_summary_and_current_page_draws_at_Flux_sizes_and_scrolls_its_list_into_view() => RunAsync(async () =>
    {
        await OpenUiPageAsync("pagination", "Pagination");
        var pager = Page.Locator("[data-testid='ui-pagination'] [data-ui-pagination]");

        await StepAsync("every pagination example renders with a real size", () =>
            AssertRealSizesAsync("ui-pagination|ui-pagination-simple|ui-pagination-large|ui-pagination-scroll|ui-pagination-links|ui-pagination-size"));

        await StepAsync("a pager with addresses shows only its spent Previous of the two it draws, and links page 2 to this page's address", async () =>
        {
            var links = Page.Locator("[data-testid='ui-pagination-links'] [data-ui-pagination]");

            await Expect(links.Locator("button[disabled][aria-label='« Previous']:visible")).ToHaveCountAsync(1);
            var href = await links.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "2", Exact = true }).GetAttributeAsync("href") ?? "";
            Assert.EndsWith("/ui/pagination/?page=2", href, StringComparison.Ordinal);
        });

        await StepAsync("choosing a page moves the summary and the current page", async () =>
        {
            await Expect(pager).ToContainTextAsync("Showing 1 to 5 of 24 results");

            await Button(pager, "3").ClickAsync();

            await Expect(pager).ToContainTextAsync("Showing 11 to 15 of 24 results");
            await Expect(pager.Locator("[aria-current='page']")).ToHaveTextAsync("3");
        });

        await StepAsync("on the last page Next stops being a control and Previous is one", async () =>
        {
            await Button(pager, "5").ClickAsync();

            // On the last page it is Next that is disabled (Flux's spent step: a disabled button), and Previous that is not.
            await Expect(pager).ToContainTextAsync("Showing 21 to 24 of 24 results");
            await Expect(pager.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next", Disabled = false })).ToHaveCountAsync(0);
            await Expect(pager.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Previous", Disabled = false })).ToHaveCountAsync(1);
            await Expect(pager.Locator("button[disabled][aria-label='Next »']:visible")).ToHaveCountAsync(1);
        });

        await StepAsync("the pager draws at Flux sizes and numbers its pages only from 640px", async () =>
        {
            await Expect(pager.Locator("[aria-current='page']")).ToBeVisibleAsync();
            var wide = await pager.Locator("[aria-current='page']").BoundingBoxAsync();
            await Page.SetViewportSizeAsync(390, 800);

            try
            {
                // Flux's numbers: a 24px current page; on a phone no numbers at all, and 32px arrows to press.
                Assert.Equal(24, wide!.Height, 1);
                await Expect(pager.Locator("[aria-current='page']")).ToBeHiddenAsync();
                var next = await pager.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next" }).BoundingBoxAsync();
                Assert.Equal(32, next!.Width, 1);
                Assert.Equal(32, next.Height, 1);
            }
            finally
            {
                await Page.SetViewportSizeAsync(1280, 720);
            }
        });

        await StepAsync("a simple pager has no numbers and ends where there is no more", async () =>
        {
            var simple = Page.Locator("[data-testid='ui-pagination-simple'] [data-ui-pagination]");
            await Expect(simple.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Disabled = false })).ToHaveCountAsync(1);

            // Flux 2.22's simple pager names its arrows as the counted one does.
            for (var page = 1; page < 5; page++)
            {
                await simple.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next" }).ClickAsync();
            }

            // Four presses reach the fifth page, the last one the demo has: Next is spent, Previous is not.
            await Expect(simple.Locator("button:last-child[disabled]")).ToHaveCountAsync(1);
            await Expect(simple.Locator("button:first-child:not([disabled])")).ToHaveCountAsync(1);
            await Expect(simple.Locator("[aria-disabled]")).ToHaveCountAsync(0);
            await Expect(simple).Not.ToContainTextAsync("Showing");
        });

        await StepAsync("a long pager leaves pages out either side of the current one", async () =>
        {
            var large = Page.Locator("[data-testid='ui-pagination-large'] [data-ui-pagination]");

            await Button(large, "10").ClickAsync();

            // 1 2 ... 7 8 9 [10] 11 12 13 ... 66 67
            await Expect(large.GetByText("...", new LocatorGetByTextOptions { Exact = true })).ToHaveCountAsync(2);
            await Expect(Button(large, "13")).ToBeVisibleAsync();
            await Expect(Button(large, "5")).ToHaveCountAsync(0);
        });

        await StepAsync("a new page size redraws the pager from the first page", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-pagination-size']");
            var sized = scope.Locator("[data-ui-pagination]");
            await sized.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next" }).ClickAsync();
            await sized.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next" }).ClickAsync();
            await Expect(sized).ToContainTextAsync("Showing 21 to 30 of 240 results");

            await scope.Locator("select").SelectOptionAsync("25");

            await Expect(sized).ToContainTextAsync("Showing 1 to 25 of 240 results");
            await Expect(sized.Locator("[aria-current='page']")).ToHaveTextAsync("1");
        });

        await StepAsync("choosing a page scrolls what ScrollTo names into view", async () =>
        {
            var scroll = Page.Locator("[data-testid='ui-pagination-scroll'] [data-ui-pagination]");

            // A short window: the pager sits near the foot of the document, and in a tall one the list above it
            // is in view however far the page scrolls. Here its first rows can be put above the top edge.
            await Page.SetViewportSizeAsync(1280, 300);

            try
            {
                await scroll.ScrollIntoViewIfNeededAsync();
                await Page.EvaluateAsync($"() => scrollBy(0, ({RowsTop})() + 40)");
                var before = await Page.EvaluateAsync<double>(RowsTop);

                await scroll.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next" }).ClickAsync();

                // The list starts again at the sixth order, with its top back at the top of the window.
                Assert.InRange(before, -42, -38);
                await Expect(Page.Locator("#ui-pagination-rows")).ToContainTextAsync("Order 6");
                await Page.WaitForFunctionAsync($"() => Math.abs(({RowsTop})()) < 2", null, new PageWaitForFunctionOptions { Timeout = 5_000 });
            }
            finally
            {
                await Page.SetViewportSizeAsync(1280, 720);
            }
        });
    });

    [Fact]
    public Task Brand_breadcrumbs_navbar_navlist_profile_and_avatar_draw_at_their_size_and_answer_the_keyboard() => RunAsync(async () =>
    {
        await StepAsync("every brand example renders with a real size", async () =>
        {
            await OpenUiPageAsync("brand", "Brand");

            await AssertRealSizesAsync("ui-brand|ui-brand-slot|ui-brand-only|ui-brand-header");
        });

        await StepAsync("every breadcrumbs example renders with a real size, and the separator is hidden after the last step", async () =>
        {
            await OpenUiPageAsync("breadcrumbs", "Breadcrumbs");
            await AssertRealSizesAsync("ui-breadcrumbs|ui-breadcrumbs-slashes|ui-breadcrumbs-icon|ui-breadcrumbs-ellipsis|ui-breadcrumbs-dropdown");
            var items = Page.Locator("[data-testid='ui-breadcrumbs'] [data-ui-breadcrumbs]").First.Locator("[data-ui-breadcrumbs-item]");

            await Expect(items).ToHaveCountAsync(3, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(items.Nth(0).Locator("svg").First).ToBeVisibleAsync();
            await Expect(items.Nth(2).Locator("svg").First).ToBeHiddenAsync();
            await Expect(items.Nth(2)).ToHaveTextAsync("Post");
        });

        await StepAsync("every navbar example renders with a real size, and the current item alone is underlined", async () =>
        {
            await OpenUiPageAsync("navbar", "Navbar");
            await AssertRealSizesAsync("ui-navbar|ui-navbar-icons|ui-navbar-badges|ui-navbar-dropdown");
            var nav = Page.Locator("[data-testid='ui-navbar'] nav");
            var home = nav.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Home" });
            var pricing = nav.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Pricing" });

            await Expect(home).ToHaveAttributeAsync("aria-current", "page", new LocatorAssertionsToHaveAttributeOptions { Timeout = 15_000 });
            await Expect(pricing).Not.ToHaveAttributeAsync("aria-current", "page");
            // Flux's underline: a 2px bar 12px under the item, which is the bottom edge of the navbar.
            Assert.Equal("2px", await home.EvaluateAsync<string>("a => getComputedStyle(a, '::after').height"));
            Assert.Equal("-12px", await home.EvaluateAsync<string>("a => getComputedStyle(a, '::after').bottom"));
            Assert.Equal("none", await pricing.EvaluateAsync<string>("a => getComputedStyle(a, '::after').content"));
        });

        await StepAsync("every navlist example renders with a real size, and an expandable group folds with a click and with the keyboard", async () =>
        {
            await OpenUiPageAsync("navlist", "Navlist");
            await AssertRealSizesAsync("ui-navlist|ui-navlist-groups|ui-navlist-collapsible|ui-navlist-badges");
            var nav = Page.Locator("[data-testid='ui-navlist-collapsible'] nav");
            var group = nav.Locator("details").First;
            var profile = group.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Profile" });

            // Open unless told otherwise, as Flux's is; the second group on the page was told.
            await Expect(profile).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await Expect(nav.Locator("details").Nth(1)).Not.ToHaveAttributeAsync("open", "");
            await group.Locator("summary").ClickAsync();
            await Expect(profile).ToBeHiddenAsync();

            // The heading kept the focus, and Enter and Space both work it: it is a <summary>.
            await Page.Keyboard.PressAsync("Enter");
            await Expect(profile).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("Space");
            await Expect(profile).ToBeHiddenAsync();
        });

        await StepAsync("every profile example renders with a real size", async () =>
        {
            await OpenUiPageAsync("profile", "Profile");

            await AssertRealSizesAsync("ui-profile|ui-profile-name|ui-profile-circle|ui-profile-initials|ui-profile-icon|ui-profile-menu");
        });

        await StepAsync("every avatar picture is one the site ships", async () =>
        {
            await OpenUiPageAsync("avatar", "Avatar");
            var pictures = Page.Locator("main img");
            await Expect(pictures.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            var sources = await pictures.EvaluateAllAsync<string[]>("imgs => imgs.map(i => i.src)");
            var origin = new Uri(Page.Url).GetLeftPart(UriPartial.Authority);

            Assert.NotEmpty(sources);
            Assert.All(sources, src => Assert.StartsWith(origin + "/", src, StringComparison.Ordinal));
            Assert.Contains(sources, src => src.Contains("/img/avatars/", StringComparison.Ordinal));
        });

        await StepAsync("an avatar picks its own colour and a group overlaps its faces", async () =>
        {
            // "Mara Lind" is ML, and ML is sky: sky-200 under sky-800, the hue Flux's CRC-32 picks for it.
            var mara = Page.Locator("[data-testid='ui-avatar-auto'] [data-ui-avatar]").First;
            await Expect(mara).ToHaveTextAsync("ML", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
            Assert.Equal(
                await Page.Locator("[data-testid='ui-avatar-colors'] [data-ui-avatar]").Nth(9)
                    .EvaluateAsync<string>("a => getComputedStyle(a).backgroundColor"),
                await mara.EvaluateAsync<string>("a => getComputedStyle(a).backgroundColor"));

            // Each avatar after the first sits 8px over the one before.
            var faces = Page.Locator("[data-testid='ui-avatar-groups'] [data-ui-avatar]:has-text('3+')").First
                .Locator("xpath=..").Locator("[data-ui-avatar]");
            var first = await faces.Nth(0).BoundingBoxAsync();
            var second = await faces.Nth(1).BoundingBoxAsync();
            Assert.Equal(32, second!.X - first!.X, 1);
        });
    });

    // Each example on the open page is on screen with a height of its own.
    private async Task AssertRealSizesAsync(string testids)
    {
        foreach (var id in testids.Split('|'))
        {
            var node = Page.Locator($"[data-testid='{id}']");
            await Expect(node).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            var box = await node.BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.True(box!.Height > 0, $"{id} rendered with zero height.");
        }
    }

    private static ILocator Tab(ILocator scope, string name) =>
        scope.GetByRole(AriaRole.Tab, new LocatorGetByRoleOptions { Name = name });

    private static ILocator Button(ILocator scope, string name) =>
        scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = name, Exact = true });
}
