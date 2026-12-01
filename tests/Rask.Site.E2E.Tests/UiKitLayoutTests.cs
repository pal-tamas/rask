using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's layouts in a browser: the header and sidebar pages' framed demos, the demo pages themselves, and the
///     docs' own sidebar, which is the kit's — a journey per page or demo, each over as few loads as it can be.
/// </summary>
/// <remarks>
///     What the kit's typography and checked controls render — the heading's level as its element, an external link's
///     <c>rel</c>, a link-as-button's <c>type</c> — is <c>Rask.Ui.Tests</c>' <c>UiHeadingTests</c> and <c>UiLinkTests</c>.
/// </remarks>
public sealed class UiKitLayoutTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // Every frame the sidebar is painted in after a reload, with what could have made it wide: how far the
    // document had got, whether the hooks bundle had run, whether the app had rendered over the prerendered
    // page (the box is then another element), and whether the box was checked.
    private const string FrameRecorder =
        "window.__frames=[];(function f(){var s=document.querySelector('[data-ui-sidebar]');"
        + "if(s){var b=document.getElementById('sidebar-rail');"
        + "if(b&&!window.__box)window.__box=b;"
        + "window.__frames.push(Math.round(s.getBoundingClientRect().width)+' '+document.readyState"
        + "+(performance.getEntriesByType('resource').some(function(e){return e.name.indexOf('rask-hooks')>=0&&e.responseEnd>0})?' hooks':' no-hooks')"
        + "+(b===window.__box?' prerendered-box':' app-box')+(b&&b.checked?' checked':' unchecked'));}"
        + "requestAnimationFrame(f);})();";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_header_page_is_reached_from_the_old_layout_page_frames_its_demos_and_opens_one_fullscreen() => RunAsync(async () =>
    {
        // The old page goes on to the header page as it mounts, so the journey's one load is that page's.
        await StepAsync("the old layout page sends the reader on to the header page", async () =>
        {
            await Page.GotoAsync($"{Docs}/ui/layout/");

            await Expect(Page).ToHaveURLAsync(new Regex("/ui/header/$"), new PageAssertionsToHaveURLOptions { Timeout = 30_000 });
            await Expect(Page.Locator("main h1")).ToContainTextAsync("Header", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await WaitForInteractiveAsync();
        });

        await StepAsync("every header example frames its demo, drawn whole", () =>
            EveryLayoutExampleFramesItsDemoAsync("ui-header|ui-header-inset|ui-header-sidebar"));

        await StepAsync("fullscreen opens the demo as a page of its own, the account pushed to the header's end", async () =>
        {
            await Page.Locator("[data-testid='ui-header']").GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Fullscreen" }).ClickAsync();

            await Expect(Page).ToHaveURLAsync(new Regex("/demo/header/$"), new PageAssertionsToHaveURLOptions { Timeout = 30_000 });
            // The spacer pushes the account to the far end of the header.
            var header = (await Page.Locator("[data-ui-header]").BoundingBoxAsync())!;
            var account = (await Page.Locator("[data-ui-header] [data-ui-profile]").BoundingBoxAsync())!;
            Assert.True(header.X + header.Width - (account.X + account.Width) < 48, "the spacer did not push the account to the end.");
        });

        await StepAsync("the header's icon-only items carry Flux's label and are forty pixels wide", async () =>
        {
            await WaitForInteractiveAsync();
            var search = Page.Locator("[data-ui-navbar-items][label='Search']");

            await Expect(search).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            Assert.Equal(40, (int)Math.Round((await search.BoundingBoxAsync())!.Width));
        });
    });

    [Fact]
    public Task The_collapsible_sidebar_folds_to_a_rail_that_tells_its_labels_opens_its_groups_and_is_never_drawn_wide_after_a_reload() => RunAsync(async () =>
    {
        var sidebar = Page.Locator("[data-ui-sidebar]");
        var rail = Page.Locator("#sidebar-rail");
        var collapse = Page.Locator("[data-ui-sidebar-collapse] label:visible").First;
        var tooltip = Page.Locator("[data-ui-sidebar-nav] > [data-ui-tooltip]").Nth(1);
        var item = tooltip.Locator("a[data-ui-sidebar-item]");
        var bubble = tooltip.Locator("[data-ui-tooltip-content]");
        var group = Page.Locator("[data-ui-sidebar-group-dropdown]");
        var groupButton = group.Locator("> button");
        var menu = group.Locator("[role='menu']");

        await StepAsync("every sidebar example frames its demo, drawn whole", async () =>
        {
            await OpenUiPageAsync("sidebar", "Sidebar");
            await EveryLayoutExampleFramesItsDemoAsync("ui-sidebar|ui-sidebar-inset|ui-sidebar-header|ui-sidebar-collapsible");
        });

        // The collapsible sidebar's demo as a page of its own, reached from its Fullscreen, with no choice stored yet.
        await Page.EvaluateAsync("() => localStorage.removeItem('flux-sidebar-collapsed-desktop')");
        await Page.Locator("[data-testid='ui-sidebar-collapsible']")
            .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Fullscreen" }).ClickAsync();
        await Expect(sidebar).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
        await WaitForInteractiveAsync();

        await StepAsync("a wide sidebar shows no tooltip over an item and no menu button for a group", async () =>
        {
            await item.HoverAsync();

            await Expect(bubble).ToBeHiddenAsync();
            await Expect(groupButton).ToBeHiddenAsync();
        });

        await StepAsync("a collapsed rail says an item's label in a tooltip beside it", async () =>
        {
            await collapse.ClickAsync();
            await Expect(sidebar).ToHaveCSSAsync("width", "56px");
            await Page.Mouse.MoveAsync(900, 500);
            await item.HoverAsync();

            await Expect(bubble).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await Expect(bubble).ToHaveTextAsync("Inbox");
            await Expect(item).ToHaveAttributeAsync("aria-describedby", await bubble.GetAttributeAsync("id") ?? "");
            var (link, tip) = ((await item.BoundingBoxAsync())!, (await bubble.BoundingBoxAsync())!);
            Assert.Equal(link.X + link.Width + 5, tip.X, 1.0);
            Assert.Equal(link.Y + (link.Height / 2), tip.Y + (tip.Height / 2), 1.0);
        });

        await StepAsync("a group in the rail opens its items as a menu under the pointer and from the keyboard", async () =>
        {
            await Page.Mouse.MoveAsync(900, 500);

            // The pointer: open while it is on the icon or the menu, shut once it is on neither.
            var icon = (await groupButton.BoundingBoxAsync())!;
            await Page.Mouse.MoveAsync(icon.X + (icon.Width / 2), icon.Y + (icon.Height / 2), new MouseMoveOptions { Steps = 4 });
            await Expect(menu).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await Expect(menu.GetByRole(AriaRole.Menuitem)).ToHaveTextAsync(["Marketing site", "Android app", "Brand guidelines"]);
            await Expect(menu.Locator("[data-ui-menu-heading]")).ToHaveTextAsync("Favorites");
            var panel = (await menu.BoundingBoxAsync())!;
            Assert.Equal(icon.X + icon.Width + 5, panel.X, 1.0);
            Assert.Equal(icon.Y, panel.Y, 1.0);
            await Page.Mouse.MoveAsync(panel.X + 40, icon.Y + (icon.Height / 2));
            await Expect(menu).ToBeVisibleAsync();
            // A move is looked at once in 100 ms, as on Flux, and the one onto the menu was: the pointer rests first.
            await Page.WaitForTimeoutAsync(150);
            await Page.Mouse.MoveAsync(900, 500);
            await Expect(menu).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 15_000 });

            // The keyboard: Enter opens it, the arrows walk its rows, Escape hands the focus back to the icon.
            await groupButton.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(menu).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(menu.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Marketing site" })).ToBeFocusedAsync(
                new LocatorAssertionsToBeFocusedOptions { Timeout = 15_000 });
            await Page.Keyboard.PressAsync("Escape");
            await Expect(menu).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 15_000 });
            await Expect(groupButton).ToBeFocusedAsync();

            // A row is the group's own link: picking it follows it.
            await Page.Keyboard.PressAsync("Enter");
            await Expect(menu.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Android app" }))
                .ToHaveAttributeAsync("href", "#");
        });

        await StepAsync("a collapsed rail is still collapsed after a reload and never drawn wide", async () =>
        {
            // Collapsed two steps back, on a page of the running app, so the runtime that stores the choice heard it.
            await Expect(rail).ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
            await Page.WaitForFunctionAsync("() => localStorage.getItem('flux-sidebar-collapsed-desktop') === 'true'");
            // Every width the sidebar is painted at after each reload from here on, from the first frame: a flash would
            // be a wide one.
            await Page.AddInitScriptAsync(FrameRecorder);

            await ReloadAndSeeTheRailNeverDrawnWideAsync();
        });

        await StepAsync("a collapsed rail is never drawn wide however late the behaviour hooks arrive", async () =>
        {
            // A slow network for that one file: the app boots and renders long before its hooks are there.
            const string hooks = "**/rask-hooks.js*";
            await Page.RouteAsync(hooks, async route =>
            {
                await Task.Delay(TimeSpan.FromSeconds(4));
                await route.ContinueAsync();
            });

            try
            {
                await ReloadAndSeeTheRailNeverDrawnWideAsync();
            }
            finally
            {
                await Page.UnrouteAsync(hooks);
            }
        });

        await StepAsync("a press on the collapse control before the hooks have loaded is remembered", async () =>
        {
            // The choice stored by the steps above is taken back: this press must collapse the rail, not widen it.
            await Page.EvaluateAsync("() => localStorage.removeItem('flux-sidebar-collapsed-desktop')");
            // A cold load of the page itself, with the runtime held back — and the hook bundle with it, which the
            // runtime is what asks for: the gap in which the prerendered page can be pressed and nothing but the
            // head script is there to hear it. A route turns the browser's cache off, so the runtime is fetched again.
            var release = new TaskCompletionSource();
            var asked = new TaskCompletionSource();
            await Page.RouteAsync("**/main.js*", async route =>
            {
                asked.TrySetResult();
                await release.Task;
                await route.ContinueAsync();
            });
            // The held script holds the load event too, so the navigation is over once the document is.
            await Page.GotoAsync($"{BaseUrl}/demo/sidebar-collapsible/", new PageGotoOptions { WaitUntil = WaitUntilState.Commit });
            await Expect(collapse).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });

            await collapse.ClickAsync();
            await Expect(rail).ToBeCheckedAsync();
            var stored = await Page.EvaluateAsync<string?>("() => localStorage.getItem('flux-sidebar-collapsed-desktop')");
            release.SetResult();
            // The runtime was asked for and held, or this proved nothing.
            await asked.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

            Assert.Equal("true", stored);
            await Expect(rail).ToBeCheckedAsync();
            await Expect(sidebar).ToHaveCSSAsync("width", "56px");
        });
    });

    [Fact]
    public Task On_a_phone_the_demo_sidebar_slides_in_and_away_and_the_secondary_headers_tabs_scroll_in_their_row() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(390, 844);

        await StepAsync("the demo header slides the sidebar in and its close control puts it away from the keyboard", async () =>
        {
            await Page.GotoAsync($"{BaseUrl}/demo/sidebar/");
            await WaitForInteractiveAsync();
            var open = Page.Locator("#sidebar-open");
            var sidebar = Page.Locator("[data-ui-sidebar]");
            await Expect(sidebar).Not.ToBeInViewportAsync(new LocatorAssertionsToBeInViewportOptions { Timeout = 15_000 });

            await Page.Locator("[data-ui-sidebar-toggle]").ClickAsync();
            await Expect(open).ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
            await Expect(sidebar).ToBeInViewportAsync();

            // The close control from the keyboard: a label the runtime presses on Enter.
            await Page.Locator("[data-ui-sidebar-collapse] label[for='sidebar-open']").FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(open).Not.ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
            Assert.Equal(390, await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth"));
        });

        await StepAsync("the secondary header's tabs scroll inside their row and the page stays put", async () =>
        {
            await Page.GotoAsync($"{BaseUrl}/demo/sidebar-with-header/");
            await WaitForInteractiveAsync();

            var tabs = Page.Locator("[data-ui-navbar]").Last;
            await Expect(tabs).ToHaveCSSAsync("overflow-x", "auto", new LocatorAssertionsToHaveCSSOptions { Timeout = 15_000 });

            var row = await tabs.EvaluateAsync<int[]>("n => [n.scrollWidth, n.clientWidth]");
            Assert.True(row[0] > row[1], $"the tabs are {row[0]}px in a {row[1]}px row, so there was nothing to scroll.");
            Assert.Equal(390, await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth"));
        });
    });

    [Fact]
    public Task The_docs_sidebar_is_the_kits_opens_from_the_keyboard_on_a_phone_and_is_put_away_by_any_choice() => RunAsync(async () =>
    {
        // Opened at a desktop width, where the sidebar is docked and its current link shows; then a phone's.
        await Page.GotoAsync($"{Docs}/");
        await Expect(Page.Locator(".side-nav a.side-nav-link[aria-current='page']").First).ToBeVisibleAsync(
            new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });
        await WaitForInteractiveAsync();
        var open = Page.Locator("#sidebar-open");

        await StepAsync("on a phone the docs sidebar is the kit's and opens from the keyboard", async () =>
        {
            await Page.SetViewportSizeAsync(390, 844);
            var sideNav = Page.Locator(".side-nav");
            await Expect(sideNav).Not.ToBeInViewportAsync(new LocatorAssertionsToBeInViewportOptions { Timeout = 10_000 });

            // The hamburger is the kit's sidebar toggle, a label for the sidebar's checkbox: a keyboard stop the runtime
            // presses on Enter.
            await Page.Locator(".hamburger-btn").FocusAsync();
            await Page.Keyboard.PressAsync("Enter");

            await Expect(sideNav).ToBeInViewportAsync(new LocatorAssertionsToBeInViewportOptions { Timeout = 10_000 });
            await Expect(Page.Locator(".side-nav nav[data-ui-sidebar-nav]")).ToHaveCountAsync(1);
        });

        await StepAsync("the sidebar slid over a phone is put away when the page already open is chosen", async () =>
        {
            await Expect(open).ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
            var before = Page.Url;

            // The row of the page the reader is on: it navigates nowhere, and the sidebar must not stay over the page.
            await Page.EvaluateAsync("() => document.querySelector(\"[data-ui-sidebar] a[data-ui-sidebar-item][aria-current='page']\").click()");

            await Expect(open).Not.ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
            await Expect(Page.Locator("[data-ui-sidebar-backdrop]").First).ToBeHiddenAsync();
            Assert.Equal(before, Page.Url);
        });

        await StepAsync("the sidebar slid over a phone is put away when the reader goes somewhere", async () =>
        {
            await Page.SetViewportSizeAsync(390, 800);
            await Page.Locator("[data-ui-sidebar-toggle]").First.ClickAsync();
            await Expect(open).ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
            var before = Page.Url;

            // Pressed in the page: the sidebar scrolls inside itself, and which link is in view is not the point.
            await Page.EvaluateAsync("() => document.querySelector(\"[data-ui-sidebar] a[data-ui-sidebar-item]:not([aria-current='page'])\").click()");

            await Expect(Page).Not.ToHaveURLAsync(before, new PageAssertionsToHaveURLOptions { Timeout = 15_000 });
            await Expect(open).Not.ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
        });
    });

    [Fact]
    public Task Headings_and_text_are_drawn_as_Flux_draws_them_and_a_checked_control_is_checked_in_the_DOM() => RunAsync(async () =>
    {
        await StepAsync("headings are drawn as Flux draws them, the size apart from the level", async () =>
        {
            await OpenUiPageAsync("heading", "Heading");
            var scope = Page.Locator("[data-testid^='ui-heading-']");
            await Expect(scope.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            await Expect(scope.GetByText("Extra extra large")).ToHaveCSSAsync("font-size", "36px");
        });

        await StepAsync("text and links are drawn as Flux draws them", async () =>
        {
            await OpenUiPageAsync("text", "Text");
            var scope = Page.Locator("[data-testid^='ui-text-']");
            await Expect(scope.First).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            await Expect(scope.GetByText("Smaller text")).ToHaveCSSAsync("font-size", "12px");
            await Expect(scope.GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "Default link" }))
                .ToHaveCSSAsync("text-underline-offset", "6px");
        });

        // The regression this guards is the one markup could not show: the kit wrote the checked state into the VALUE
        // attribute, so a control the page said was on arrived off. Asserted through the DOM's own property rather than
        // the attribute, which is what a reader actually sees.
        await StepAsync("a checked checkbox is checked in the DOM", async () =>
        {
            await OpenUiPageAsync("checkbox", "Checkbox");

            await Expect(Page.Locator("[data-testid='ui-checkbox-checked'] input[type='checkbox']")).ToBeCheckedAsync();
        });

        await StepAsync("an unchecked switch is unchecked in the DOM", async () =>
        {
            await OpenUiPageAsync("switch", "Switch");

            await Expect(Page.Locator("[data-testid='ui-switch'] #sw-notify")).Not.ToBeCheckedAsync();
        });
    });

    private async Task EveryLayoutExampleFramesItsDemoAsync(string testids)
    {
        foreach (var id in testids.Split('|'))
        {
            var example = Page.Locator($"[data-testid='{id}']");
            await example.ScrollIntoViewIfNeededAsync();
            var frame = example.FrameLocator("iframe");

            // The demo's own page, laid out as a desktop scaled into the column: its main beside or under the bar.
            await Expect(frame.Locator("[data-ui-main]")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 30_000 });
            await Expect(frame.Locator("[data-ui-sidebar]")).ToHaveCountAsync(1);
            var box = (await example.Locator("iframe").BoundingBoxAsync())!;
            Assert.True(box.Height > 300, $"{id}'s frame is {box.Height}px tall.");
            var width = await frame.Locator("html").EvaluateAsync<int>("() => window.innerWidth");
            Assert.True(width >= 1280, $"{id}'s demo is laid out {width}px wide, narrower than a desktop.");
        }
    }

    // Reloads the demo with its rail collapsed and holds every frame the FrameRecorder saw to the rail's 56 pixels.
    private async Task ReloadAndSeeTheRailNeverDrawnWideAsync()
    {
        var rail = Page.Locator("#sidebar-rail");

        await Page.ReloadAsync();

        await Expect(rail).ToBeCheckedAsync(new LocatorAssertionsToBeCheckedOptions { Timeout = 15_000 });
        await Expect(Page.Locator("[data-ui-sidebar]")).ToHaveCSSAsync("width", "56px");
        // Past the hooks' arrival, which is the last thing that could change the box.
        await Page.WaitForFunctionAsync(
            "() => window.__frames.some(f => f.includes(' hooks'))",
            null, new PageWaitForFunctionOptions { Timeout = 30_000 });
        await Page.WaitForTimeoutAsync(300);
        var frames = await Page.EvaluateAsync<string[]>("() => window.__frames");
        Assert.NotEmpty(frames);
        var wide = frames.Select((frame, index) => (frame, index)).Where(f => !f.frame.StartsWith("56 ", StringComparison.Ordinal)).ToList();
        Assert.True(
            wide.Count == 0,
            $"The rail was drawn wide in {wide.Count} of {frames.Length} frames after the reload. Each frame is "
            + "\"width readyState hooks-bundle box checked\": a wide frame with 'prerendered-box unchecked' is the head "
            + "script late (Ui.SidebarScript); one with 'app-box unchecked' is the app's own render putting an unchecked "
            + "box over the restored one; 'no-hooks' says the hooks bundle had not run yet."
            + Environment.NewLine + string.Join(Environment.NewLine, wide.Take(12).Select(f => $"  frame {f.index}: {f.frame}"))
            + Environment.NewLine + "  first frames: " + string.Join(" | ", frames.Take(4))
            + Environment.NewLine + "  last frame: " + frames[^1]);
    }
}
