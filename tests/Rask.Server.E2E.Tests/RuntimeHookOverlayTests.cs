using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The hooks an overlay needs — where focus goes around a popover, a dialog a render opens, how a modal is
///     dismissed, <c>data-open</c>, and the page lock — in a real browser.
/// </summary>
/// <remarks>
///     Measured on Flux UI's live pages on 2026-10-07: its modal carries <c>open</c> and <c>data-open</c> while
///     shown and fires <c>cancel</c> then <c>close</c> for Escape AND for a press outside; under an open select,
///     dropdown and popover <c>&lt;html&gt;</c> has <c>overflow: hidden; pointer-events: none; scrollbar-gutter:
///     stable</c>, and under a modal the same without <c>pointer-events</c>; a press outside a menu left focus
///     on the button that opens it. The gutter is kept only where a scrollbar was taking room, which the
///     browser here — scrollbars hidden, as in every headless run — never has: <c>RuntimeHookLockTests</c>.
///     <para>
///         Two journeys over <see cref="OverlayHookPage" />: popovers, dialogs and the lock under a mouse and a keyboard,
///         and a tap on a touch screen. Each step starts from a document of its own (<see cref="HookSession.LoadAgainAsync" />), so no
///         overlay a step left open and nothing it left on <c>window</c> reaches the next.
///     </para>
/// </remarks>
public sealed class RuntimeHookOverlayTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Lock = "() => { const s = getComputedStyle(document.documentElement); return s.overflow + '|' + s.pointerEvents + '|' + s.scrollbarGutter; }";

    [Fact]
    public async Task Popovers_and_dialogs_take_and_hand_back_focus_close_as_Flux_closes_them_and_hold_the_page_still()
    {
        await using var session = await HookSession.OpenAsync<OverlayHookPage>(playwright, journey: nameof(RuntimeHookOverlayTests));
        var page = session.Page;

        await session.StepAsync("Tabbing out of an open popover closes it and shift tab back to its button does not", async () =>
        {
            await page.ClickAsync("#pop-open");
            await page.FocusAsync("#pop-first");
            await page.Keyboard.PressAsync("Shift+Tab");
            var backOnInvoker = await session.ShownAsync("#pop");
            await page.FocusAsync("#pop-last");
            await page.Keyboard.PressAsync("Tab");

            Assert.True(backOnInvoker, "going back to the button that opens it closed the popover");
            Assert.False(await session.ShownAsync("#pop"));
            Assert.Equal("after", await session.FocusAsync());
        });

        await session.StepAsync("Focus leaving the button of an open popover for anything but the popover closes it", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#pop-open");
            await page.Keyboard.PressAsync("Tab");
            var insideFromTheButton = await session.ShownAsync("#pop");
            await page.FocusAsync("#pop-open");
            await page.FocusAsync("#after");

            // Measured on Flux's popover: focus stays on the trigger as it opens, Tab walks into the panel, and
            // Shift+Tab off the trigger closes it.
            Assert.True(insideFromTheButton, "walking from the button into its popover closed it");
            Assert.False(await session.ShownAsync("#pop"));
        });

        await session.StepAsync("A popover closed by a press outside hands focus to the button that opens it", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#pop-open");
            await page.FocusAsync("#pop-first");
            await page.Mouse.ClickAsync(900, 650);

            await Expect(page.Locator("#pop")).ToBeHiddenAsync();
            await Expect(page.Locator("#pop-open")).ToBeFocusedAsync();
        });

        await session.StepAsync("A manual popover is left open when focus leaves it", async () =>
        {
            await session.LoadAgainAsync();
            await page.EvaluateAsync("() => document.getElementById('manual').showPopover()");
            await page.FocusAsync("#manual-button");
            await page.Keyboard.PressAsync("Tab");

            Assert.True(await session.ShownAsync("#manual"));
        });

        await session.StepAsync("A dialog the page says is open is a real modal and closes when the page stops saying so", async () =>
        {
            await session.LoadAgainAsync();
            var dialog = page.Locator("#state");

            await page.ClickAsync("#state-open");
            await Expect(dialog).ToBeVisibleAsync();
            var modal = await dialog.EvaluateAsync<bool>("d => d.matches(':modal')");
            var marked = await dialog.EvaluateAsync<bool>("d => d.hasAttribute('data-open')");
            var backdrop = await dialog.EvaluateAsync<string>("d => getComputedStyle(d, '::backdrop').display");
            await page.ClickAsync("#state-close");

            Assert.True(modal, "the dialog was shown, but not in the top layer");
            Assert.True(marked);
            Assert.Equal("block", backdrop);
            await Expect(dialog).ToBeHiddenAsync();
            Assert.False(await dialog.EvaluateAsync<bool>("d => d.hasAttribute('data-open')"));
        });

        await session.StepAsync("A dialog that asks for it opens on its first control, past the box that scrolls, a list and a link", async () =>
        {
            await session.LoadAgainAsync();

            await page.ClickAsync("#first-open");

            await Expect(page.Locator("#first-field")).ToBeFocusedAsync();
        });

        await session.StepAsync("Escape on a state driven modal reaches the pages own close handler", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#state-open");
            await Expect(page.Locator("#state")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");

            await Expect(page.Locator("#closed")).ToHaveTextAsync("closed=1");
            await Expect(page.Locator("#state")).ToBeHiddenAsync();
        });

        await session.StepAsync("A modal dismissed by press closes on a press outside and stays through Escape", async () =>
        {
            await session.LoadAgainAsync();
            var dialog = page.Locator("#press");

            await dialog.EvaluateAsync("d => { window.__events = []; for (const n of ['cancel', 'close']) d.addEventListener(n, () => window.__events.push(n)); d.showModal(); }");
            await page.Keyboard.PressAsync("Escape");
            await page.Keyboard.PressAsync("Escape");
            var afterEscape = await dialog.EvaluateAsync<bool>("d => d.open");
            await page.Mouse.ClickAsync(10, 10);

            Assert.True(afterEscape, "Escape closed a modal that only a press outside closes");
            await Expect(dialog).ToBeHiddenAsync();
            await page.WaitForFunctionAsync("() => window.__events.length === 2");
            Assert.Equal(["cancel", "close"], await page.EvaluateAsync<string[]>("() => window.__events"));
        });

        await session.StepAsync("A modal dismissed by escape stays through a press outside and one inside never closes it", async () =>
        {
            await session.LoadAgainAsync();
            var dialog = page.Locator("#escape");

            await dialog.EvaluateAsync("d => d.showModal()");
            var marked = await dialog.EvaluateAsync<bool>("d => d.hasAttribute('data-open')");
            await page.Mouse.ClickAsync(10, 10);
            await page.ClickAsync("#escape-inside");
            var afterPresses = await dialog.EvaluateAsync<bool>("d => d.open");
            await page.Keyboard.PressAsync("Escape");

            Assert.True(marked, "a dialog the browser opened did not get data-open");
            Assert.True(afterPresses);
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(page.Locator("#escape[data-open]")).ToHaveCountAsync(0);
        });

        await session.StepAsync("An invoker command opens and closes a modal in an engine without invoker commands", async () =>
        {
            await session.LoadAgainAsync();
            // Take the feature away, as an older engine has it: the attributes stay, the behaviour does not.
            await page.EvaluateAsync("() => { delete HTMLButtonElement.prototype.commandForElement; for (const b of document.querySelectorAll('[commandfor]')) { const c = b.cloneNode(true); c.removeAttribute('command'); c.setAttribute('data-command', b.getAttribute('command')); b.replaceWith(c); } for (const b of document.querySelectorAll('[data-command]')) { Object.defineProperty(b, 'getAttribute', { value: function (n) { return n === 'command' ? Element.prototype.getAttribute.call(this, 'data-command') : Element.prototype.getAttribute.call(this, n); } }); } }");
            await page.ClickAsync("#command-open");
            var modal = await page.Locator("#command").EvaluateAsync<bool>("d => d.matches(':modal')");
            await page.ClickAsync("#command-close");

            Assert.True(modal);
            await Expect(page.Locator("#command")).ToBeHiddenAsync();
        });

        await session.StepAsync("An open overlay that asks holds the page still and lets go when it closes", async () =>
        {
            await session.LoadAgainAsync();
            var before = await page.EvaluateAsync<string>(Lock);
            await page.ClickAsync("#lock-open");
            var open = await page.EvaluateAsync<string>(Lock);
            var panel = await page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('lock')).pointerEvents");
            await page.ClickAsync("#lock-inside");
            var pressedInside = await page.EvaluateAsync<string>("() => document.getElementById('lock-inside').dataset.pressed || ''");
            await page.Keyboard.PressAsync("Escape");

            Assert.Equal("visible|auto|auto", before);
            // No gutter: this browser shows no scrollbar to keep one for (RuntimeHookLockTests drives one that does).
            Assert.Equal("hidden|none|auto", open);
            Assert.Equal("auto", panel);
            Assert.Equal("yes", pressedInside);
            Assert.Equal("visible|auto|auto", await page.EvaluateAsync<string>(Lock));
        });

        await session.StepAsync("A dialog shown as a popover holds the page still as any popover does", async () =>
        {
            await session.LoadAgainAsync();
            await page.ClickAsync("#lock-dialog-open");
            var open = await page.EvaluateAsync<string>(Lock);
            var asDialog = await page.EvaluateAsync<bool>("() => document.getElementById('lock-dialog').open");
            await page.Keyboard.PressAsync("Escape");

            // A date picker's popup: the element is a <dialog>, the browser shows it as a popover, and `open` stays false.
            Assert.Equal("hidden|none|auto", open);
            Assert.False(asDialog);
            Assert.Equal("visible|auto|auto", await page.EvaluateAsync<string>(Lock));
        });

        await session.StepAsync("Two locking overlays are counted and one removed while open lets go too", async () =>
        {
            await session.LoadAgainAsync();
            await page.EvaluateAsync("() => { document.getElementById('lock-scroll').showModal(); document.getElementById('lock').showPopover(); }");
            await page.WaitForTimeoutAsync(50);
            var both = await page.EvaluateAsync<string>(Lock);
            await page.EvaluateAsync("() => document.getElementById('lock').hidePopover()");
            await page.WaitForTimeoutAsync(50);
            var modalOnly = await page.EvaluateAsync<string>(Lock);
            await page.EvaluateAsync("() => document.getElementById('lock-scroll').remove()");
            await page.WaitForTimeoutAsync(50);

            Assert.Equal("hidden|none|auto", both);
            // Flux's modal: the page does not scroll, and keeps its pointer (the dialog makes it inert anyway).
            Assert.Equal("hidden|auto|auto", modalOnly);
            Assert.Equal("visible|auto|auto", await page.EvaluateAsync<string>(Lock));
        });
    }

    [Fact]
    public async Task A_tap_opens_a_popover_with_focus_left_on_its_button_where_a_click_hands_it_to_the_field()
    {
        await using var session = await HookSession.OpenAsync<OverlayHookPage>(playwright,
            new Microsoft.Playwright.BrowserNewContextOptions { HasTouch = true }, journey: nameof(RuntimeHookOverlayTests) + ".Touch");
        var page = session.Page;

        // Measured on Flux UI's select page (2026-10-27): a tap opens a searchable list with focus on its button, so no
        // keyboard rises over the list on a phone; a click or a key opens it with focus in the search field.
        await session.StepAsync("A tap opens a popover with focus left on its button where a click hands it to the field", async () =>
        {
            await page.TapAsync("#search-open");
            // The popover's toggle event, which hands focus back, is a task after the tap's.
            await page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => setTimeout(done)))");
            var tapped = await session.FocusAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#search-open");
            await page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => setTimeout(done)))");

            Assert.Equal("search-open", tapped);
            Assert.Equal("search-field", await session.FocusAsync());
        });
    }

}

/// <summary>The attributes of the overlay hooks, written out by hand, around one dialog the page's state opens.</summary>
public sealed partial class OverlayHookPage : Component
{
    private const string Html = """
        <style>body { margin: 0; height: 3000px } dialog { margin: auto; width: 200px; height: 100px }</style>
        <button id="pop-open" type="button" popovertarget="pop">Open</button>
        <div id="pop" popover style="position:fixed;left:20px;top:60px;margin:0">
          <button id="pop-first" type="button">First</button>
          <button id="pop-last" type="button">Last</button>
        </div>
        <button id="after" type="button">After</button>
        <div id="manual" popover="manual" style="position:fixed;left:300px;top:60px;margin:0"><button id="manual-button" type="button">In</button></div>
        <dialog id="press" data-rask-modal="press"><button type="button">Inside</button></dialog>
        <dialog id="escape" data-rask-modal="escape"><button id="escape-inside" type="button">Inside</button></dialog>
        <button id="command-open" type="button" command="show-modal" commandfor="command">Open</button>
        <dialog id="command" data-rask-modal><button id="command-close" type="button" command="close" commandfor="command">Close</button></dialog>
        <button id="first-open" type="button" command="show-modal" commandfor="first">Open</button>
        <dialog id="first" data-rask-modal data-rask-modal-focus>
          <div style="overflow-y:auto;height:60px">
            <a href="#help">Help</a><div tabindex="-1">A list</div><input id="first-field" role="combobox"><p style="height:200px"></p>
          </div>
          <button type="button">Save</button>
        </dialog>
        <button id="lock-open" type="button" popovertarget="lock">Lock</button>
        <div id="lock" popover data-rask-lock style="position:fixed;left:20px;top:200px;margin:0">
          <button id="lock-inside" type="button" onclick="this.dataset.pressed='yes'">Inside</button>
        </div>
        <dialog id="lock-scroll" data-rask-lock="scroll">Modal</dialog>
        <button id="lock-dialog-open" type="button" popovertarget="lock-dialog">Lock</button>
        <dialog id="lock-dialog" popover data-rask-lock style="position:fixed;left:20px;top:300px;margin:0">Calendar</dialog>
        <button id="search-open" type="button" popovertarget="search" style="position:fixed;left:300px;top:200px">Country</button>
        <div id="search" popover style="position:fixed;left:300px;top:240px;margin:0"><input id="search-field" autofocus></div>
        """;

    private bool _open;
    private int _closed;

    protected override Component? HeadAssets => Markup.Title["overlay hooks"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("closed")[$"closed={_closed}"],
        Button.Id("state-open").OnClick(() => _open = true)["open"],
        Dialog.Id("state").Data("rask-modal-open", _open ? "true" : "false").OnClose(() => { _open = false; _closed++; })[
            Button.Id("state-close").OnClick(() => _open = false)["close"]
        ],
        Div[Raw.Value(Html)]
    ];
}
