using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>Rask.Ui's dropdown and context menus in a browser, on the Sample's own examples: what the pointer and the keys do in a menu, and that none of it goes over the socket.</summary>
public sealed class UiMenuBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Lit rows (data-active), the focused row's words, and how many menus stand open.
    private const string State = """
        () => [
            [...document.querySelectorAll('[role^=menuitem][data-active]')].map(r => r.textContent.trim()).join('+'),
            document.activeElement.getAttribute('role')?.startsWith('menuitem') ? document.activeElement.textContent.trim() : document.activeElement.getAttribute('role') ?? document.activeElement.textContent.trim(),
            [...document.querySelectorAll('[role=menu]')].filter(m => m.checkVisibility()).length
        ].join(' | ')
        """;

    [Fact]
    public async Task A_dropdown_locks_the_page_and_the_pointer_and_the_arrows_share_one_lit_row_without_a_frame_sent()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/dropdown-menu-submenu", 1280);
        var page = journey.Page;
        var sent = 0;
        page.WebSocket += (_, socket) => socket.FrameSent += (_, _) => Interlocked.Increment(ref sent);
        await page.ReloadAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "Open" }).WaitForAsync();

        await journey.StepAsync("a press opens it and locks the page under it", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Open" }).ClickAsync();
            await Until(page, "document.querySelectorAll('[role=menu]').length > 0 && [...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");

            Assert.Equal("hidden|none", await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflow + '|' + getComputedStyle(document.documentElement).pointerEvents"));
        });

        var before = Volatile.Read(ref sent);
        // shadcn's own dropdown menu on ui.shadcn.com, probed with the same keys and pointer on 2027-01-02, is what each of these says.
        await journey.StepAsync("the pointer lights a row and puts focus on it, and the first arrow goes on to the next row", async () =>
        {
            await OverAsync(page, "Invite users");
            await SeeAsync(page, "Invite users | Invite users | 2");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "New Team⌘+T | New Team⌘+T | 1");
        });

        await journey.StepAsync("a row the pointer lit goes dark with the pointer and focus goes back to the menu, the keyboard's row stays lit", async () =>
        {
            await page.Mouse.MoveAsync(1200, 800, new() { Steps = 4 });
            await SeeAsync(page, "New Team⌘+T | New Team⌘+T | 1");
            await OverAsync(page, "Team");
            await SeeAsync(page, "Team | Team | 1");
            await page.Mouse.MoveAsync(1200, 800, new() { Steps = 4 });
            await SeeAsync(page, " | menu | 1");
        });

        await journey.StepAsync("from the button, ArrowDown opens it on its first row, ArrowRight goes into a flyout, ArrowLeft comes out and Escape gives focus back", async () =>
        {
            await page.Keyboard.PressAsync("Escape");
            await SeeAsync(page, " | Open | 0");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Team | Team | 1");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Invite users | Invite users | 1");
            await page.Keyboard.PressAsync("ArrowRight");
            await SeeAsync(page, "Email | Email | 2");
            await page.Keyboard.PressAsync("ArrowLeft");
            await SeeAsync(page, "Invite users | Invite users | 1");
            await page.Keyboard.PressAsync("Escape");

            await SeeAsync(page, " | Open | 0");
            Assert.Equal("visible|auto", await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflow + '|' + getComputedStyle(document.documentElement).pointerEvents"));
        });

        // Opening and closing is the page's own; what happened inside the open menu sent nothing.
        Assert.Equal(before, Volatile.Read(ref sent));
    }

    [Fact]
    public async Task The_arrows_go_round_the_rows_disabled_one_included_Home_and_End_go_to_the_ends_and_a_letter_goes_to_the_next_match()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/dropdown-menu-basic", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Open" }).FocusAsync();

        await journey.StepAsync("probed on shadcn's basic dropdown menu: round the rows and the keys that go to the ends", async () =>
        {
            const string focused = "() => document.activeElement.textContent.trim()";
            var walked = new List<string>();
            foreach (var key in (string[])["ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "End", "Home", "PageDown", "PageUp", "ArrowUp", "ArrowUp", "s"])
            {
                await page.Keyboard.PressAsync(key);
                await page.WaitForTimeoutAsync(250);
                walked.Add(await page.EvaluateAsync<string>(focused));
            }

            // The disabled "API" is reached like any row, the last row goes on to the first, and "s" from "Support" goes on to "Settings".
            Assert.Equal(["Profile", "Billing", "Settings", "GitHub", "Support", "API", "Profile", "API", "Profile", "Profile", "Profile", "API", "Support", "Settings"], walked);
        });

        await journey.StepAsync("Enter picks and closes and gives focus back", async () =>
        {
            await page.Keyboard.PressAsync("Enter");

            await Until(page, "![...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
            Assert.Equal("Open", await page.EvaluateAsync<string>("() => document.activeElement.textContent.trim()"));
        });
    }

    [Fact]
    public async Task A_right_click_opens_a_context_menu_and_a_long_press_on_a_phone_keeps_it_open_when_the_finger_lifts()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/context-menu-basic", 1280);
        var page = journey.Page;
        var area = page.Locator("[data-slot=context-menu-trigger]");

        await journey.StepAsync("a right click opens it and locks the page", async () =>
        {
            await area.ClickAsync(new() { Button = MouseButton.Right });
            await Until(page, "[...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");

            Assert.Equal("hidden|none", await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).overflow + '|' + getComputedStyle(document.documentElement).pointerEvents"));
            await page.Keyboard.PressAsync("Escape");
            await Until(page, "![...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
        });

        await journey.StepAsync("what a phone sends for a long press, the contextmenu with the finger still down and then the lift, leaves it open", async () =>
        {
            // Sent as events, not a synthesized gesture: whether a desktop browser turns a held touch into contextmenu is its platform's choice.
            await page.EvaluateAsync("""
                () => {
                    const area = document.querySelector('[data-slot=context-menu-trigger]');
                    const box = area.getBoundingClientRect();
                    const at = { bubbles: true, cancelable: true, clientX: box.left + box.width / 2, clientY: box.top + box.height / 2 };
                    area.dispatchEvent(new PointerEvent('contextmenu', { ...at, pointerType: 'touch', buttons: 0 }));
                    area.dispatchEvent(new PointerEvent('pointerup', { ...at, pointerType: 'touch' }));
                }
                """);
            await Until(page, "[...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
            await page.WaitForTimeoutAsync(300);

            Assert.True(await page.EvaluateAsync<bool>("() => [...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())"));
        });
    }

    [Fact]
    public async Task A_pointer_crossing_other_rows_on_its_way_from_a_submenu_row_to_its_flyout_keeps_the_flyout_open()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/dropdown-menu-submenu", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Open" }).ClickAsync();
        await Until(page, "[...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");

        await journey.StepAsync("from the row to the last row of its flyout in a straight line, the flyout stands and the pointer lights the row it reaches", async () =>
        {
            // Probed the same way on shadcn's own dropdown menu on ui.shadcn.com: its flyout stands and the row reached is lit.
            await OverAsync(page, "Invite users");
            await SeeAsync(page, "Invite users | Invite users | 2");
            var row = (await Row(page, "Invite users").BoundingBoxAsync())!;
            var target = (await Row(page, "Advanced...").BoundingBoxAsync())!;
            for (var step = 1; step <= 12; step++)
            {
                await page.Mouse.MoveAsync(
                    (float)(row.X + (row.Width / 2) + ((target.X + 8 - row.X - (row.Width / 2)) * step / 12)),
                    (float)(row.Y + (row.Height / 2) + ((target.Y + (target.Height / 2) - row.Y - (row.Height / 2)) * step / 12)));
                await page.WaitForTimeoutAsync(16);
            }

            await SeeAsync(page, "Advanced... | Advanced... | 2");
        });
    }

    [Fact]
    public async Task A_finger_taps_into_a_submenu_and_it_stays_open_a_swipe_closes_nothing_and_a_tap_outside_closes_it()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(UiMenuBrowserTests) + ".Phone",
            new() { ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true, IsMobile = true, Locale = "en-GB" });
        var page = journey.Page;
        await page.GotoAsync(app.BaseUrl + "/view/dropdown-menu-submenu");

        // Probed on shadcn's own dropdown menu with the same taps: the first tap on a submenu's row lights and focuses it and opens its flyout,
        // the second leaves all three as they are.
        await journey.StepAsync("a tap opens a submenu and a second tap leaves it open and its row lit", async () =>
        {
            await TapAsync(page, page.GetByRole(AriaRole.Button, new() { Name = "Open" }));
            await Until(page, "[...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
            await TapAsync(page, Row(page, "Invite users"));
            await SeeAsync(page, "Invite users | Invite users | 2");

            await TapAsync(page, Row(page, "Invite users"));

            await SeeAsync(page, "Invite users | Invite users | 2");
        });

        await journey.StepAsync("a finger swiping the locked page leaves the menu open and a tap outside closes it", async () =>
        {
            // The finger is sent as touch events: where the page under an overlay cannot scroll, Chromium lifts such a finger with a pointerup
            // (no pointercancel), which a light dismiss used to close a menu on.
            var finger = await page.Context.NewCDPSessionAsync(page);
            await SwipeAsync(page, finger, 195, 790, 640);
            Assert.True(await page.EvaluateAsync<bool>("() => [...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())"));

            await page.Touchscreen.TapAsync(195, 800);

            await Until(page, "![...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
        });
    }

    private static async Task TapAsync(IPage page, ILocator target)
    {
        var box = (await target.BoundingBoxAsync())!;
        await page.Touchscreen.TapAsync((float)(box.X + (box.Width / 2)), (float)(box.Y + (box.Height / 2)));
        await page.WaitForTimeoutAsync(300);
    }

    private static async Task SwipeAsync(IPage page, ICDPSession finger, double x, double from, double to)
    {
        await finger.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchStart", ["touchPoints"] = new[] { Point(x, from) } });
        for (var step = 1; step <= 6; step++)
        {
            await finger.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchMove", ["touchPoints"] = new[] { Point(x, from + ((to - from) * step / 6)) } });
        }

        await finger.SendAsync("Input.dispatchTouchEvent", new Dictionary<string, object> { ["type"] = "touchEnd", ["touchPoints"] = Array.Empty<object>() });
        await page.WaitForTimeoutAsync(400);
    }

    private static Dictionary<string, object> Point(double x, double y) => new() { ["x"] = x, ["y"] = y };

    private async Task<Journey> Open(SampleApp app, string path, int width)
    {
        var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(UiMenuBrowserTests), new() { ViewportSize = new() { Width = width, Height = 900 }, Locale = "en-GB" });
        await journey.Page.GotoAsync(app.BaseUrl + path);
        return journey;
    }

    private static Task Until(IPage page, string holds) => page.WaitForFunctionAsync($"() => Boolean({holds})");

    private static ILocator Row(IPage page, string words) =>
        page.Locator("[role^=menuitem]").Filter(new() { HasTextString = words }).First;

    // A real pointer onto the row's middle, in steps: a jump would enter nothing on the way.
    private static async Task OverAsync(IPage page, string words)
    {
        var box = (await Row(page, words).BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2), new() { Steps = 4 });
    }

    private static async Task SeeAsync(IPage page, string expected)
    {
        try
        {
            await page.WaitForFunctionAsync("expected => (" + State + ")() === expected", expected, new() { Timeout = 5_000 });
        }
        catch (TimeoutException)
        {
            // The assertion below says what the page showed instead.
        }

        await page.WaitForTimeoutAsync(150);
        Assert.Equal(expected, await page.EvaluateAsync<string>(State));
    }
}
