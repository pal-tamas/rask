using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The modal, opened by its trigger and by the page's state, in a browser (<see cref="UiKitActionsJourneys" />).</summary>
public sealed class UiKitModalTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : UiKitActionsJourneys(app, pw)
{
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

            // Ui.DialogClose closes it by command, and the button's own handler runs all the same.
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
                // Noted by the page itself: it is busy for as long as the handler runs, and the dialog then closes, before a slow machine may have looked.
                await action.EvaluateAsync(
                    """
                    b => { window.__bookBusy = false; new MutationObserver(() => { if (b.hasAttribute('data-loading')) window.__bookBusy = true; })
                        .observe(b, { attributes: true, attributeFilter: ['data-loading'] }); }
                    """);
                await action.ClickAsync();

                // Flux's footer: Cancel, then the action against the panel's end, both inside the panel at either width.
                Assert.True(cancel.X + cancel.Width <= actionBox.X, "Cancel does not stand before the action");
                Assert.True(actionBox.X + actionBox.Width <= panel.X + panel.Width, "the action runs past the panel's edge");
                await Expect(booking).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 10_000 });
                // What stood there before was never this line (nothing booked yet, or the merge at the other width),
                // so it is this booking's own.
                await Expect(buttons).ToContainTextAsync("Last action: booked 12 pallets.", new LocatorAssertionsToContainTextOptions { Timeout = 10_000 });
                Assert.True(await Page.EvaluateAsync<bool>("() => window.__bookBusy"), "the action was never marked data-loading while its handler ran.");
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

            // A script opened the modal again after the page had closed it: nothing told the page, and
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
}
