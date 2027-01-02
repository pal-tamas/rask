using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A list whose every row has a menu, and a page that renders by itself: a render the server sends while a menu is open leaves the menu
///     standing with the row the pointer lit, and a press on one of its rows reaches the row the menu is of, also when a row above it has been
///     deleted meanwhile.
/// </summary>
public sealed class UiMenuRenderBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Lit = "() => [...document.querySelectorAll('[role^=menuitem][data-active]')].map(r => r.textContent.trim()).join('+')";
    private const string Open = "() => [...document.querySelectorAll('[role=menu]')].filter(m => m.checkVisibility()).length";

    [Fact]
    public async Task A_render_the_server_sends_while_a_menu_is_open_leaves_it_and_its_lit_row_and_a_press_reaches_the_row_it_is_of()
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(UiMenuRenderBrowserTests), new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = session.Page;
        await page.GotoAsync(app.BaseUrl + "/menu-rows");

        await session.StepAsync("a render meanwhile leaves the menu open and the row the pointer lit lit", async () =>
        {
            await page.ClickAsync("#menu-Gamma");
            await page.Locator("[role=menu]:visible").GetByText("Rename").HoverAsync();
            await page.WaitForFunctionAsync($"() => ({Lit})() === 'Rename'");

            // A press the page hears, from script so that the pointer stays where it is: it renders the whole list again.
            await page.EvaluateAsync("() => document.getElementById('tick').click()");
            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 1");
            await page.EvaluateAsync("() => document.getElementById('tick').click()");
            await Expect(page.Locator("#tick")).ToHaveTextAsync("Ticked 2");

            Assert.Equal(1, await page.EvaluateAsync<int>(Open));
            Assert.Equal("Rename", await page.EvaluateAsync<string>(Lit));
        });

        await session.StepAsync("the row above it deleted meanwhile, a press still reaches the row the menu shows", async () =>
        {
            await page.EvaluateAsync("() => document.getElementById('drop').click()");
            await Expect(page.Locator("#drop")).ToHaveTextAsync("Dropped 1");

            Assert.Equal(1, await page.EvaluateAsync<int>(Open));
            await page.Locator("[role=menu]:visible").GetByText("Rename").ClickAsync();

            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked rename Gamma");
        });
    }
}
