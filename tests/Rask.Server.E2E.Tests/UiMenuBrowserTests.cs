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
        await journey.StepAsync("the pointer lights a row without moving focus and the first arrow lands on that row", async () =>
        {
            await OverAsync(page, "Invite users");
            await SeeAsync(page, "Invite users | menu | 2");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "Invite users | Invite users | 1");
            await page.Keyboard.PressAsync("ArrowDown");
            await SeeAsync(page, "New Team⌘+T | New Team⌘+T | 1");
        });

        await journey.StepAsync("a row the pointer lit goes dark when it leaves and the keyboard's row stays lit", async () =>
        {
            // The keyboard's row stays lit when the pointer goes.
            await page.Mouse.MoveAsync(1200, 800, new() { Steps = 4 });
            await SeeAsync(page, "New Team⌘+T | New Team⌘+T | 1");
            await OverAsync(page, "Team");
            await SeeAsync(page, "Team | New Team⌘+T | 1");
            // Only a row the pointer lit goes dark with it.
            await page.Mouse.MoveAsync(1200, 800, new() { Steps = 4 });
            await SeeAsync(page, " | New Team⌘+T | 1");
        });

        await journey.StepAsync("ArrowRight goes into a flyout with its row still lit, ArrowLeft comes out, Escape gives focus back", async () =>
        {
            await page.Keyboard.PressAsync("ArrowUp");
            await page.Keyboard.PressAsync("ArrowRight");
            await SeeAsync(page, "Invite users+Email | Email | 2");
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
    public async Task The_arrows_step_over_a_disabled_row_and_stop_at_the_ends_and_a_letter_jumps()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/dropdown-menu-basic", 1280);
        var page = journey.Page;
        await page.GetByRole(AriaRole.Button, new() { Name = "Open" }).ClickAsync();
        await Until(page, "[...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");

        await journey.StepAsync("down to the last enabled row and no further", async () =>
        {
            const string focused = "() => document.activeElement.textContent.trim()";
            var walked = new List<string>();
            foreach (var key in (string[])["ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowUp", "ArrowUp", "ArrowUp", "ArrowUp", "ArrowUp", "ArrowUp"])
            {
                await page.Keyboard.PressAsync(key);
                walked.Add(await page.EvaluateAsync<string>(focused));
            }

            Assert.Equal(["Profile", "Billing", "Settings", "GitHub", "Support", "Support", "GitHub", "Settings", "Billing", "Profile", "Profile", "Profile"], walked);
        });

        await journey.StepAsync("a letter jumps to a row that starts with it and Enter picks and closes", async () =>
        {
            await page.Keyboard.PressAsync("s");
            await Until(page, "document.activeElement.textContent.trim().toLowerCase().startsWith('s')");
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
