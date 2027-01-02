using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every row of a list has a menu of forty-three actions in three groups, taller than a phone. shadcn's own dropdown menu (probed on
///     ui.shadcn.com at 390 x 664, its demo opened with the trigger at the top, the middle and the bottom of the viewport) holds its content to
///     the room there is (its max-height was 567, 319 and 406 px) and scrolls inside it (overflow-y auto), and the arrow keys keep the focused row in
///     the menu's box.
/// </summary>
public sealed class UiTallMenuBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Read = """
        () => {
            const menu = [...document.querySelectorAll('[role=menu]')].find(m => m.checkVisibility());
            const box = menu.getBoundingClientRect();
            return JSON.stringify({ top: box.top, bottom: box.bottom, height: box.height, scrollable: menu.scrollHeight > menu.clientHeight, overflowY: getComputedStyle(menu).overflowY, scrollTop: menu.scrollTop, firstInside: (() => { const row = menu.querySelector('[role^=menuitem]').getBoundingClientRect(); return row.top >= box.top - 1 && row.bottom <= box.bottom + 1; })() });
        }
        """;

    private const string Inside = """
        () => {
            const menu = [...document.querySelectorAll('[role=menu]')].find(m => m.checkVisibility());
            const box = menu.getBoundingClientRect();
            const row = document.activeElement.getBoundingClientRect();
            return row.top >= box.top - 1 && row.bottom <= box.bottom + 1;
        }
        """;

    [Theory]
    [InlineData("top", 40)]
    [InlineData("middle", 330)]
    [InlineData("bottom", 620)]
    public async Task A_menu_taller_than_the_room_is_held_to_the_room_scrolls_inside_and_keeps_the_focused_row_in_sight(string where, int at)
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(UiTallMenuBrowserTests) + "." + where, new() { ViewportSize = new() { Width = 390, Height = 664 }, HasTouch = true, IsMobile = true });
        var page = session.Page;
        await page.GotoAsync(app.BaseUrl + "/tall-menus");
        var trigger = page.Locator("#menu-12");

        await session.StepAsync($"opened with its trigger at {where} of the viewport", async () =>
        {
            await trigger.EvaluateAsync("(el, at) => window.scrollBy(0, el.getBoundingClientRect().top - at)", at);
            await page.WaitForTimeoutAsync(300);
            await trigger.ClickAsync();
            await page.WaitForFunctionAsync("() => [...document.querySelectorAll('[role=menu]')].some(m => m.checkVisibility())");
            await page.WaitForTimeoutAsync(400);

            var box = System.Text.Json.JsonDocument.Parse(await page.EvaluateAsync<string>(Read)).RootElement;
            Assert.True(box.GetProperty("top").GetDouble() >= 0, "the menu starts above the viewport: " + box);
            Assert.True(box.GetProperty("bottom").GetDouble() <= 664, "the menu ends below the viewport: " + box);
            Assert.True(box.GetProperty("scrollable").GetBoolean(), "the menu does not scroll inside: " + box);
            Assert.Equal("auto", box.GetProperty("overflowY").GetString());
            // A menu that opens scrolled hides its first row.
            Assert.Equal(0, box.GetProperty("scrollTop").GetDouble());
            Assert.True(box.GetProperty("firstInside").GetBoolean(), "the first row is not in the menu's box as it opens: " + box);
        });

        await session.StepAsync("every row the arrow keys reach is in the menu's box", async () =>
        {
            await page.Keyboard.PressAsync("ArrowDown");
            for (var row = 0; row < 43; row++)
            {
                Assert.True(await page.EvaluateAsync<bool>(Inside), $"row {row} is out of the menu's box");
                await page.Keyboard.PressAsync("ArrowDown");
                await page.WaitForTimeoutAsync(60);
            }
        });
    }
}
