using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The dropdown and the context menu on their pages, in a browser (<see cref="UiKitActionsJourneys" />).</summary>
public sealed class UiKitActionsTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitActionsJourneys(app, pw)
{
    [Fact]
    public Task The_dropdown_opens_from_state_and_keys_walks_and_lights_its_rows_keeps_a_diagonal_submenu_and_lands_where_it_was_asked() => RunAsync(async () =>
    {
        await StepAsync("the old actions page sends the reader on to the dropdown page", async () =>
        {
            await Page.GotoAsync($"{Docs}/ui/actions/");

            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/ui/dropdown/$"),
                new PageAssertionsToHaveURLOptions { Timeout = 30_000 });
            await Expect(Page.Locator("main h1")).ToContainTextAsync("Dropdown",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await WaitForInteractiveAsync();
        });

        await StepAsync("every dropdown example renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-dropdown-intro|ui-dropdown-navigation|ui-dropdown-position|ui-dropdown-offset|ui-dropdown-shortcuts|ui-dropdown-checkbox|ui-dropdown-radio|ui-dropdown-groups|ui-dropdown-headings|ui-dropdown-keep-open|ui-dropdown-open"));

        await StepAsync("the dropdown opens and closes from C# state", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-open']");
            var trigger = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open menu" });
            await Expect(trigger).ToHaveAttributeAsync("aria-expanded", "false", new LocatorAssertionsToHaveAttributeOptions { Timeout = 15_000 });

            await trigger.ClickAsync();

            // The popover opened, C# heard it through the toggle event, and the page's own state now drives the label.
            var menu = scope.Locator("[data-ui-menu]:popover-open");
            await Expect(menu).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            var reopened = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close menu", IncludeHidden = true });
            await Expect(reopened).ToHaveAttributeAsync("aria-expanded", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 10_000 });

            // The menu took focus when it opened, with no row chosen: the keyboard works straight away.
            await Expect(menu).ToBeFocusedAsync();
            await Expect(menu.Locator("[data-active]")).ToHaveCountAsync(0);

            await Page.Keyboard.PressAsync("Escape");
            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToHaveCountAsync(0);
            await Expect(scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Open menu" }))
                .ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });
        });

        await StepAsync("choosing a menu action closes the dropdown and reports it", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-shortcuts']");

            await scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Shortcuts" }).ClickAsync();
            await scope.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Duplicate" }).ClickAsync();

            // Both halves matter: the action ran, and the menu closed itself afterwards.
            await Expect(scope).ToContainTextAsync("Last action: duplicate");
            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToHaveCountAsync(0);
        });

        await StepAsync("the keyboard walks the menu as Flux does, with focus on the row under the cursor", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-intro']");
            var trigger = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Options" });
            // The pointer still rests where the last step clicked, and a row the menu opens under it would be lit:
            // put it out of the way, as on a fresh page.
            await Page.Mouse.MoveAsync(0, 0);

            await trigger.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");

            var menu = scope.Locator("[data-ui-menu]:popover-open");
            await Expect(menu).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });

            // Down starts at the top; real focus follows the cursor, row by row, and `data-active` marks it.
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "New post");
            await Page.Keyboard.PressAsync("ArrowUp");
            // No wrapping: Up at the first row stays there, and Home and End are not menu keys.
            await Page.Keyboard.PressAsync("End");
            await WaitForCursorAsync(FocusedRowAsync, "New post");
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "Sort by");

            // Right walks into the submenu, onto its first row.
            await Page.Keyboard.PressAsync("ArrowRight");
            await WaitForCursorAsync(FocusedRowAsync, "Name");
            await Expect(scope.Locator("[data-ui-menu-submenu] > [data-ui-menu]").First).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "Date");

            // Left closes it and puts the cursor back on its row; Enter opens it again.
            await Page.Keyboard.PressAsync("ArrowLeft");
            await WaitForCursorAsync(FocusedRowAsync, "Sort by");
            await Page.Keyboard.PressAsync("Enter");
            await WaitForCursorAsync(FocusedRowAsync, "Name");
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "Date");

            // Enter presses the row that has focus, exactly as a click would, and the whole menu closes.
            await Page.Keyboard.PressAsync("Enter");
            await Expect(scope).ToContainTextAsync("Last action: sorted by date");
            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToHaveCountAsync(0);
            await Expect(trigger).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });
        });

        await StepAsync("ArrowDown on the trigger opens the menu onto its first row, a letter jumps, and Tab closes it", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-groups']");
            var trigger = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Groups" });

            await trigger.FocusAsync();
            await Page.Keyboard.PressAsync("ArrowDown");

            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await WaitForCursorAsync(FocusedRowAsync, "View");
            await Page.Keyboard.PressAsync("s");
            await WaitForCursorAsync(FocusedRowAsync, "Share");

            // Tab leaves the menu, which closes it.
            await Page.Keyboard.PressAsync("Tab");
            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToHaveCountAsync(0);
        });

        await StepAsync("a pointer crossing diagonally into a submenu keeps it open", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-intro']");

            await scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Options" }).ClickAsync();

            var sub = scope.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Sort by" });
            await sub.HoverAsync(new LocatorHoverOptions { Timeout = 10_000 });
            var flyout = scope.Locator("[data-ui-menu-submenu] > [data-ui-menu]").First;
            await Expect(flyout).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            // Beside its row, overlapping the menu's padding by five pixels, as Flux places it.
            var from = (await sub.BoundingBoxAsync())!;
            var beside = (await flyout.BoundingBoxAsync())!;
            Assert.InRange(beside.X, from.X + from.Width - 6, from.X + from.Width - 4);
            Assert.InRange(beside.Y, from.Y - 1, from.Y + 1);

            // From near the end of the row to the flyout's last option, in small steps: the path crosses the row
            // below ("Filter"), which without the safe triangle would take the hover and swap the flyout on the way.
            var target = flyout.GetByRole(AriaRole.Menuitemradio, new LocatorGetByRoleOptions { Name = "Popularity" });
            var to = (await target.BoundingBoxAsync())!;
            await Page.Mouse.MoveAsync(from.X + (from.Width * 0.8f), from.Y + (from.Height / 2));
            await Page.Mouse.MoveAsync(to.X + 12, to.Y + (to.Height / 2), new MouseMoveOptions { Steps = 25 });

            await Expect(flyout).ToBeVisibleAsync();

            // Pressed where the pointer already is. The radio group is an inline box around block rows, as Flux's
            // <ui-menu-radio-group> is, and at a row's centre Chromium's elementsFromPoint — what Playwright checks a
            // click against — lists that box above the row, though elementFromPoint and a real press reach the row.
            await target.ClickAsync(new LocatorClickOptions { Position = new Position { X = 12, Y = to.Height / 2 } });
            await Expect(scope).ToContainTextAsync("Last action: sorted by popularity");

            // Shut, so the next step's press on the same trigger opens the menu rather than closing it.
            var open = scope.Locator("[data-ui-menu]:popover-open");
            if (await open.CountAsync() > 0)
            {
                await Page.Keyboard.PressAsync("Escape");
            }

            await Expect(open).ToHaveCountAsync(0);
        });

        await StepAsync("the pointer lights a menu row without taking focus, and the arrows go on from it", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-intro']");
            await scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Options" }).ClickAsync();
            var menu = scope.Locator("[data-ui-menu]:popover-open");
            await Expect(menu).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });

            // One highlight, Flux's data-active: the row under the pointer has it, and focus is still the menu's.
            await scope.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Delete" }).HoverAsync();
            await scope.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "New post" }).HoverAsync();
            await Expect(menu.Locator("[data-active]")).ToHaveTextAsync("New post", new LocatorAssertionsToHaveTextOptions { Timeout = 10_000 });
            await Expect(menu).ToBeFocusedAsync();

            // The first arrow takes the row the pointer lit, and the next goes on from it.
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "New post");
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "Sort by");

            // The pointer leaving takes nothing from the keyboard's row.
            await Page.Mouse.MoveAsync(3, 3, new MouseMoveOptions { Steps = 4 });
            await Expect(menu.Locator(":scope > [data-active], :scope > * > [data-active]")).ToHaveTextAsync("Sort by");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToHaveCountAsync(0);
        });

        await StepAsync("a checkbox row closes the menu unless the menu or the row keeps it open", async () =>
        {
            var permissions = Page.Locator("[data-testid='ui-dropdown-checkbox']");
            var keeps = Page.Locator("[data-testid='ui-dropdown-keep-open']");
            var open = Page.Locator("[data-ui-menu]:popover-open");

            // A pick closes the menu, checkbox or not — Flux's default.
            await permissions.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Permissions" }).ClickAsync();
            await open.GetByRole(AriaRole.Menuitemcheckbox, new LocatorGetByRoleOptions { Name = "Delete" }).ClickAsync();
            await Expect(open).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });

            // KeepOpen on the menu: ticking three should not mean opening it three times.
            await keeps.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Keep open" }).ClickAsync();
            var archived = open.GetByRole(AriaRole.Menuitemcheckbox, new LocatorGetByRoleOptions { Name = "Archived" });
            await archived.ClickAsync();
            await Expect(archived).ToHaveAttributeAsync("aria-checked", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 10_000 });
            await Page.WaitForTimeoutAsync(300);
            await Expect(archived).ToBeVisibleAsync();
            await Page.Keyboard.PressAsync("Escape");

            // KeepOpen on the rows only: the checkboxes stay, and "Clear" closes it.
            await keeps.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Filters" }).ClickAsync();
            await open.GetByRole(AriaRole.Menuitemcheckbox, new LocatorGetByRoleOptions { Name = "Draft" }).ClickAsync();
            await Page.WaitForTimeoutAsync(300);
            await Expect(open).ToBeVisibleAsync();
            await open.GetByRole(AriaRole.Menuitem, new LocatorGetByRoleOptions { Name = "Clear" }).ClickAsync();
            await Expect(open).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });
            await Expect(keeps).ToContainTextAsync("Last action: cleared the filters");
        });

        await StepAsync("a click outside closes the menu, presses nothing under it, and hands focus back", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-dropdown-keep-open']");
            var options = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Keep open" });
            var other = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Filters" });

            await options.ClickAsync();
            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            // The page behind an open menu does not scroll and does not take the pointer, as on Flux's.
            Assert.Equal("hidden", await Page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflowY"));

            // On another dropdown's trigger: the click closes this menu and does not open that one.
            var box = (await other.BoundingBoxAsync())!;
            await Page.Mouse.ClickAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));

            await Expect(scope.Locator("[data-ui-menu]:popover-open")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 10_000 });
            await Expect(other).ToHaveAttributeAsync("aria-expanded", "false");
            // And focus is handed back to the trigger, which the browser's own light dismiss does not do.
            await Expect(options).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });
        });

        // Last: it leaves the account's navigation menu open.
        await StepAsync("the menu opens on the side and at the distance it was asked for", async () =>
        {
            // Back to the top, where a fresh load has these triggers: one scrolled near the viewport's top edge would
            // have its "Above" menu flip below it.
            await Page.EvaluateAsync("() => window.scrollTo(0, 0)");
            // Four examples, one placement each: the whole page is their scope.
            var scope = Page.Locator("main");

            // Below, start edges together, five pixels off: the default.
            var options = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Options" });
            await options.ClickAsync();
            var at = (await options.BoundingBoxAsync())!;
            var menu = (await scope.Locator("[data-ui-menu]:popover-open").BoundingBoxAsync())!;
            Assert.InRange(menu.X - at.X, -0.6f, 0.6f);
            Assert.InRange(menu.Y - (at.Y + at.Height), 4.4f, 5.6f);
            await Page.Keyboard.PressAsync("Escape");

            // Above.
            var above = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Above" });
            await above.ClickAsync();
            at = (await above.BoundingBoxAsync())!;
            menu = (await scope.Locator("[data-ui-navmenu]:popover-open").BoundingBoxAsync())!;
            Assert.InRange(at.Y - (menu.Y + menu.Height), 4.4f, 5.6f);
            await Page.Keyboard.PressAsync("Escape");

            // Two pixels below, fifteen back past the trigger's start edge.
            var nudged = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Offset and gap" });
            await nudged.ClickAsync();
            at = (await nudged.BoundingBoxAsync())!;
            menu = (await scope.Locator("[data-ui-navmenu]:popover-open").BoundingBoxAsync())!;
            Assert.InRange(menu.X - at.X, -15.6f, -14.4f);
            Assert.InRange(menu.Y - (at.Y + at.Height), 1.4f, 2.6f);
            await Page.Keyboard.PressAsync("Escape");

            // End edges together.
            var account = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Rosa Vidal" });
            await account.ClickAsync();
            at = (await account.BoundingBoxAsync())!;
            menu = (await scope.Locator("[data-ui-navmenu]:popover-open").BoundingBoxAsync())!;
            Assert.InRange((menu.X + menu.Width) - (at.X + at.Width), -0.6f, 0.6f);
            // A navigation menu is links, not a menu: focus stays on the button, and Tab reaches the first link.
            await Expect(account).ToBeFocusedAsync();
            await Expect(scope.Locator("[data-ui-navmenu]:popover-open a")).ToHaveCountAsync(5);
        });
    });

    [Fact]
    public Task A_context_menu_opens_at_the_pointer_with_the_menu_keyboard_and_stays_on_screen_at_the_viewports_edge() => RunAsync(async () =>
    {
        await OpenUiPageAsync("context", "Context menu");
        var scope = Page.Locator("[data-testid='ui-context-menu']");
        var card = scope.GetByText("Right click");
        var panel = scope.Locator("[data-ui-menu][popover]");

        await StepAsync("the context menu example renders with a real size", () => RealSize.EveryExampleAsync(Page, "ui-context-menu"));

        await StepAsync("a right click opens the menu at the pointer with the menu keyboard", async () =>
        {
            await card.ScrollIntoViewIfNeededAsync();
            var box = (await card.BoundingBoxAsync())!;
            var x = box.X + (box.Width / 2);
            var y = box.Y + 8;

            // The hook is installed when the runtime loads; a right-click that lands on the prerendered page first gets
            // the browser's own menu, so press again until the runtime is there to replace it.
            for (var attempt = 0; attempt < 10 && !await panel.IsVisibleAsync(); attempt++)
            {
                await Page.Mouse.ClickAsync(x, y, new MouseClickOptions { Button = MouseButton.Right });
                await Page.WaitForTimeoutAsync(300);
            }

            await Expect(panel).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            // Still open once the button is released — the press opens it on macOS and Linux, and the release that
            // follows would light-dismiss a menu shown before it.
            await Page.WaitForTimeoutAsync(300);
            await Expect(panel).ToBeVisibleAsync();

            // At the pointer as Flux puts it: below by five pixels, reaching back from it — not centred on the
            // screen the way an unplaced popover would be.
            var at = (await panel.BoundingBoxAsync())!;
            Assert.InRange(at.X + at.Width, x - 2, x + 2);
            Assert.InRange(at.Y, y + 3, y + 7);

            // The same keyboard a dropdown has: focus is on the menu, the arrows move the cursor, Enter presses the row.
            await Expect(panel).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(FocusedRowAsync, "New post");
            await Page.Keyboard.PressAsync("Enter");

            await Expect(scope).ToContainTextAsync("Last action: new post");
            await Expect(panel).ToBeHiddenAsync();
        });

        await StepAsync("a context menu opened at the edge of the viewport stays on screen", async () =>
        {
            await card.ScrollIntoViewIfNeededAsync();

            // A real MouseEvent on the card, reporting a pointer at the bottom-LEFT corner of the viewport — where a
            // menu that reaches back from the pointer and hangs below it would open off both edges. The card is not
            // under that corner, so a real mouse cannot be sent there; the event is what the runtime reads either way.
            var size = Page.ViewportSize!;
            for (var attempt = 0; attempt < 10 && !await panel.IsVisibleAsync(); attempt++)
            {
                await card.EvaluateAsync(
                    "(el, p) => el.dispatchEvent(new MouseEvent('contextmenu', "
                    + "{ bubbles: true, cancelable: true, button: 2, clientX: p[0], clientY: p[1] }))",
                    new[] { 2, size.Height - 2 });
                await Page.WaitForTimeoutAsync(300);
            }

            await Expect(panel).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            var at = (await panel.BoundingBoxAsync())!;
            Assert.True(at.X >= 0, $"the menu ran off the left edge ({at.X}).");
            Assert.True(at.Y + at.Height <= size.Height, $"the menu ran off the bottom edge ({at.Y}+{at.Height}).");
            // Pulled back only as far as it had to be: still in the corner the pointer was in, not reset to the origin.
            Assert.True(at.X < size.Width / 2 && at.Y > size.Height / 3, $"the menu left the pointer's corner ({at.X},{at.Y}).");

            await Page.Keyboard.PressAsync("Escape");
            await Expect(panel).ToBeHiddenAsync();
        });
    });
}
