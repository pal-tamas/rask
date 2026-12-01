using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's actions — dropdown, context menu, command palette, modal and button — on their pages in the UI tab, in
///     a browser: one journey per page, each over one load of it.
/// </summary>
/// <remarks>
///     <para>
///         The unit tests assert the markup: which classes a set of props writes. They cannot
///         assert the two things that actually break. The first is that a class STYLES anything —
///         <c>ToHtml()</c> renders exactly the class the call site asked for whether or not the sheet
///         emitted a rule for it, so an unstyled component passes every markup assertion and appears as
///         a zero-sized box only in a browser. The second is that a callback runs at all: a handler is
///         not in the static HTML, it is attached when the runtime boots.
///     </para>
///     <para>
///         So every check here is one of those two — visible with a real size, or press it and watch the
///         state change.
///     </para>
/// </remarks>
public sealed class UiKitActionsTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // The room an open modal is placed in. The page keeps a scrollbar's gutter while one is open (as Flux's
    // does), and the dialog is laid out beside it: the root's own box, which clientWidth does not report.
    private const string Room = "() => [document.documentElement.getBoundingClientRect().width, innerHeight]";

    private const string PageLock =
        "() => { const s = getComputedStyle(document.documentElement); return s.overflowY + '|' + s.pointerEvents + '|' + s.scrollbarGutter; }";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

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

    [Fact]
    public Task The_command_palette_opens_by_its_shortcut_and_narrows_lights_and_runs_a_command_in_the_browser() => RunAsync(async () =>
    {
        await OpenUiPageAsync("command", "Command palette");

        await StepAsync("every command palette example renders with a real size", () => RealSize.EveryExampleAsync(Page, "ui-command|ui-command-modal"));

        await StepAsync("the shortcut opens the palette as a modal and Enter runs the narrowed command", async () =>
        {
            var dialog = Page.Locator("#search");
            await Expect(Page.Locator("[data-testid='ui-command-modal'] [data-rask-shortcut]")).ToBeVisibleAsync(
                new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            // The hook is installed when the runtime loads, so press until it is there to answer.
            for (var attempt = 0; attempt < 10 && !await dialog.IsVisibleAsync(); attempt++)
            {
                await Page.Keyboard.PressAsync("ControlOrMeta+k");
                await Page.WaitForTimeoutAsync(300);
            }

            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            // As Flux's: the modal opens with focus on nothing in it, and Tab takes it into the box.
            await Page.Keyboard.PressAsync("Tab");
            var box = dialog.Locator("[data-ui-command-input] input");
            await Expect(box).ToBeFocusedAsync(new LocatorAssertionsToBeFocusedOptions { Timeout = 10_000 });

            await box.PressSequentiallyAsync("chang");
            var shown = dialog.Locator("[data-ui-command-item]:not([data-hidden])");
            await Expect(shown).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(box).ToHaveAttributeAsync("aria-activedescendant", (await shown.GetAttributeAsync("id"))!);

            await Page.Keyboard.PressAsync("Enter");

            // The command runs and the box starts over; the palette stays open, as Flux's does, and Escape closes it.
            await Expect(Page.Locator("[data-testid='ui-command-modal']")).ToContainTextAsync("opened the changelog",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(box).ToHaveValueAsync("");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("the palette on the page narrows, lights and runs a command in the browser", async () =>
        {
            var palette = Page.Locator("[data-testid='ui-command'] [data-ui-command]");
            var box = palette.Locator("input");
            await box.ScrollIntoViewIfNeededAsync();
            await box.ClickAsync();

            async Task<string> LitAsync() =>
                await box.EvaluateAsync<string>(
                    "b => { const r = document.getElementById(b.getAttribute('aria-activedescendant') || ''); "
                    + "return r && r.hasAttribute('data-active') ? r.textContent.trim() : ''; }");

            // Focus lights the first command, and the arrows stop at the ends.
            await WaitForCursorAsync(LitAsync, "Assign to…");
            await Page.Keyboard.PressAsync("ArrowUp");
            await Page.Keyboard.PressAsync("ArrowDown");
            await WaitForCursorAsync(LitAsync, "Create new file");

            await box.PressSequentiallyAsync("zz");
            await Expect(palette.GetByText("No results found")).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Expect(palette.Locator("[data-ui-command-item]:not([data-hidden])")).ToHaveCountAsync(0);

            await box.FillAsync("");
            await box.PressSequentiallyAsync("set");
            await palette.Locator("[data-ui-command-item]:not([data-hidden])").ClickAsync();
            await Expect(Page.Locator("[data-testid='ui-command']")).ToContainTextAsync("opened the settings",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(box).ToHaveValueAsync("");
        });
    });

    [Fact]
    public Task A_modal_its_trigger_opens_is_a_real_modal_drawn_as_Flux_draws_it_that_closes_by_each_way_it_allows() => RunAsync(async () =>
    {
        await OpenUiPageAsync("modal", "Modal");

        await StepAsync("every modal example renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-modal|ui-modal-state|ui-modal-dismissible|ui-modal-escapable|ui-modal-scroll|ui-modal-confirm|ui-modal-dialog-buttons|ui-modal-flyout|ui-modal-flyout-position|ui-modal-floating|ui-modal-lazy"));

        // First of the steps on the profile modal: it counts its closes from none.
        await StepAsync("the modal opens from its trigger as a real modal and Escape closes it", async () =>
        {
            var trigger = Page.Locator("[data-testid='ui-modal']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Edit profile" });
            var dialog = Page.Locator("#edit-profile");
            var log = Page.Locator("[data-testid='ui-modal']");
            await Expect(dialog).ToBeHiddenAsync();

            await trigger.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            // The invoker command: a :modal <dialog>, marked open, the page behind inert and held still as Flux
            // holds it — no scroll, the pointer left alone, and no gutter where this browser shows no scrollbar.
            Assert.True(await dialog.EvaluateAsync<bool>("d => d.matches(':modal')"), "the kit's dialog did not open as a modal");
            await Expect(dialog).ToHaveAttributeAsync("data-open", "");
            Assert.Equal("hidden|auto|auto", await Page.EvaluateAsync<string>(PageLock));
            // Nothing is ringed when it opens, as on Flux: the placeholder took the focus and left.
            Assert.False(
                await dialog.EvaluateAsync<bool>("d => d.contains(document.activeElement) && document.activeElement.matches('input, button')"),
                "a control was focused as the modal opened.");

            // A <details> toggling INSIDE the dialog is not the dialog closing: toggle does not bubble, but the
            // runtime's capture-phase delegation used to hand it to the nearest element with a toggle handler —
            // the dialog, whose OnClose reads a closed state from it (#1116 review).
            await Page.Locator("[data-testid='ui-modal-more'] summary").ClickAsync();
            await Expect(Page.Locator("[data-testid='ui-modal-more']")).ToHaveAttributeAsync("open", "");
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(log).ToContainTextAsync("Closed 0 times");

            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(log).ToContainTextAsync("Closed 1 time.", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
            Assert.Equal("visible|auto|auto", await Page.EvaluateAsync<string>(PageLock));
            await Expect(dialog).Not.ToHaveAttributeAsync("data-open", "");
            await Expect(trigger).ToBeFocusedAsync();
        });

        await StepAsync("a click outside closes the modal and a click on its own padding does not", async () =>
        {
            var dialog = Page.Locator("#edit-profile");
            await Page.Locator("[data-testid='ui-modal']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Edit profile" }).ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            var box = (await dialog.BoundingBoxAsync())!;

            await Page.Mouse.ClickAsync(box.X + 6, box.Y + (box.Height / 2));
            await Expect(dialog).ToBeVisibleAsync();

            await Page.Mouse.ClickAsync(4, 4);
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("the modal is drawn as Flux draws it", async () =>
        {
            var dialog = Page.Locator("#edit-profile");
            await Page.Locator("[data-testid='ui-modal']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Edit profile" }).ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            await Settled(dialog);

            // A class that reached no stylesheet still renders. These are the ones that make it a panel.
            Assert.Equal("24px", await dialog.EvaluateAsync<string>("d => getComputedStyle(d).paddingTop"));
            Assert.Equal("12px", await dialog.EvaluateAsync<string>("d => getComputedStyle(d).borderTopLeftRadius"));
            Assert.Equal("384px", await dialog.EvaluateAsync<string>("d => getComputedStyle(d).width"));
            Assert.Equal("rgba(0, 0, 0, 0.1)", await dialog.EvaluateAsync<string>("d => getComputedStyle(d, '::backdrop').backgroundColor"));
            var close = dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close modal" });
            var corner = (await close.BoundingBoxAsync())!;
            var panel = (await dialog.BoundingBoxAsync())!;
            Assert.Equal(16, Math.Round(panel.X + panel.Width - corner.X - corner.Width));
            Assert.Equal(16, Math.Round(corner.Y - panel.Y));

            await close.ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("the confirmation closes from its cancel, and its delete still runs its handler", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-modal-confirm']");
            var dialog = Page.Locator("#delete-profile");
            var open = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true });

            await open.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();

            // Ui.ModalClose closes it by command, and the button's own handler runs all the same.
            await open.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete project" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(scope)
                .ToContainTextAsync("You deleted the project", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
        });

        foreach (var (example, button, name, edge) in new[]
                 {
                     ("ui-modal-flyout", "Edit profile", "edit-profile-flyout", "right"),
                     ("ui-modal-flyout-position", "From the left", "flyout-left", "left"),
                     ("ui-modal-flyout-position", "From the bottom", "flyout-bottom", "bottom"),
                 })
        {
            await StepAsync($"a flyout from the {edge} sits against the edge it opens from", async () =>
            {
                await Page.Locator($"[data-testid='{example}']")
                    .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = button }).ClickAsync();
                var dialog = Page.Locator("#" + name);
                await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                await Settled(dialog);

                var viewport = await Page.EvaluateAsync<double[]>(Room);
                var rect = (await dialog.BoundingBoxAsync())!;
                if (string.Equals(edge, "bottom", StringComparison.Ordinal))
                {
                    Assert.True(rect.Width >= viewport[0] - 2, $"the bottom flyout is {rect.Width}px wide in a {viewport[0]}px viewport.");
                    Assert.True(rect.Y + rect.Height >= viewport[1] - 2, "the bottom flyout is not against the bottom edge.");
                }
                else
                {
                    Assert.True(rect.Height >= viewport[1] - 2, $"the flyout is {rect.Height}px tall in a {viewport[1]}px viewport.");
                    Assert.True(
                        string.Equals(edge, "left", StringComparison.Ordinal) ? rect.X <= 2 : rect.X + rect.Width >= viewport[0] - 2,
                        $"the flyout is not against the {edge} edge.");
                }

                await Page.Keyboard.PressAsync("Escape");
                await Expect(dialog).ToBeHiddenAsync();
            });
        }

        await StepAsync("opening a flyout leaves the page where it was scrolled and as wide as it was", async () =>
        {
            var demo = Page.Locator("[data-testid='ui-modal-flyout']");
            await demo.EvaluateAsync("el => el.scrollIntoView({ block: 'center' })");
            // Where the page is scrolled to, and where the demo's own box is on screen.
            const string place = "() => { const box = document.querySelector(\"[data-testid='ui-modal-flyout']\").getBoundingClientRect(); return [scrollY, box.x, box.y, box.width].join('|'); }";
            var before = await Page.EvaluateAsync<string>(place);

            await demo.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Edit profile" }).ClickAsync();
            var dialog = Page.Locator("#edit-profile-flyout");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Settled(dialog);
            var open = await Page.EvaluateAsync<string>(place);
            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync();

            // The lock's gutter used to narrow a page that showed no scrollbar: its text wrapped again and scrollY
            // followed, by a line's height or several.
            Assert.False(before.StartsWith("0|", StringComparison.Ordinal), "the page is not scrolled, so nothing could have moved.");
            Assert.Equal(before, open);
            Assert.Equal(before, await Page.EvaluateAsync<string>(place));
        });

        await StepAsync("the floating flyout stands off the edges of the viewport", async () =>
        {
            await Page.Locator("[data-testid='ui-modal-floating']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Edit profile" }).ClickAsync();
            var dialog = Page.Locator("#edit-profile-floating");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Settled(dialog);

            var viewport = await Page.EvaluateAsync<double[]>(Room);
            var rect = (await dialog.BoundingBoxAsync())!;
            Assert.Equal(8, Math.Round(rect.Y));
            Assert.Equal(8, Math.Round(viewport[0] - rect.X - rect.Width));
            Assert.Equal(8, Math.Round(viewport[1] - rect.Y - rect.Height));
            Assert.Equal("12px", await dialog.EvaluateAsync<string>("d => getComputedStyle(d).borderTopLeftRadius"));

            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("a modal that is not dismissible ignores a click outside", async () =>
        {
            await Page.Locator("[data-testid='ui-modal-dismissible']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Filters" }).ClickAsync();
            var dialog = Page.Locator("#demo-filters");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            await Page.Mouse.ClickAsync(4, 4);
            await Page.WaitForTimeoutAsync(300);
            await Expect(dialog).ToBeVisibleAsync();

            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Apply" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("a modal that is not escapable stays through Escape and still closes on a click outside", async () =>
        {
            await Page.Locator("[data-testid='ui-modal-escapable']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Session" }).ClickAsync();
            var dialog = Page.Locator("#demo-session");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            // Where a reader's Escape lands: the placeholder that took focus as the dialog opened is gone, and focus rests
            // on nothing. Pressed before that, Escape found the dialog from the focus and passed; after it, on a slow
            // machine and for every reader, it closed the dialog.
            await Expect(dialog.Locator("[data-ui-focus-placeholder]")).ToBeHiddenAsync();
            await Page.WaitForFunctionAsync("() => document.activeElement === document.body", null,
                new PageWaitForFunctionOptions { Timeout = 5_000 });

            // Twice: an engine honours a refused cancel only once in a row, and the second Escape used to close it.
            await Page.Keyboard.PressAsync("Escape");
            await Page.Keyboard.PressAsync("Escape");
            await Page.WaitForTimeoutAsync(300);
            await Expect(dialog).ToBeVisibleAsync();

            await Page.Mouse.ClickAsync(4, 4);
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("a long modal set to scroll the body runs past the bottom of the screen", async () =>
        {
            await Page.Locator("[data-testid='ui-modal-scroll']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Terms" }).ClickAsync();
            var dialog = Page.Locator("#demo-terms");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });

            // The layer is the scroller: taller inside than the viewport it fills.
            Assert.True(
                await dialog.EvaluateAsync<bool>("d => d.scrollHeight > d.clientHeight && d.clientHeight >= innerHeight - 1"),
                "the modal did not extend past the viewport.");

            // The room around the panel is outside it, so a click there closes it.
            await Page.Mouse.ClickAsync(4, 4);
            await Expect(dialog).ToBeHiddenAsync();
        });
    });

    [Fact]
    public Task A_modal_the_page_opens_by_its_state_is_a_real_modal_whose_buttons_and_dismissals_reach_the_page_at_any_width() => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(1280, 800);
        await OpenUiPageAsync("modal", "Modal");
        var scope = Page.Locator("[data-testid='ui-modal-state']");
        var opener = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete order" }).First;
        var dialog = scope.Locator("dialog");

        await StepAsync("the state-driven modal is a real modal and tells a dismissal from a close", async () =>
        {
            await Expect(dialog).ToBeHiddenAsync();

            await opener.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Expect(dialog).ToContainTextAsync("This cannot be undone.");

            // The page said so and the runtime showed it: the same modal a trigger opens — top layer, backdrop,
            // marked open, the page behind held still — and Tab cannot reach the page behind.
            Assert.True(await dialog.EvaluateAsync<bool>("d => d.matches(':modal')"), "the page's state opened a dialog that is not modal");
            Assert.Equal("rgba(0, 0, 0, 0.1)", await dialog.EvaluateAsync<string>("d => getComputedStyle(d, '::backdrop').backgroundColor"));
            await Expect(dialog).ToHaveAttributeAsync("data-open", "");
            Assert.Equal("hidden|auto|auto", await Page.EvaluateAsync<string>(PageLock));
            for (var i = 0; i < 5; i++)
            {
                await Page.Keyboard.PressAsync("Tab");
                // In the dialog, or on nothing while the browser's own chrome has it: never on the page behind.
                Assert.True(
                    await dialog.EvaluateAsync<bool>("d => d.contains(document.activeElement) || document.activeElement === document.body"),
                    "Tab reached the page behind the state-driven dialog.");
            }

            // Escape is the browser's: OnCancel hears it, OnClose tells the page, focus goes back.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
            await Expect(opener).ToBeFocusedAsync();
            await Expect(scope).ToContainTextAsync("dismissed the dialog", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
            Assert.Equal("visible|auto|auto", await Page.EvaluateAsync<string>(PageLock));

            // The page caught up, so it opens again — and Delete, whose handler changes the page's mind, closes it.
            await opener.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
            await Expect(scope).ToContainTextAsync("deleted the order", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
        });

        // After the step above, which left "deleted the order": the click outside writes the dismissal back.
        await StepAsync("the state-driven modal closes on a click outside and from a modal close", async () =>
        {
            await opener.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            await Page.Mouse.ClickAsync(4, 4);
            await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
            await Expect(scope).ToContainTextAsync("dismissed the dialog", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });

            // Cancel is a close, not a dismissal: the log keeps what the click outside left there.
            await opener.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
            await opener.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            // Shut again for the steps that follow.
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel" }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
        });

        // The dialog buttons' footer and the script-opened modal at a desktop's width, then at a phone's: the footer
        // must stand inside the panel at either, and the page's word must hold at either. A resize needs no reload.
        foreach (var (width, height, merged) in new[] { (1280, 800, "Aminoff Freight"), (390, 844, "Bothman Sons") })
        {
            await Page.SetViewportSizeAsync(width, height);

            await StepAsync($"at {width} px, dialog buttons' cancel closes the modal and the action runs its handler busy", async () =>
            {
                var buttons = Page.Locator("[data-testid='ui-modal-dialog-buttons']");
                var book = buttons.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Book stock" });
                var booking = buttons.Locator("dialog").Filter(new LocatorFilterOptions { HasText = "Book 12 pallets?" });

                await book.ClickAsync();
                await Expect(booking).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                await booking.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).ClickAsync();
                await Expect(booking).ToBeHiddenAsync();
                await book.ClickAsync();
                await Expect(booking).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                // Its first line stops short of the close button in the corner.
                var lineEnd = await booking.GetByRole(AriaRole.Heading, new LocatorGetByRoleOptions { Name = "Book 12 pallets?" })
                    .EvaluateAsync<double>("h => h.getBoundingClientRect().right - parseFloat(getComputedStyle(h).paddingRight)");
                var corner = (await booking.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close modal" }).BoundingBoxAsync())!;
                Assert.True(lineEnd <= corner.X, "the heading's line runs under the close button");
                var action = booking.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Book", Exact = true });
                var cancel = (await booking.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).BoundingBoxAsync())!;
                var actionBox = (await action.BoundingBoxAsync())!;
                var panel = (await booking.BoundingBoxAsync())!;
                await action.ClickAsync();

                // Flux's footer: Cancel, then the action against the panel's end, both inside the panel at either width.
                Assert.True(cancel.X + cancel.Width <= actionBox.X, "Cancel does not stand before the action");
                Assert.True(actionBox.X + actionBox.Width <= panel.X + panel.Width, "the action runs past the panel's edge");
                await Expect(action).ToHaveAttributeAsync("data-loading", "", new LocatorAssertionsToHaveAttributeOptions { Timeout = 5_000 });
                await Expect(booking).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
                // What stood there before was never this line (nothing booked yet, or the merge at the other width),
                // so it is this booking's own.
                await Expect(buttons).ToContainTextAsync("Last action: booked 12 pallets.", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
                await AssertNoGlobalCrashAsync();
            });

            await StepAsync($"at {width} px, dialog buttons that submit hold back an empty form and send a filled one on Enter", async () =>
            {
                var buttons = Page.Locator("[data-testid='ui-modal-dialog-buttons']");
                var open = buttons.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Merge suppliers" });
                var merging = buttons.Locator("dialog").Filter(new LocatorFilterOptions { HasText = "Merge two suppliers" });
                var merge = merging.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Merge", Exact = true });
                var name = merging.GetByLabel("Merged name");

                await open.ClickAsync();
                await Expect(merging).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                // The page keeps the name a merge at the other width sent: emptied, so the form is empty as at a load.
                await name.FillAsync("");
                await merge.ClickAsync();
                await Expect(name).ToHaveAttributeAsync("aria-invalid", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 10_000 });
                await Expect(merging).ToBeVisibleAsync();
                await merging.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).ClickAsync();
                await Expect(merging).ToBeHiddenAsync();
                await open.ClickAsync();
                await Expect(merging).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                await name.FillAsync(merged);
                // Heard as it happens, not polled for: on a slow runner the busy 600 ms can pass between two polls.
                await merge.EvaluateAsync("""
                    b => { window.__mergeBusy = false; new MutationObserver(() => { if (b.hasAttribute('data-loading')) window.__mergeBusy = true; })
                        .observe(b, { attributes: true, attributeFilter: ['data-loading'] }); }
                    """);
                await name.PressAsync("Enter");

                // Enter sent the form by its one submit: the action is busy while OnSubmit runs, then the modal closes.
                await Expect(merging).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
                await Expect(buttons).ToContainTextAsync($"Last action: merged into {merged}.", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
                Assert.True(await Page.EvaluateAsync<bool>("() => window.__mergeBusy"), "Merge was not busy while the submit ran");
                await AssertNoGlobalCrashAsync();
            });

            // A script opened the modal again after the page had closed it (eszaf, 2026-11-11): nothing told the page, and
            // the runtime kept the open as the reader's through a press and the render that answered it. Left alone or
            // pressed, an open against the page's word closes again.
            foreach (var after in new[] { "left alone", "then pressed" })
            {
                await StepAsync($"at {width} px, the state-driven modal a script opened after the page closed it, {after}, closes again", async () =>
                {
                    for (var run = 0; run < 5; run++)
                    {
                        await opener.ClickAsync();
                        await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                        await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true }).ClickAsync();
                        await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });

                        // "then pressed" presses its Delete in the same task, before any frame could close it.
                        await dialog.EvaluateAsync(after == "then pressed"
                            ? "d => { d.showModal(); [...d.querySelectorAll('button')].find(b => b.textContent.trim() === 'Delete').click(); }"
                            : "d => d.showModal()");

                        await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
                        await Expect(dialog).ToHaveAttributeAsync("data-rask-modal-open", "false");
                        await Page.WaitForTimeoutAsync(500);
                        await Expect(dialog).ToBeHiddenAsync();
                    }
                });
            }
        }

        // The browser once not carrying out what the page said (BrowserRefuses) — the open, or the close a handler made —
        // and the page still ends up showing the page's last word: a modal the page closed stayed open in production.
        // Last, at the phone's width and then the desktop's: the patch stays on the page once installed.
        foreach (var width in new[] { 390, 1280 })
        {
            await StepAsync($"at {width} px, the state-driven modal shows the page's last word when the browser once did not carry it out", async () =>
            {
                await Page.SetViewportSizeAsync(width, 800);
                await BrowserRefuses.InstallAsync(Page);

                for (var run = 0; run < 5; run++)
                {
                    await BrowserRefuses.NextAsync(Page, "showModal");
                    await opener.ClickAsync();
                    await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
                    Assert.True(await dialog.EvaluateAsync<bool>("d => d.matches(':modal')"), "the dialog opened, but not as a modal");

                    await BrowserRefuses.NextAsync(Page, "close");
                    await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true }).ClickAsync();
                    await Expect(dialog).ToHaveAttributeAsync("data-rask-modal-open", "false");
                    await Expect(dialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
                }
            });
        }
    });

    [Fact]
    public Task The_button_page_draws_every_button_as_Flux_does_shows_its_tooltip_waits_on_its_handler_and_navigates_inside_the_app() => RunAsync(async () =>
    {
        await OpenUiPageAsync("button", "Button");

        await StepAsync("the button page shows every Flux example drawn as Flux draws it", async () =>
        {
            var variants = Page.Locator("[data-testid='ui-button-variants'] [data-ui-button]");
            var outline = variants.Nth(0);

            // Flux's base size and its default: 40px tall, 16px either side, an 8px radius, a hairline border.
            await Expect(variants).ToHaveCountAsync(6);
            await Expect(outline).ToHaveCSSAsync("height", "40px");
            await Expect(outline).ToHaveCSSAsync("padding-left", "16px");
            await Expect(outline).ToHaveCSSAsync("border-top-left-radius", "8px");
            await Expect(outline).ToHaveCSSAsync("border-top-width", "1px");
            await Expect(Page.Locator("[data-testid='ui-button-outline-colors'] [data-ui-button]")).ToHaveCountAsync(17);
            await Expect(Page.Locator("[data-testid='ui-button-colors'] [data-ui-button]")).ToHaveCountAsync(10);
            await Expect(Page.Locator("[data-testid='ui-button-sizes'] [data-ui-button]").Nth(2)).ToHaveCSSAsync("height", "24px");
            await Expect(Page.Locator("[data-testid='ui-button-full-width'] [data-ui-button]")).ToBeVisibleAsync();
            await Expect(Page.Locator("[data-testid='ui-button-inset'] [data-ui-button]")).ToHaveCSSAsync("margin-top", "-6px");
        });

        await StepAsync("an icon pads its own side less and a button with only an icon is a square", async () =>
        {
            var icons = Page.Locator("[data-testid='ui-button-icons']");
            var export = icons.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Export" });
            var more = icons.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "More" });

            await Expect(export).ToHaveCSSAsync("padding-left", "12px");
            await Expect(export).ToHaveCSSAsync("padding-right", "16px");
            await Expect(export.Locator("svg")).ToHaveCSSAsync("width", "16px");
            await Expect(more).ToHaveCSSAsync("width", "40px");
            await Expect(more.Locator("svg")).ToHaveCSSAsync("width", "20px");
        });

        await StepAsync("grouped buttons share one border and keep their corners only at the ends", async () =>
        {
            var group = Page.Locator("[data-testid='ui-button-groups'] [data-ui-button-group]").First;
            var first = group.Locator("[data-ui-button]").Nth(0);
            var middle = group.Locator("[data-ui-button]").Nth(1);
            var last = group.Locator("[data-ui-button]").Nth(2);

            await Expect(first).ToHaveCSSAsync("border-top-left-radius", "8px");
            await Expect(first).ToHaveCSSAsync("border-top-right-radius", "0px");
            await Expect(middle).ToHaveCSSAsync("border-left-width", "0px");
            await Expect(middle).ToHaveCSSAsync("border-top-left-radius", "0px");
            await Expect(last).ToHaveCSSAsync("border-top-right-radius", "8px");
        });

        await StepAsync("buttons inside tooltips inside a group still fuse into one control", async () =>
        {
            var group = Page.Locator("[data-testid='ui-button-groups'] [data-ui-button-group]").Nth(1);
            var first = group.Locator("[data-ui-button]").Nth(0);
            var middle = group.Locator("[data-ui-button]").Nth(1);
            var last = group.Locator("[data-ui-button]").Nth(2);

            // Measured on Flux: the group reaches each button through its tooltip, by where the tooltip stands.
            await Expect(group.Locator("> [data-ui-tooltip]")).ToHaveCountAsync(3);
            await Expect(first).ToHaveCSSAsync("border-top-left-radius", "8px");
            await Expect(first).ToHaveCSSAsync("border-top-right-radius", "0px");
            await Expect(first).ToHaveCSSAsync("border-left-width", "1px");
            await Expect(middle).ToHaveCSSAsync("border-left-width", "0px");
            await Expect(middle).ToHaveCSSAsync("border-top-left-radius", "0px");
            await Expect(middle).ToHaveCSSAsync("border-top-right-radius", "0px");
            await Expect(last).ToHaveCSSAsync("border-left-width", "0px");
            await Expect(last).ToHaveCSSAsync("border-top-left-radius", "0px");
            await Expect(last).ToHaveCSSAsync("border-top-right-radius", "8px");
            await Expect(middle).ToHaveAccessibleNameAsync("Justify");
        });

        await StepAsync("an icon-only button still has a name", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-button-icons']");

            // A square holds one glyph, so its label cannot be visible text. Reaching it by accessible name
            // is the proof it is still announced rather than read out as "button" — "Add" by its tooltip.
            await Expect(scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Close" }))
                .ToBeVisibleAsync();
            await Expect(scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add" }))
                .ToBeVisibleAsync();
        });

        await StepAsync("a button with a tooltip shows it while it is hovered and it goes on Escape", async () =>
        {
            var add = Page.Locator("[data-testid='ui-button-icons']")
                .GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add" });
            var tip = add.Locator("xpath=..").Locator("> [data-ui-tooltip-content]");
            await add.EvaluateAsync("el => el.scrollIntoView({ block: 'center' })");

            // Named by the tooltip, shortcut and all, as the browser computes the name.
            await Expect(add).ToHaveAccessibleNameAsync("Add N");
            await Expect(tip).ToBeHiddenAsync();
            await add.HoverAsync();

            await Expect(tip).ToBeVisibleAsync();
            Assert.True(await tip.EvaluateAsync<bool>("el => el.matches(':popover-open')"), "the tooltip is not in the top layer");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(tip).ToBeHiddenAsync();
        });

        await StepAsync("a button waiting on its handler shows a spinner, keeps its width and takes one press", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-button-loading']");
            var save = scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Save" });
            var count = scope.GetByText(new System.Text.RegularExpressions.Regex("^Saved "));
            await Expect(count).ToContainTextAsync("Saved 0 times", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });

            var before = await save.BoundingBoxAsync();

            // The WASM host ends the mark when the dispatch promise resolves, so it is up for the 1.5 s the handler
            // takes — and the button draws it as Flux does: the label fades out where it stands, so the width
            // holds, and the spinner fades in over it. What is drawn is read IN the page, from the moment the mark
            // goes on, and the second press goes in as soon as it is seen: a round trip per check took longer than
            // the 1.5 s on a slow runner, the handler was done by the second press, and that press was rightly a
            // second save.
            await save.EvaluateAsync("""
                el => {
                    const label = el.querySelector('span'), spinner = el.querySelector('[data-ui-loading-indicator]');
                    const read = () => ({
                        busy: el.getAttribute('aria-busy') === 'true',
                        label: getComputedStyle(label).opacity,
                        spinner: getComputedStyle(spinner).opacity,
                        pointerEvents: getComputedStyle(el).pointerEvents,
                        width: el.getBoundingClientRect().width,
                    });
                    let seen = false;
                    window.__raskDrawnWaiting = new Promise(done => {
                        const look = () => {
                            const now = read();
                            seen ||= now.busy;
                            if (seen && (!now.busy || (now.label === '0' && now.spinner === '1'))) done(now); else requestAnimationFrame(look);
                        };
                        look();
                    });
                }
                """);
            await save.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");

            await Expect(save).ToHaveAttributeAsync("aria-busy", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 5_000 });
            await Page.Keyboard.PressAsync("Enter");

            var drawn = await Page.EvaluateAsync<System.Text.Json.JsonElement>("() => window.__raskDrawnWaiting");
            Assert.True(drawn.GetProperty("busy").GetBoolean(), "the handler was done before the button was drawn as waiting.");
            Assert.Equal("0", drawn.GetProperty("label").GetString());
            Assert.Equal("1", drawn.GetProperty("spinner").GetString());
            Assert.Equal("none", drawn.GetProperty("pointerEvents").GetString());
            Assert.Equal(before!.Width, drawn.GetProperty("width").GetDouble(), 0.5);

            await Expect(count).ToContainTextAsync("Saved 1 time", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(save).Not.ToHaveAttributeAsync("aria-busy", "true", new LocatorAssertionsToHaveAttributeOptions { Timeout = 5_000 });
            await Page.WaitForTimeoutAsync(2_000);
            await Expect(count).ToContainTextAsync("Saved 1 time ");
        });

        // Last: it leaves the page.
        await StepAsync("a button given a route navigates without reloading the app", async () =>
        {
            var button = Page.Locator("[data-testid='ui-button-route']")
                .GetByRole(AriaRole.Link, new LocatorGetByRoleOptions { Name = "See the badge" });

            // A value on window survives only a client-side navigation: a full document load starts a fresh window and
            // boots the app again, which is what a link without data-rask-nav costs even when its URL is the same.
            await Page.EvaluateAsync("() => { window.__raskStayedInApp = true; }");
            await button.ClickAsync();

            await Expect(Page.Locator("main h1")).ToContainTextAsync("Badge",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            Assert.True(await Page.EvaluateAsync<bool>("() => window.__raskStayedInApp === true"),
                "the button reloaded the app instead of navigating inside it.");
        });
    });

    // Waits for the dialog's own transitions — it grows or slides in over 150ms — rather than for a delay.
    private static Task Settled(ILocator dialog) =>
        dialog.EvaluateAsync("d => Promise.all(d.getAnimations().map(a => a.finished.catch(() => {})))");

    // The words of the row that has focus: where the keyboard cursor is, to a screen reader.
    private Task<string> FocusedRowAsync() =>
        Page.EvaluateAsync<string>(
            "() => { const a = document.activeElement; "
            + "return a && a.hasAttribute('data-active') && /^menuitem/.test(a.getAttribute('role') || '') ? a.textContent.trim() : ''; }");

    private static async Task WaitForCursorAsync(Func<Task<string>> read, string expected)
    {
        var last = "";
        for (var i = 0; i < 50; i++)
        {
            last = await read();
            if (last.StartsWith(expected, StringComparison.Ordinal))
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"the menu cursor never reached \"{expected}\" (it is on \"{last}\").");
    }
}
