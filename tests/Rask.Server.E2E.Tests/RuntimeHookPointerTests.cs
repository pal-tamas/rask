using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The hooks a pointer drives — a tooltip, a hover-opening panel, a menu's lit row and the safe area towards
///     its submenu — in a real browser, against what Flux UI's live pages did on 2026-10-07.
/// </summary>
/// <remarks>
///     Flux opens both a tooltip and a <c>flux:dropdown hover</c> in the pointerenter's own task (0–1 ms between
///     the event and the popover's <c>beforetoggle</c>) and closes them in the pointerleave's, so every
///     assertion here is made with no wait at all: a hook that needed a frame would fail it.
///     <para>
///         Two journeys over <see cref="PointerHookPage" />: a mouse and a keyboard (tooltips, hover panels, a menu's
///         lit row and its submenu's safe area), and a finger on a touch screen (a tooltip under a resting finger, a
///         tap on a hover trigger). Each step starts from a document of its own (<see cref="HookSession.LoadAgainAsync" />): the
///         hooks keep what a gesture left — a dismissed tooltip, the last move looked at, a finger seen — and a step
///         proves what a fresh page does.
///     </para>
/// </remarks>
public sealed class RuntimeHookPointerTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // A touch screen: what a finger does is a touch, and the mouse events the browser makes of it.
    private static readonly BrowserNewContextOptions Phone = new() { ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true };

    [Fact]
    public async Task A_mouse_and_the_keyboard_drive_tooltips_hover_panels_and_a_menus_lit_row_as_Flux_does()
    {
        await using var session = await HookSession.OpenAsync<PointerHookPage>(playwright, journey: nameof(RuntimeHookPointerTests));
        var page = session.Page;

        await session.StepAsync("A tooltip shows the moment the pointer arrives and hides the moment it leaves", async () =>
        {
            await page.HoverAsync("#tip-trigger");
            var shown = await session.ShownAsync("#bubble");
            var expanded = await page.GetAttributeAsync("#tip-trigger", "aria-expanded");
            await page.Mouse.MoveAsync(900, 600);

            Assert.True(shown, "the tooltip was not open in the pointerenter's own task");
            Assert.Equal("true", expanded);
            Assert.False(await session.ShownAsync("#bubble"));
            Assert.Equal("false", await page.GetAttributeAsync("#tip-trigger", "aria-expanded"));
        });

        await session.StepAsync("A tooltip on an element that is no button reaches the top layer", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#plain-trigger");

            // The clipping card around it is 40px tall and the bubble sits below that: only the top layer shows it.
            Assert.True(await session.ShownAsync("#plain-bubble"));
            Assert.True(await page.Locator("#plain-bubble").IsVisibleAsync());
        });

        await session.StepAsync("A press dismisses a tooltip until the pointer has left and come back", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#tip-trigger");
            await page.Mouse.DownAsync();
            var whilePressed = await session.ShownAsync("#bubble");
            await page.Mouse.UpAsync();
            await page.Mouse.MoveAsync(await CenterX(page, "#tip-trigger") + 2, await CenterY(page, "#tip-trigger"));
            var stillOver = await session.ShownAsync("#bubble");
            await page.Mouse.MoveAsync(900, 600);
            await page.HoverAsync("#tip-trigger");

            Assert.False(whilePressed);
            Assert.False(stillOver);
            Assert.True(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("Keyboard focus shows a tooltip keeps it when the pointer leaves and Escape hides it", async () =>
        {
            await session.LoadAgainAsync();
            await session.TabToAsync("#tip-trigger");
            var onFocus = await session.ShownAsync("#bubble");
            await page.HoverAsync("#tip-trigger");
            await page.Mouse.MoveAsync(900, 600);
            var afterPointerLeft = await session.ShownAsync("#bubble");
            await page.Keyboard.PressAsync("Escape");
            var afterEscape = await session.ShownAsync("#bubble");
            await session.TabToAsync("#tip-trigger");
            await page.Keyboard.PressAsync("Tab");

            Assert.True(onFocus);
            Assert.True(afterPointerLeft, "the pointer leaving took the tooltip from a reader who tabbed to it");
            Assert.False(afterEscape);
            Assert.False(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("An interactive tooltip stays when focus drops to nothing until a press outside and a plain one closes", async () =>
        {
            await session.LoadAgainAsync();
            await session.TabToAsync("#tip-trigger");
            await page.EvaluateAsync("() => document.activeElement.blur()");
            var interactive = await session.ShownAsync("#bubble");
            await page.Mouse.ClickAsync(700, 500);
            var afterPressOutside = await session.ShownAsync("#bubble");
            await session.TabToAsync("#plain-trigger");
            var plainShown = await session.ShownAsync("#plain-bubble");
            await page.EvaluateAsync("() => document.activeElement.blur()");

            // Flux UI's interactive tooltip is still open after its trigger's blur(); its plain one is not.
            Assert.True(interactive);
            Assert.False(afterPressOutside);
            Assert.True(plainShown);
            Assert.False(await session.ShownAsync("#plain-bubble"));
        });

        await session.StepAsync("Focus that a click gave does not keep a tooltip when the pointer leaves", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#tip-trigger");
            await page.Mouse.MoveAsync(900, 600);
            await page.HoverAsync("#tip-trigger");
            var returned = await session.ShownAsync("#bubble");
            await page.Mouse.MoveAsync(900, 600);

            // Flux: the trigger still had focus from the click, and the tooltip left with the pointer all the same.
            Assert.Equal("tip-trigger", await session.FocusAsync());
            Assert.True(returned);
            Assert.False(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("A pointer moving off a tooltips trigger crosses the gap unseen and may rest on the tooltip", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#tip-trigger");

            // Leaving the trigger for the gap, in one task: the move before it was looked at, the one after it is not.
            var crossing = await page.EvaluateAsync<bool>(
                """
                () => {
                    const trigger = document.querySelector('#tip-trigger');
                    trigger.dispatchEvent(new PointerEvent('pointermove', { bubbles: true, clientX: 1, clientY: 1 }));
                    trigger.dispatchEvent(new PointerEvent('pointerout', { bubbles: true, relatedTarget: document.body }));
                    document.body.dispatchEvent(new PointerEvent('pointermove', { bubbles: true, clientX: 2, clientY: 2 }));
                    return document.querySelector('#bubble').matches(':popover-open');
                }
                """);
            await page.WaitForTimeoutAsync(150);
            await page.HoverAsync("#bubble");
            var resting = await session.ShownAsync("#bubble");
            await page.WaitForTimeoutAsync(150);
            await page.Mouse.MoveAsync(900, 600);

            // Flux's tooltip, walked from its trigger onto itself, stays; the first move off both closes it.
            Assert.True(crossing, "leaving the trigger closed the tooltip before a move was looked at");
            Assert.True(resting, "the pointer resting on the tooltip closed it");
            Assert.False(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("A trigger that names its bubble itself keeps it over either and says nothing of its own menu", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#own-trigger");
            var shown = await session.ShownAsync("#own-bubble");
            var trigger = (await page.Locator("#own-trigger").BoundingBoxAsync())!;
            var bubble = (await page.Locator("#own-bubble").BoundingBoxAsync())!;
            await page.HoverAsync("#own-bubble");
            await page.WaitForTimeoutAsync(150);
            await page.Mouse.MoveAsync(bubble.X + 6, bubble.Y + 6);
            var resting = await session.ShownAsync("#own-bubble");
            await page.WaitForTimeoutAsync(150);
            await page.Mouse.MoveAsync(900, 600);

            Assert.True(shown, "the tooltip was not open in the pointerenter's own task");
            // Against the trigger, not against the icon that comes first in it.
            Assert.Equal(trigger.X, bubble.X, 0.5);
            Assert.True(resting, "the pointer resting on the tooltip closed it");
            Assert.False(await session.ShownAsync("#own-bubble"));
            Assert.Equal("false", await page.GetAttributeAsync("#own-trigger", "aria-expanded"));
        });

        await session.StepAsync("A trigger that names its bubble itself shows it to the keyboard and closes it when focus leaves", async () =>
        {
            await session.LoadAgainAsync();
            await session.TabToAsync("#own-trigger");
            var shown = await session.ShownAsync("#own-bubble");
            await page.Mouse.MoveAsync(900, 600);
            await page.Mouse.MoveAsync(910, 600);
            var nudged = await session.ShownAsync("#own-bubble");
            await page.Keyboard.PressAsync("Tab");

            Assert.True(shown);
            Assert.True(nudged, "a nudge of the mouse closed the tooltip of what the keyboard is on");
            Assert.False(await session.ShownAsync("#own-bubble"));
        });

        await session.StepAsync("A press dismisses the tooltip of a button that stands in an open popover", async () =>
        {
            await session.LoadAgainAsync();
            await page.EvaluateAsync("() => document.querySelector('#own-panel').showPopover()");
            await page.HoverAsync("#in-panel");
            var shown = await session.ShownAsync("#in-panel-bubble");
            await page.Mouse.DownAsync();
            var pressed = await session.ShownAsync("#in-panel-bubble");
            await page.Mouse.UpAsync();

            Assert.True(shown);
            Assert.False(pressed);
        });

        await session.StepAsync("A pointer that came to rest closes a tooltip with its first move into the gap", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#tip-trigger");
            var box = await page.Locator("#tip-trigger").BoundingBoxAsync();
            await page.Mouse.MoveAsync(box!.X + 5, box.Y + box.Height + 5);

            Assert.False(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("A hover panel opens at once over its trigger stays over itself and closes over neither", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#hover-trigger");
            var overTrigger = await session.ShownAsync("#panel");
            var locked = await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflow");
            var focus = await session.FocusAsync();
            await page.HoverAsync("#panel-link");
            var overPanel = await session.ShownAsync("#panel");
            // A move is looked at once in 100 ms, and the one onto the panel was: the pointer rests before it leaves.
            await page.WaitForTimeoutAsync(150);
            await page.Mouse.MoveAsync(900, 600);

            Assert.True(overTrigger);
            Assert.Equal("visible", locked);
            Assert.Equal("BODY", focus);
            Assert.True(overPanel);
            Assert.False(await session.ShownAsync("#panel"));
        });

        await session.StepAsync("A pointer that came to rest closes a hover panel with its first move into the gap", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#hover-trigger");
            var box = await page.Locator("#hover-trigger").BoundingBoxAsync();
            await page.Mouse.MoveAsync(box!.X + 10, box.Y + box.Height + 5);

            // Flux's panel sat 10px under its trigger: the move that opened it is not looked at, the next one is.
            Assert.False(await session.ShownAsync("#panel"));
        });

        await session.StepAsync("A panel the pointer left hands focus to nobody where one shut any other way hands it to its button", async () =>
        {
            await session.LoadAgainAsync();
            const string Active = "() => document.activeElement.id || document.activeElement.tagName";
            // What the kit's dropdown trigger says, and what the hand-back finds a panel's button by.
            await page.EvaluateAsync("() => document.querySelector('#hover-trigger').setAttribute('aria-haspopup', 'true')");

            await page.HoverAsync("#hover-trigger");
            await page.Mouse.MoveAsync(900, 600);
            await page.WaitForFunctionAsync("() => !document.querySelector('#panel').matches(':popover-open')");
            var afterLeaving = await page.EvaluateAsync<string>(
                "async () => { await new Promise(done => setTimeout(done, 50)); return (" + Active + ")(); }");
            await page.EvaluateAsync(
                "async () => { const panel = document.querySelector('#panel'); panel.showPopover(); panel.hidePopover(); await new Promise(done => setTimeout(done, 50)); }");
            var afterShutting = await page.EvaluateAsync<string>(Active);

            Assert.Equal("BODY", afterLeaving);
            Assert.Equal("hover-trigger", afterShutting);
        });

        await session.StepAsync("A moving pointer is looked at once in 100 ms so it crosses the gap unseen", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#hover-trigger");

            // Moves made in one task are as close together as moves get: the first is looked at, the second is not.
            var crossing = await page.EvaluateAsync<bool>(
                """
                () => {
                    const move = (over, at) => over.dispatchEvent(new PointerEvent('pointermove', { bubbles: true, clientX: at, clientY: at }));
                    move(document.querySelector('#hover-trigger'), 1);
                    move(document.body, 2);
                    return document.querySelector('#panel').matches(':popover-open');
                }
                """);
            var later = await page.EvaluateAsync<bool>(
                """
                async () => {
                    await new Promise(done => setTimeout(done, 150));
                    document.body.dispatchEvent(new PointerEvent('pointermove', { bubbles: true, clientX: 3, clientY: 3 }));
                    return document.querySelector('#panel').matches(':popover-open');
                }
                """);

            Assert.True(crossing, "a move made straight after one that was looked at closed the panel");
            Assert.False(later, "a move over neither, 150 ms on, left the panel open");
        });

        await session.StepAsync("A press on a hover trigger keeps its panel and Enter opens it where focus alone does not", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#hover-trigger");
            var afterPress = await session.ShownAsync("#panel");
            await page.Mouse.MoveAsync(900, 600);
            await session.TabToAsync("#hover-trigger");
            var onFocus = await session.ShownAsync("#panel");
            await page.Keyboard.PressAsync("Enter");

            Assert.True(afterPress, "the trigger's own popovertarget toggled the hover-opened panel shut");
            Assert.False(onFocus);
            Assert.True(await session.ShownAsync("#panel"));
        });

        await session.StepAsync("A hover panel with a condition opens only while its root matches it", async () =>
        {
            await session.LoadAgainAsync();
            await page.HoverAsync("#rail-trigger");
            var expanded = await session.ShownAsync("#rail-menu");
            await page.Mouse.MoveAsync(900, 600);
            await page.CheckAsync("#collapsed");
            await page.HoverAsync("#rail-trigger");

            Assert.False(expanded);
            Assert.True(await session.ShownAsync("#rail-menu"));
        });

        await session.StepAsync("A menu the pointer opens takes no focus though it asks for it and one Enter opens does", async () =>
        {
            await session.LoadAgainAsync();
            // The checkbox is pressed, so it has focus: what the reader was on before the pointer wandered.
            await page.CheckAsync("#collapsed");
            await page.HoverAsync("#rail-trigger");
            var shown = await session.ShownAsync("#rail-menu");
            var underThePointer = await session.FocusAsync();
            await page.Mouse.MoveAsync(900, 600);
            await page.FocusAsync("#rail-trigger");
            await page.Keyboard.PressAsync("Enter");

            Assert.True(shown);
            // Flux's rail menu, 2026-10-09: document.activeElement was the same element before and after.
            Assert.Equal("collapsed", underThePointer);
            Assert.Equal("rail-menu", await session.FocusAsync());
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('rail-menu').hasAttribute('autofocus')"));
        });

        await session.StepAsync("The pointer leaving a menu darkens the row it lit and not the row that has focus", async () =>
        {
            await session.LoadAgainAsync();
            const string lit = "() => [...document.querySelectorAll('#menu > [data-active]')].map(r => r.id).join(',')";

            await page.HoverAsync("#row-c");
            await page.Mouse.MoveAsync(900, 600);
            var pointers = await page.EvaluateAsync<string>(lit);
            await page.HoverAsync("#row-c");
            // The keyboard moves on while the pointer rests: a render lights its row, and focus is on it.
            await page.EvaluateAsync("() => { document.getElementById('row-c').removeAttribute('data-active'); const d = document.getElementById('row-d'); d.setAttribute('data-active', ''); d.focus(); }");
            await page.Mouse.MoveAsync(900, 600);

            Assert.Equal(string.Empty, pointers);
            // Flux: the pointer leaving took nothing from the row the arrows were on.
            Assert.Equal("row-d", await page.EvaluateAsync<string>(lit));
        });

        await session.StepAsync("A pointer moving about inside its row does not take the light back from the keyboard", async () =>
        {
            await session.LoadAgainAsync();
            var row = (await page.Locator("#row-d").BoundingBoxAsync())!;

            await page.Mouse.MoveAsync(row.X + 100, row.Y + (row.Height / 2));
            var entered = await page.EvaluateAsync<string>("() => document.querySelector('#menu > [data-active]').id");
            // The arrows go on to another row while the pointer rests where it is.
            await page.EvaluateAsync("() => { document.getElementById('row-d').removeAttribute('data-active'); document.getElementById('row-c').setAttribute('data-active', ''); }");
            await page.Mouse.MoveAsync(row.X + 8, row.Y + (row.Height / 2), new Microsoft.Playwright.MouseMoveOptions { Steps = 6 });

            Assert.Equal("row-d", entered);
            // Flux: 3 px along the same row, onto its icon, and the lit row was still the keyboard's.
            Assert.Equal("row-c", await page.EvaluateAsync<string>("() => document.querySelector('#menu > [data-active]').id"));
        });

        await session.StepAsync("Focus follows the row given the tab stop and leaves a lit row that says it is the pointers", async () =>
        {
            await session.LoadAgainAsync();
            await session.HooksLoadedAsync();
            const string settle = "() => new Promise(done => requestAnimationFrame(() => done()))";

            await page.ClickAsync("#picker-open");
            var opened = await session.FocusAsync();
            // What a render writes for a row the pointer lit: lit, and still no tab stop.
            await page.EvaluateAsync("() => document.getElementById('pick-a').setAttribute('data-active', '')");
            await page.EvaluateAsync(settle);
            var pointerLit = await session.FocusAsync();
            // And for the row the keyboard arrives on: the tab stop.
            await page.EvaluateAsync("() => document.getElementById('pick-a').setAttribute('tabindex', '0')");
            await page.EvaluateAsync(settle);
            var keyboards = await session.FocusAsync();
            // A menu that keeps no roving tab stop at all is followed by data-active alone, as it always was.
            await page.EvaluateAsync("() => document.getElementById('pick-c').setAttribute('data-active', '')");
            await page.EvaluateAsync(settle);

            Assert.Equal("picker", opened);
            Assert.Equal("picker", pointerLit);
            Assert.Equal("pick-a", keyboards);
            Assert.Equal("pick-c", await session.FocusAsync());
        });

        await session.StepAsync("The row under the pointer is the only lit row and none is when the pointer leaves the menu", async () =>
        {
            await session.LoadAgainAsync();
            const string lit = "() => [...document.querySelectorAll('#menu > [data-active], #menu > span > [data-active]')].map(r => r.id).join(',')";

            await page.HoverAsync("#row-c");
            var overThird = await page.EvaluateAsync<string>(lit);
            await page.HoverAsync("#row-disabled");
            var overDisabled = await page.EvaluateAsync<string>(lit);
            await page.Mouse.MoveAsync(900, 600);

            // #row-a was rendered lit — the keyboard cursor — and gave way to the pointer.
            Assert.Equal("row-c", overThird);
            Assert.Equal("row-c", overDisabled);
            Assert.Equal(string.Empty, await page.EvaluateAsync<string>(lit));
        });

        await session.StepAsync("The diagonal towards an open submenu does not touch the rows it crosses", async () =>
        {
            await session.LoadAgainAsync();
            var row = (await page.Locator("#row-sub").BoundingBoxAsync())!;
            var flyout = (await page.Locator("#flyout").BoundingBoxAsync())!;
            await page.EvaluateAsync("() => { window.__over = []; document.addEventListener('pointerover', e => { const r = e.target.closest('[role=menuitem]'); if (r) window.__over.push(r.id); }, true); }");

            // From the left end of the submenu's row to the bottom of its flyout: straight across the rows below.
            await page.Mouse.MoveAsync(row.X + 12, row.Y + row.Height / 2);
            for (var i = 1; i <= 12; i++)
            {
                await page.Mouse.MoveAsync(
                    row.X + 12 + ((flyout.X + 10 - row.X - 12) * i / 12),
                    row.Y + (row.Height / 2) + ((flyout.Y + flyout.Height - 8 - row.Y - (row.Height / 2)) * i / 12));
            }

            var crossed = await page.EvaluateAsync<string[]>("() => window.__over");
            Assert.DoesNotContain("row-c", crossed);
            Assert.DoesNotContain("row-d", crossed);
            Assert.Contains("fly-d", crossed);
            Assert.Equal(0, await page.Locator("#row-sub > span[data-rask-managed]").CountAsync());
        });

        await session.StepAsync("A move that is not towards the submenu reaches the next row at once", async () =>
        {
            await session.LoadAgainAsync();
            var row = (await page.Locator("#row-sub").BoundingBoxAsync())!;

            await page.Mouse.MoveAsync(row.X + 12, row.Y + (row.Height / 2));
            await page.Mouse.MoveAsync(row.X + 14, row.Y + (row.Height / 2));
            await page.Mouse.MoveAsync(row.X + 12, row.Y + row.Height + 10);

            // Flux lit the next row 26 ms after the pointer left the submenu's, with no grace period.
            Assert.Equal("row-c", await page.EvaluateAsync<string>("() => document.querySelector('#menu [data-active]').id"));
        });
    }

    [Fact]
    public async Task A_finger_shows_a_tooltip_while_it_rests_and_each_tap_toggles_a_hover_panel()
    {
        await using var session = await HookSession.OpenAsync<PointerHookPage>(playwright, Phone, journey: nameof(RuntimeHookPointerTests) + ".Phone");
        var page = session.Page;

        await session.StepAsync("A finger shows a tooltip while it rests on the trigger and lifting it hides it", async () =>
        {
            var cdp = await page.Context.NewCDPSessionAsync(page);

            await FingerDownAsync(cdp, page, "#tip-trigger");
            var resting = await session.ShownAsync("#bubble");
            var expanded = await page.GetAttributeAsync("#tip-trigger", "aria-expanded");
            await FingerUpAsync(cdp, page);

            // Flux on a phone: the finger's pointerenter shows it, the press its lifting makes hides it.
            Assert.True(resting, "a finger on the trigger did not show the tooltip");
            Assert.Equal("true", expanded);
            Assert.False(await session.ShownAsync("#bubble"));
        });

        await session.StepAsync("A tap that outlasts a few frames still leaves the tooltip shown", async () =>
        {
            await session.LoadAgainAsync();
            var cdp = await page.Context.NewCDPSessionAsync(page);

            await FingerDownAsync(cdp, page, "#tip-trigger", held: 80);
            await FingerUpAsync(cdp, page);

            // A person's tap is down 50-150 ms, several frames: the owner's tap opens the tooltip however busy the page.
            Assert.True(await session.ShownAsync("#bubble"), "a tap did not leave the tooltip shown");
        });

        await session.StepAsync("Once a finger has shown a tooltip no finger shows one again until a mouse moves", async () =>
        {
            await session.LoadAgainAsync();
            var cdp = await page.Context.NewCDPSessionAsync(page);

            await FingerDownAsync(cdp, page, "#tip-trigger");
            await FingerUpAsync(cdp, page);
            await FingerDownAsync(cdp, page, "#plain-trigger");
            var another = await session.ShownAsync("#plain-bubble");
            await FingerUpAsync(cdp, page);
            await page.Mouse.MoveAsync(300, 600);
            await FingerDownAsync(cdp, page, "#plain-trigger");
            var afterMouse = await session.ShownAsync("#plain-bubble");
            await FingerUpAsync(cdp, page);

            Assert.False(another, "a second finger showed a tooltip, where Flux's shows none until a mouse moves");
            Assert.True(afterMouse);
        });

        // Measured on Flux UI's popover page at 390 × 844 on a touch screen (2026-10-27): each tap on a hover trigger toggles
        // its panel, as a press on any popover's button does, and so does Enter on the button a tap opened it from. A
        // finger never hovers, so nothing opened it before the tap.
        await session.StepAsync("On a touch screen each tap on a hover trigger toggles its panel and so does Enter", async () =>
        {
            await session.LoadAgainAsync();
            await page.TapAsync("#hover-trigger");
            var first = await session.ShownAsync("#panel");
            await page.TapAsync("#hover-trigger");
            var second = await session.ShownAsync("#panel");
            await page.TapAsync("#hover-trigger");
            await page.Keyboard.PressAsync("Enter");

            Assert.True(first, "a tap did not open the hover panel");
            Assert.False(second, "a second tap kept the hover panel open, as a mouse press over it does");
            Assert.False(await session.ShownAsync("#panel"), "Enter kept a panel a tap opened, as it keeps one the pointer opened");
        });
    }

    // A finger put down on the middle of `selector` and held there, longer than a tap (rask-hover.ts's TAP_MS).
    private static async Task FingerDownAsync(ICDPSession cdp, IPage page, string selector, int held = 500)
    {
        await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object>
        {
            ["type"] = "touchStart",
            ["touchPoints"] = new[] { new Dictionary<string, object> { ["x"] = await CenterX(page, selector), ["y"] = await CenterY(page, selector) } },
        });
        await page.WaitForTimeoutAsync(held);
    }

    // The finger lifted, and the click the browser makes of it come.
    private static async Task FingerUpAsync(ICDPSession cdp, IPage page)
    {
        await page.EvaluateAsync("() => { window.__clicked = new Promise(done => addEventListener('click', done, { once: true, capture: true })); }");
        await cdp.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });
        await page.EvaluateAsync("() => window.__clicked");
    }

    private static async Task<float> CenterX(Microsoft.Playwright.IPage page, string selector)
    {
        var box = (await page.Locator(selector).BoundingBoxAsync())!;
        return box.X + (box.Width / 2);
    }

    private static async Task<float> CenterY(Microsoft.Playwright.IPage page, string selector)
    {
        var box = (await page.Locator(selector).BoundingBoxAsync())!;
        return box.Y + (box.Height / 2);
    }
}

/// <summary>The attributes of the pointer hooks, written out by hand.</summary>
public sealed partial class PointerHookPage : Component
{
    private const string Html = """
        <style>
          body { margin: 0; font: 14px/20px sans-serif; }
          [popover] { margin: 0; border: 1px solid #999; padding: 4px; }
          #menu, #flyout { position: fixed; display: block; width: 160px; padding: 0; }
          [role=menuitem] { display: block; width: 100%; height: 30px; box-sizing: border-box; border: 0; text-align: left; }
          [data-active] { background: #ddd; }
        </style>
        <span id="tip" data-rask-tooltip="bubble" style="position:fixed;left:20px;top:20px">
          <button id="tip-trigger" type="button" aria-expanded="false" aria-controls="bubble">?</button>
          <div id="bubble" popover="manual" role="tooltip" style="position:fixed;left:20px;top:60px">Help</div>
        </span>
        <div style="position:fixed;left:200px;top:20px;width:120px;height:40px;overflow:hidden">
          <span data-rask-tooltip="plain-bubble">
            <span id="plain-trigger" tabindex="0">hover me</span>
            <div id="plain-bubble" popover="manual" role="tooltip" style="position:fixed;left:200px;top:80px">Outside the card</div>
          </span>
        </div>
        <button id="own-trigger" type="button" aria-haspopup="menu" aria-expanded="false" data-rask-tooltip="own-bubble" style="position:fixed;left:800px;top:20px;padding:0"><i style="margin-left:40px">i</i></button>
        <div id="own-panel" popover="manual" style="position:fixed;left:800px;top:200px">
          <button id="in-panel" type="button" data-rask-tooltip="in-panel-bubble">Save</button>
        </div>
        <div>
          <div id="own-bubble" popover="manual" role="tooltip" data-rask-place="bottom start 15 0">Its own words</div>
          <div id="in-panel-bubble" popover="manual" role="tooltip" style="position:fixed;left:800px;top:300px">Saves it</div>
        </div>
        <div id="hover" data-rask-hover="panel" style="position:fixed;left:20px;top:140px">
          <button id="hover-trigger" type="button" popovertarget="panel" style="height:30px">Preview</button>
          <div id="panel" popover style="position:fixed;left:20px;top:180px;width:200px;height:80px">
            <a id="panel-link" href="#">Open</a>
          </div>
        </div>
        <input id="collapsed" type="checkbox" style="position:fixed;left:400px;top:20px">
        <div id="rail" data-rask-hover="rail-menu" data-rask-hover-if="input:checked ~ *" style="position:fixed;left:400px;top:60px">
          <button id="rail-trigger" type="button" popovertarget="rail-menu">Rail item</button>
          <div id="rail-menu" popover role="menu" tabindex="-1" autofocus style="position:fixed;left:400px;top:100px">Menu</div>
        </div>
        <button id="picker-open" type="button" popovertarget="picker" aria-haspopup="true" style="position:fixed;left:600px;top:20px">Pick</button>
        <div id="picker" popover role="menu" tabindex="-1" autofocus style="position:fixed;left:600px;top:60px;width:160px">
          <button id="pick-a" type="button" role="menuitem" tabindex="-1">One</button>
          <button id="pick-b" type="button" role="menuitem" tabindex="-1">Two</button>
          <button id="pick-c" type="button" role="menuitem">Three</button>
        </div>
        <div id="menu" role="menu" tabindex="-1" data-rask-menu-pointer style="left:20px;top:320px">
          <button id="row-a" type="button" role="menuitem" data-active>New</button>
          <span>
            <button id="row-sub" type="button" role="menuitem" aria-haspopup="menu" data-rask-safe-area="flyout">Sort by</button>
            <div id="flyout" role="menu" style="left:180px;top:350px">
              <button id="fly-a" type="button" role="menuitem">Name</button>
              <button id="fly-b" type="button" role="menuitem">Date</button>
              <button id="fly-c" type="button" role="menuitem">Size</button>
              <button id="fly-d" type="button" role="menuitem">Kind</button>
            </div>
          </span>
          <button id="row-c" type="button" role="menuitem">Filter</button>
          <button id="row-d" type="button" role="menuitem"><span id="row-d-icon" style="display:inline-block;width:24px">x</span>Delete</button>
          <button id="row-disabled" type="button" role="menuitem" aria-disabled="true">Archive</button>
        </div>
        """;

    protected override Component? HeadAssets => Markup.Title["pointer hooks"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[Raw.Value(Html)];
}
