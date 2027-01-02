using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Tests.Playwright;

namespace Rask.Server.E2E.Tests;

/// <summary>Rask.Ui's context menu in a browser, on the Sample's own example: a right click opens it and locks the page, and a long press on a phone keeps it open when the finger lifts.</summary>
/// <remarks>The dropdown menu's journeys (pointer, keys, flyouts, taps), held to shadcn's own menu, are in <c>UiMenuShadcnBrowserTests</c> with the menu's hook.</remarks>
public sealed class UiMenuBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_right_click_opens_a_context_menu_and_a_long_press_on_a_phone_keeps_it_open_when_the_finger_lifts()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(UiMenuBrowserTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        await page.GotoAsync(app.BaseUrl + "/view/context-menu-basic");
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

    private static Task Until(IPage page, string holds) => page.WaitForFunctionAsync($"() => Boolean({holds})");
}
