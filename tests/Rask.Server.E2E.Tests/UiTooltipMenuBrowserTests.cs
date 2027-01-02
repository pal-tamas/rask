using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A menu's button that wears a tooltip, in a row of a list: focus comes back to it when the menu closes, and that focus is no keyboard
///     navigation, so the tooltip stays shut; a Tab onto the button shows it inside the viewport. Asserted on Rask.Ui's Tooltip around a
///     DropdownMenuTrigger; shadcn's docs have no tooltip-wrapped menu button to probe it on, so this one is held to Base UI's rule (a tooltip
///     opens on focus only for a focus that a keyboard moved) and not to a measured page.
/// </summary>
public sealed class UiTooltipMenuBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Shown = "() => [...document.querySelectorAll('[data-slot=tooltip-content]')].some(c => c.checkVisibility())";

    [Theory]
    [InlineData(1280)]
    [InlineData(390)]
    public async Task A_menu_the_mouse_opened_and_closed_hands_focus_back_to_its_button_without_its_tooltip_and_a_Tab_shows_it(int width)
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(UiTooltipMenuBrowserTests) + "." + width, new() { ViewportSize = new() { Width = width, Height = 800 } });
        var page = session.Page;
        await page.GotoAsync(app.BaseUrl + "/tooltip-menu");
        var trigger = page.Locator("#actions-1");

        foreach (var close in new[] { "pick", "outside", "escape" })
        {
            await session.StepAsync($"a {close} closes the menu and focus comes back without the tooltip", async () =>
            {
                await page.Locator("#before").FocusAsync();
                await page.Keyboard.PressAsync("Tab");
                await trigger.ClickAsync();
                await Expect(page.Locator("[role=menu]:visible")).ToBeVisibleAsync();
                await page.Locator("[role=menu]:visible [role=menuitem]").First.HoverAsync();
                switch (close)
                {
                    case "pick":
                        await page.Locator("[role=menu]:visible [role=menuitem]").First.ClickAsync();
                        break;
                    case "outside":
                        await page.Mouse.ClickAsync(width - 20, 700);
                        break;
                    default:
                        await page.Keyboard.PressAsync("Escape");
                        break;
                }

                await Expect(page.Locator("[role=menu]:visible")).ToHaveCountAsync(0);
                await Expect(trigger).ToBeFocusedAsync();
                Assert.False(await page.EvaluateAsync<bool>(Shown), "the tooltip showed as focus came back");
                await page.WaitForTimeoutAsync(400);
                Assert.False(await page.EvaluateAsync<bool>(Shown), "the tooltip appeared after a settle");
            });
        }

        await session.StepAsync("a Tab onto the button shows its tooltip inside the viewport", async () =>
        {
            await page.Locator("#before").FocusAsync();
            await page.Keyboard.PressAsync("Tab");
            await page.WaitForFunctionAsync(Shown);

            var box = await page.EvaluateAsync<double[]>("() => { const r = [...document.querySelectorAll('[data-slot=tooltip-content]')].find(c => c.checkVisibility()).getBoundingClientRect(); return [r.left, r.top, r.right, r.bottom, innerWidth, innerHeight]; }");
            Assert.True(box[0] >= 0 && box[1] >= 0 && box[2] <= box[4] && box[3] <= box[5], $"the tooltip runs off the viewport: {string.Join(",", box)}");
        });
    }
}
