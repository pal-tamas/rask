using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     <c>Ui.Dropdown</c>, <c>Ui.Menu</c> and <c>Ui.Context</c> on a live SERVER page, under a pointer and a
///     keyboard: the attributes the kit writes and the hooks that act on them — in the browser, with nothing
///     sent over the socket while the reader moves about an open menu.
/// </summary>
/// <remarks>
///     Every expectation is what Flux UI's live dropdown, context and sidebar-demo pages did on 2026-10-09, read
///     as three things after each step — the rows carrying <c>data-active</c>, where focus is, which flyouts are
///     showing:
///     <list type="bullet">
///         <item>opened by a press: no row lit, focus on the menu, <c>&lt;html&gt;</c> locked (a dropdown and a
///         context menu both); a menu the pointer opened (the rail's) locks nothing and takes no focus;</item>
///         <item>the pointer lights the row it enters and focus does not move; the first arrow then lands ON
///         that row, and later arrows continue from whichever row is lit;</item>
///         <item>a row the keyboard lit stays lit when the pointer leaves the menu; one the pointer lit does
///         not;</item>
///         <item>a flyout opens under the pointer (3 ms), stays through the diagonal to it, and closes when another
///         row is entered — or (2026-11-02) when the pointer moves on outside its row and the flyout, heard once
///         per 100 ms or so: a pointer that leaves the menu and stops at once leaves it open;</item>
///         <item>ArrowRight goes into a flyout with its row and the flyout's first row both lit.</item>
///     </list>
///     <para>
///         Two journeys, each over one host: a desktop's pointer and keyboard (the locks, the marks, the pointer and
///         the arrows, the flyouts, a navigation link, the letters, the socket, a render meanwhile), and a phone's
///         finger (a tap into a submenu, a swipe, a long press). Each step starts on a fresh load, with the pointer
///         where a new page's is: what an open menu remembers is what the steps are about.
///     </para>
/// </remarks>
public sealed class UiMenuHookTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // "lit rows | focus | flyouts showing", for the dropdown under [data-testid=menu].
    private const string State = """
        () => {
            const menu = document.querySelector("[data-testid='menu'] [popover]");
            const words = el => el.textContent.trim();
            const rows = [...menu.querySelectorAll('[role^=menuitem]')];
            const active = document.activeElement;
            const focus = active === menu ? 'MENU' : rows.includes(active) ? words(active) : active.tagName;
            const flyouts = [...menu.querySelectorAll('[data-ui-menu-submenu]')]
                .filter(sub => sub.querySelector('[role=menu]').getClientRects().length > 0)
                .map(sub => words(sub.querySelector('[role=menuitem]')));
            return [rows.filter(row => row.hasAttribute('data-active')).map(words).join('+'), focus, flyouts.join('+')].join(' | ');
        }
        """;

    // Whether the browser's first word of the pointer over "Sort by" from here on comes from outside that row.
    private const string Entered = """
        () => {
            window.__entered = null;
            const row = [...document.querySelectorAll("[data-testid='menu'] [role^=menuitem]")].find(r => r.textContent.trim().startsWith('Sort by'));
            addEventListener('pointerover', e => {
                if (window.__entered === null && row.contains(e.target)) {
                    window.__entered = !(e.relatedTarget instanceof Node && row.contains(e.relatedTarget));
                }
            }, true);
        }
        """;

    private const string Lock = "() => { const s = getComputedStyle(document.documentElement); return s.overflow + '|' + s.pointerEvents; }";

    private static readonly BrowserNewContextOptions Phone = new() { ViewportSize = new() { Width = 390, Height = 844 }, IsMobile = true, HasTouch = true };

    [Fact]
    public async Task A_menu_under_a_pointer_and_a_keyboard_is_the_browsers_and_sends_the_server_nothing_while_the_reader_moves_about_it()
    {
        var sent = 0;
        var received = 0;
        await using var session = await HookSession.OpenAsync<MenuHookPage>(playwright, beforeLoad: page =>
        {
            page.WebSocket += (_, socket) =>
            {
                socket.FrameSent += (_, _) => Interlocked.Increment(ref sent);
                socket.FrameReceived += (_, _) => Interlocked.Increment(ref received);
            };
            return Task.CompletedTask;
        }, journey: nameof(UiMenuHookTests));
        var page = session.Page;

        await session.StepAsync("a pressed dropdown and a context menu lock the page, and a hover menu locks nothing and takes no focus", async () =>
        {
            await session.HooksLoadedAsync();

            await page.ClickAsync("#options");
            var underDropdown = await page.EvaluateAsync<string>(Lock);
            await page.Keyboard.PressAsync("Escape");
            var afterDropdown = await page.EvaluateAsync<string>(Lock);
            await page.ClickAsync("#area", new PageClickOptions { Button = MouseButton.Right });
            await Expect(page.Locator("[data-testid='context'] [popover]")).ToBeVisibleAsync();
            var underContext = await page.EvaluateAsync<string>(Lock);
            await page.Keyboard.PressAsync("Escape");
            await page.FocusAsync("#before");
            await page.HoverAsync("#hovered");
            await Expect(page.Locator("[data-testid='hover'] [popover]")).ToBeVisibleAsync();

            Assert.Equal("hidden|none", underDropdown);
            Assert.Equal("visible|auto", afterDropdown);
            Assert.Equal("hidden|none", underContext);
            Assert.Equal("visible|auto", await page.EvaluateAsync<string>(Lock));
            // Flux's rail menu: focus stayed on the button that had it.
            Assert.Equal("before", await session.FocusAsync());
        });

        await session.StepAsync("a dropdown, its trigger and its menu say data-open in the task the menu opens and closes in", async () =>
        {
            await FreshAsync(session);

            // One task: what is read between the press and the close is what the open menu's first frame is drawn
            // with — the server, a round trip away, has had no say. As on Flux's live dropdown page on 2026-11-02:
            // the ui-dropdown, its button and the menu (or navmenu) all carry it; nothing else does.
            const string Marks = """
                testid => {
                    const root = document.querySelector(`[data-testid='${testid}'] [data-ui-dropdown]`);
                    const parts = [root, root.querySelector('[popovertarget]'), root.querySelector('[popover]')];
                    const read = () => parts.map(el => el.hasAttribute('data-open') ? 1 : 0).join('');
                    parts[1].click();
                    const open = read();
                    const others = [...document.querySelectorAll('[data-open]')].filter(el => !parts.includes(el)).length;
                    parts[2].hidePopover();
                    return [open, String(others), read()].join(' ');
                }
                """;
            var menu = await page.EvaluateAsync<string>(Marks, "menu");
            var nav = await page.EvaluateAsync<string>(Marks, "nav");
            await page.ClickAsync("#area", new PageClickOptions { Button = MouseButton.Right });
            await Expect(page.Locator("[data-testid='context'] [popover]")).ToBeVisibleAsync();

            Assert.Equal("111 0 000", menu);
            Assert.Equal("111 0 000", nav);
            Assert.Null(await page.GetAttributeAsync("[data-testid='context'] [popover]", "data-open"));
        });

        await session.StepAsync("the pointer lights a row without taking focus and the first arrow lands on that row", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#options");
            await SeeAsync(page, " | MENU | ");

            await OverAsync(page, "Delete");
            await SeeAsync(page, "Delete | MENU | ");
            await OverAsync(page, "New post");
            await SeeAsync(page, "New post | MENU | ");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "New post | New post | ");
            await page.Keyboard.PressAsync("ArrowDown");

            await SeeAsync(page, "Sort by | Sort by | ");
        });

        await session.StepAsync("the arrows continue from the lit row and only a row the pointer lit goes dark when it leaves", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#options");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Sort by | Sort by | ");

            // The pointer lights another row; focus stays where the keyboard put it.
            await OverAsync(page, "New post");
            await SeeAsync(page, "New post | Sort by | ");
            // The next arrow counts from the lit row, not from the focused one.
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Sort by | Sort by | ");
            // The keyboard's row stays lit when the pointer goes.
            await page.Mouse.MoveAsync(900, 650, new MouseMoveOptions { Steps = 4 });
            await SeeAsync(page, "Sort by | Sort by | ");
            await OverAsync(page, "Delete");
            await SeeAsync(page, "Delete | Sort by | ");
            await page.Mouse.MoveAsync(900, 650, new MouseMoveOptions { Steps = 4 });

            await SeeAsync(page, " | Sort by | ");
        });

        await session.StepAsync("a flyout stays through the diagonal and after the pointer leaves the menu, and closes on another row", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#options");
            var row = (await Row(page, "Sort by").BoundingBoxAsync())!;

            await OverAsync(page, "Sort by");
            await SeeAsync(page, "Sort by | MENU | Sort by");
            var flyout = (await page.Locator("[data-testid='menu'] [data-ui-menu-submenu] > [role=menu]").First.BoundingBoxAsync())!;
            // From the row to the foot of its flyout, across "Filter" and "Delete": neither is entered.
            for (var step = 1; step <= 12; step++)
            {
                await page.Mouse.MoveAsync(
                    row.X + (row.Width / 2) + ((flyout.X + 8 - row.X - (row.Width / 2)) * step / 12),
                    row.Y + (row.Height / 2) + ((flyout.Y + flyout.Height - 8 - row.Y - (row.Height / 2)) * step / 12));
            }

            await OverAsync(page, "Popularity");
            await SeeAsync(page, "Popularity | MENU | Sort by");
            // Out of the flyout and the menu altogether in one quick flick, then still: Flux's flyout was still there
            // 400 ms later — it hears a move per 100 ms or so, and of this flick only the first step, still inside.
            var popularity = (await Row(page, "Popularity").BoundingBoxAsync())!;
            await page.Mouse.MoveAsync(popularity.X + popularity.Width + 60, popularity.Y + (popularity.Height / 2), new MouseMoveOptions { Steps = 5 });
            await page.WaitForTimeoutAsync(400);
            await SeeAsync(page, " | MENU | Sort by");
            await OverAsync(page, "Delete");

            await SeeAsync(page, "Delete | MENU | ");
        });

        await session.StepAsync("a pointer that moves on out of a submenu and the menu closes its flyout in the browser", async () =>
        {
            // Flux UI's dropdown and context menu, 2026-11-02: the pointer goes from "Sort by" into its flyout and on out
            // of its far side, at a hand's pace (a move every 130 ms; Flux hears one per 100 ms or so). A move heard
            // outside the row and the flyout closes the flyout: nothing is lit, focus has not moved, and nothing went
            // over the socket. (Leaving the row away from the flyout is the same rule — flux parity-menu walks it; this
            // menu opens at the window's left edge, with no room to its left.)
            await FreshAsync(session);
            await page.ClickAsync("#options");
            await page.WaitForTimeoutAsync(300);
            var (sentBefore, receivedBefore) = (Volatile.Read(ref sent), Volatile.Read(ref received));
            await OverAsync(page, "Sort by");
            await SeeAsync(page, "Sort by | MENU | Sort by");
            await OverAsync(page, "Name");
            await SeeAsync(page, "Name | MENU | Sort by");
            var name = (await Row(page, "Name").BoundingBoxAsync())!;

            // Along "Name" to the flyout's far edge, then past it.
            foreach (var x in new[] { name.X + name.Width - 20, name.X + name.Width + 30, name.X + name.Width + 60, name.X + name.Width + 90 })
            {
                await page.Mouse.MoveAsync(x, name.Y + (name.Height / 2));
                await page.WaitForTimeoutAsync(130);
            }

            await SeeAsync(page, " | MENU | ");
            Assert.Equal(0, Volatile.Read(ref sent) - sentBefore);
            Assert.Equal(0, Volatile.Read(ref received) - receivedBefore);
        });

        await session.StepAsync("an arrow that closes the flyout under a still pointer hands the light back to its row where the browser says it entered", async () =>
        {
            // Flux UI's dropdown, 2026-11-02 and 2026-11-04 (#1260): the pointer rests on a submenu's row, over its safe
            // area. The arrow puts focus on the next row and shuts the flyout, safe area and all; the browser then has the
            // pointer over the row itself, and says so as it says it: Chromium on a Mac from the safe area that is gone —
            // the row is entered again, lit, its flyout open, focus where the arrow put it, and when the pointer leaves
            // nothing stays lit; Chromium on Linux from the row itself — nothing is entered, and the arrow's row stays lit.
            await FreshAsync(session);
            await page.ClickAsync("#options");
            // The toggle the page hears has gone and its answer has come: from here on the socket is watched.
            await page.WaitForTimeoutAsync(300);
            var (sentBefore, receivedBefore) = (Volatile.Read(ref sent), Volatile.Read(ref received));
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Filter | Filter | ");
            await OverAsync(page, "Sort by");
            // A move inside the row, so the pointer is surely over the safe area that is now in it.
            var row = (await Row(page, "Sort by").BoundingBoxAsync())!;
            await page.Mouse.MoveAsync(row.X + (row.Width / 2) + 4, row.Y + (row.Height / 2));
            await SeeAsync(page, "Sort by | Filter | Sort by");
            await page.EvaluateAsync(Entered);

            await page.Keyboard.PressAsync("ArrowDown");
            await page.WaitForFunctionAsync("() => window.__entered !== null", null, new PageWaitForFunctionOptions { Timeout = 5_000 });
            var entered = await page.EvaluateAsync<bool>("() => window.__entered");
            await SeeAsync(page, entered ? "Sort by | Filter | Sort by" : "Filter | Filter | ");
            await page.Mouse.MoveAsync(900, 650, new MouseMoveOptions { Steps = 4 });
            await page.WaitForTimeoutAsync(150);

            // Lit rows and focus: whether the flyout outlives the pointer leaving its row is not this walk's.
            var after = (await page.EvaluateAsync<string>(State)).Split(" | ");
            Assert.Equal(entered ? ["", "Filter"] : ["Filter", "Filter"], after[..2]);
            Assert.Equal(0, Volatile.Read(ref sent) - sentBefore);
            Assert.Equal(0, Volatile.Read(ref received) - receivedBefore);
        });

        await session.StepAsync("following a navigation menu's link closes the dropdown and hands focus back to its trigger", async () =>
        {
            // Flux UI's dropdown, 2026-10-27, clicked and tapped alike.
            await FreshAsync(session);
            await page.ClickAsync("#account");
            Assert.True(await session.ShownAsync("[data-testid='nav'] [popover]"));

            await page.ClickAsync("[data-testid='nav'] a");
            await page.WaitForTimeoutAsync(200);

            Assert.False(await session.ShownAsync("[data-testid='nav'] [popover]"));
            Assert.Equal("account", await session.FocusAsync());
        });

        await session.StepAsync("ArrowRight goes into a flyout with its row still lit and ArrowLeft comes back out", async () =>
        {
            await FreshAsync(session);
            await page.FocusAsync("#options");

            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "New post | New post | ");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowRight");
            await SeeAsync(page, "Sort by+Name | Name | Sort by");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Sort by+Date | Date | Sort by");
            await page.Keyboard.PressAsync("ArrowLeft");
            await SeeAsync(page, "Sort by | Sort by | ");
            await page.Keyboard.PressAsync("Escape");

            await Expect(page.Locator("[data-testid='menu'] [popover]")).ToBeHiddenAsync();
            Assert.Equal("options", await session.FocusAsync());
        });

        await session.StepAsync("the arrows step over a disabled row and stop at the ends, a letter jumps and Enter picks", async () =>
        {
            await FreshAsync(session);
            const string focused = "() => document.activeElement.textContent.trim()";
            var walked = new List<string>();

            await page.ClickAsync("#more");
            foreach (var key in (string[])["ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "End", "Home", "PageUp", "ArrowUp", "ArrowUp", "ArrowUp", "d", "s"])
            {
                if (key is "s")
                {
                    // Letters typed within half a second are one prefix: "ds" is nobody's.
                    await page.WaitForTimeoutAsync(650);
                }

                await page.Keyboard.PressAsync(key);
                walked.Add(await page.EvaluateAsync<string>(focused));
            }

            await page.Keyboard.PressAsync("Enter");

            // Flux, key for key: over "Duplicate", no wrapping at either end, and Home, End and the page keys are not
            // menu keys. `d` passes the disabled row that starts with it.
            Assert.Equal(["Edit", "Share", "Delete", "Delete", "Delete", "Delete", "Delete", "Share", "Edit", "Edit", "Delete", "Share"], walked);
            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked share");
            await Expect(page.Locator("[data-testid='more'] [popover]")).ToBeHiddenAsync();
            Assert.Equal("more", await session.FocusAsync());
        });

        await session.StepAsync("a pointer gliding over every row and flyout and the arrow keys send the server nothing", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#options");
            await SeeAsync(page, " | MENU | ");
            // The toggle the page hears has gone and its answer has come: from here on the socket is watched.
            await page.WaitForTimeoutAsync(300);
            var (sentBefore, receivedBefore) = (Volatile.Read(ref sent), Volatile.Read(ref received));

            foreach (var row in (string[])["New post", "Sort by", "Filter", "Delete", "Filter", "Draft", "Published", "Sort by", "Name", "Date", "Popularity", "New post"])
            {
                await OverAsync(page, row);
            }

            await SeeAsync(page, "New post | MENU | ");
            foreach (var key in (string[])["ArrowDown", "ArrowDown", "ArrowRight", "ArrowDown", "ArrowLeft", "ArrowDown", "f", "ArrowUp"])
            {
                await page.Keyboard.PressAsync(key);
            }

            await SeeAsync(page, "Sort by | Sort by | ");
            await page.Mouse.MoveAsync(900, 650, new MouseMoveOptions { Steps = 4 });
            await page.WaitForTimeoutAsync(300);

            // Twelve rows entered, three flyouts opened and closed, eight keys: not one frame either way.
            Assert.Equal(0, Volatile.Read(ref sent) - sentBefore);
            Assert.Equal(0, Volatile.Read(ref received) - receivedBefore);
        });

        await session.StepAsync("what the pointer and the keys wrote survives a render the server sends meanwhile", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#options");
            await page.Keyboard.PressAsync("ArrowDown");
            await OverAsync(page, "Sort by");
            await OverAsync(page, "Date");
            await SeeAsync(page, "Date | New post | Sort by");

            // A press the page hears, on a row that keeps the menu open: it renders the menu again, words and all.
            await page.EvaluateAsync("() => document.getElementById('tick').click()");
            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 1");
            await page.EvaluateAsync("() => document.getElementById('tick').click()");
            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 2");

            // The lit row, the tab stop and the open flyout are the runtime's, and the render left them alone.
            Assert.Equal("Date | New post | Sort by", await page.EvaluateAsync<string>(State));
            Assert.Equal("0", await page.Locator("[data-testid='menu'] [role=menuitem]").First.GetAttributeAsync("tabindex"));
        });
    }

    [Fact]
    public async Task A_finger_taps_into_a_submenu_swipes_without_closing_a_menu_and_long_presses_a_context_menu_open()
    {
        await using var session = await HookSession.OpenAsync<MenuHookPage>(playwright, Phone, journey: nameof(UiMenuHookTests) + ".Phone");
        var page = session.Page;

        await session.StepAsync("a tap opens a submenu and a second tap leaves it open with its row dark", async () =>
        {
            // Flux UI's dropdown on a phone, 2026-10-27: the first tap lights the row and opens its flyout; the next
            // one leaves the flyout open and the row, which had focus already, dark.
            await session.HooksLoadedAsync();
            await TapAsync(page, page.Locator("#options"));
            await TapAsync(page, Row(page, "Sort by"));
            await SeeAsync(page, "Sort by | Sort by | Sort by");

            await TapAsync(page, Row(page, "Sort by"));

            await SeeAsync(page, " | Sort by | Sort by");
        });

        await session.StepAsync("a finger swiping the locked page or out of the open menu leaves it open and a tap outside closes it", async () =>
        {
            // Flux UI's popover page on a phone, 2026-11-04 (#1260): a swipe closes nothing, a tap outside closes it. The
            // finger is sent as touch events: where the page under an overlay cannot scroll, Chromium on Linux lifts such
            // a finger with a pointerup (no pointercancel), which the browser's light dismiss used to close the menu on.
            await FreshAsync(session);
            const string panel = "[data-testid='menu'] [popover]";
            var finger = await page.Context.NewCDPSessionAsync(page);
            await TapAsync(page, page.Locator("#options"));
            await Expect(page.Locator(panel)).ToBeVisibleAsync();
            var menu = (await page.Locator(panel).BoundingBoxAsync())!;

            await SwipeAsync(page, finger, (195, 790), (195, 640));
            var afterThePage = await session.ShownAsync(panel);
            await SwipeAsync(page, finger, (menu.X + (menu.Width / 2), menu.Y + (menu.Height / 2)), (menu.X + (menu.Width / 2), 800));
            var afterTheMenu = await session.ShownAsync(panel);
            await page.Touchscreen.TapAsync(195, 800);
            await page.WaitForFunctionAsync("p => !document.querySelector(p).matches(':popover-open')", panel, new() { Timeout = 5_000 });

            Assert.True(afterThePage);
            Assert.True(afterTheMenu);
            Assert.False(await session.ShownAsync(panel));
        });

        await session.StepAsync("a long press opens a context menu that stays open when the finger lifts", async () =>
        {
            // Flux UI's context menu on a phone, 2026-10-27: the browser's contextmenu comes with the finger still
            // down, and the menu is still open after the lift. The hooks load on demand: a press before they have is
            // heard by nobody (a slow runner got there first), so the fresh load waits for them.
            await FreshAsync(session);
            // What a phone sends for a long press, as it sends it: the contextmenu with the finger still down (a touch
            // pointer, no button), then the finger's lift. Sent as events, not a synthesized gesture: whether a desktop
            // browser turns a held touch into contextmenu at all is its platform's choice (macOS's does, Linux's not).
            await page.EvaluateAsync("""
                () => {
                    const area = document.getElementById('area');
                    const box = area.getBoundingClientRect();
                    const at = { bubbles: true, cancelable: true, clientX: box.left + box.width / 2, clientY: box.top + box.height / 2 };
                    area.dispatchEvent(new PointerEvent('contextmenu', { ...at, pointerType: 'touch', buttons: 0 }));
                    area.dispatchEvent(new PointerEvent('pointerup', { ...at, pointerType: 'touch' }));
                }
                """);
            await page.WaitForFunctionAsync("() => document.querySelector(\"[data-testid='context'] [popover]\").matches(':popover-open')", null, new() { Timeout = 5_000 });
            await page.WaitForTimeoutAsync(300);

            Assert.True(await session.ShownAsync("[data-testid='context'] [popover]"));
        });
    }

    // A fresh load, its hooks in, with the pointer back where a new page's is: where the last step left it could be
    // over a row of the menu the next one opens.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.Mouse.MoveAsync(0, 0);
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
    }

    private static ILocator Row(IPage page, string words) =>
        page.Locator("[data-testid='menu'] [role^=menuitem]").Filter(new LocatorFilterOptions { HasTextString = words }).First;

    // A real pointer onto the row's middle, in steps: a jump would enter nothing on the way.
    private static async Task OverAsync(IPage page, string words)
    {
        var box = (await Row(page, words).BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2), new MouseMoveOptions { Steps = 4 });
    }

    // A finger put down at `from`, drawn to `to` in steps and lifted, as touch events.
    private static async Task SwipeAsync(IPage page, ICDPSession finger, (double X, double Y) from, (double X, double Y) to)
    {
        await finger.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchStart", ["touchPoints"] = new[] { Point(from.X, from.Y) } });
        for (var step = 1; step <= 6; step++)
        {
            var at = (X: from.X + ((to.X - from.X) * step / 6), Y: from.Y + ((to.Y - from.Y) * step / 6));
            await finger.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchMove", ["touchPoints"] = new[] { Point(at.X, at.Y) } });
        }

        await finger.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });
        await page.WaitForTimeoutAsync(300);
    }

    private static Dictionary<string, object> Point(double x, double y) => new() { ["x"] = x, ["y"] = y };

    // A finger on the middle of the element.
    private static async Task TapAsync(IPage page, ILocator target)
    {
        var box = (await target.BoundingBoxAsync())!;
        await page.Touchscreen.TapAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    // The hook answers at once and the page's own cursor a round trip later: this is where they agree.
    private static async Task SeeAsync(IPage page, string expected)
    {
        try
        {
            await page.WaitForFunctionAsync("expected => (" + State + ")() === expected", expected, new PageWaitForFunctionOptions { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            // The assertion below says what the page showed instead.
        }

        // And still, once the socket has gone quiet.
        await page.WaitForTimeoutAsync(150);
        Assert.Equal(expected, await page.EvaluateAsync<string>(State));
    }
}

/// <summary>A dropdown with two submenus, a hover dropdown and a context menu, on a page a session drives.</summary>
public sealed partial class MenuHookPage : Component
{
    // The kit's own sheet: it is what keeps a flyout shut until its row is pointed at or opened.
    // The width says what these menus were measured at on a phone: at its own, 390, the old kit's flyout lies over the row that opened it.
    protected override Component? HeadAssets =>
        [Markup.Title["menu hooks"], Markup.Meta.Name("viewport").Content("width=980"), Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    private int _ticks;
    private string _picked = "nothing";

    protected override Component? Render() =>
    [
        Button.Id("before")["Before"],
        // Outside the menu, and pressed from script while the menu is open: a render the menu did not ask for.
        Button.Id("tick").OnClick(() => _ticks++)[$"Ticked {_ticks}"],
        Div.Data("testid", "menu")[
            Ui.Dropdown[
                Button.Id("options")["Options"],
                Ui.Menu[
                    Ui.MenuItem["New post"],
                    Ui.MenuSubmenu.Heading("Sort by")[Ui.MenuItem["Name"], Ui.MenuItem["Date"], Ui.MenuItem["Popularity"]],
                    Ui.MenuSubmenu.Heading("Filter")[Ui.MenuItem["Draft"], Ui.MenuItem["Published"]],
                    Ui.MenuItem.Danger["Delete"]
                ]
            ]
        ],
        P.Id("picked")[$"picked {_picked}"],
        Div.Data("testid", "more")[
            Ui.Dropdown[
                Button.Id("more")["More"],
                Ui.Menu[
                    Ui.MenuItem.OnClick(() => _picked = "edit")["Edit"],
                    Ui.MenuItem.Disabled(true)["Duplicate"],
                    Ui.MenuItem.OnClick(() => _picked = "share")["Share"],
                    Ui.MenuItem.Danger.OnClick(() => _picked = "delete")["Delete"]
                ]
            ]
        ],
        Div.Data("testid", "hover")[
            Ui.Dropdown.Hover()[Button.Id("hovered")["Hover"], Ui.Menu[Ui.MenuItem["One"], Ui.MenuItem["Two"]]]
        ],
        Div.Data("testid", "nav")[
            Ui.Dropdown[Button.Id("account")["Account"], Ui.Navmenu[Ui.NavmenuItem.Href("#profile")["Profile"]]]
        ],
        Div.Data("testid", "context")[
            Ui.Context[Div.Id("area").Style("width:200px;height:80px")["Right click"], Ui.Menu[Ui.MenuItem["Copy"], Ui.MenuItem["Paste"]]]
        ],
        Div.Style("height:2000px")
    ];
}
