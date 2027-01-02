using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     A reader on a slow phone presses the menu or the search as soon as he sees the bar, and the page is still being read: the menu and the search window come after the
///     bar in the page. The press is kept, and what it asked for is there when they arrive. Forced by hiding both from the page's lookups for the first second and a half.
/// </summary>
public sealed class EarlyPressTests(WasmExampleAppFixture app, PlaywrightFixture pw)
{
    private const string NotThereYet = """
        {
            const find = document.getElementById.bind(document);
            document.getElementById = id => (id === 'site-menu' || id === 'site-search') && performance.now() < 1500 ? null : find(id);
            // What the page's own arrival of them is: a node added to it.
            setTimeout(() => document.body.append(document.createComment('')), 1600);
        }
        """;

    [Fact]
    public async Task A_press_on_the_menu_button_before_the_menu_is_read_opens_it_when_it_is()
    {
        var (context, page) = await OpenAsync(new ViewportSize { Width = 390, Height = 844 });
        try
        {
            await page.Locator("[data-menu-toggle]").ClickAsync();

            await Expect(page.Locator("#site-menu")).ToBeVisibleAsync();
            await Expect(page.Locator("[data-menu-toggle]")).ToHaveAttributeAsync("aria-expanded", "true");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task A_press_on_the_search_before_its_window_is_read_opens_it_when_it_is()
    {
        var (context, page) = await OpenAsync(new ViewportSize { Width = 1280, Height = 800 });
        try
        {
            await page.Locator("[data-search]:visible").First.ClickAsync();

            await Expect(page.Locator("#site-search")).ToBeVisibleAsync();
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    private async Task<(IBrowserContext Context, IPage Page)> OpenAsync(ViewportSize size)
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ViewportSize = size });
        var page = await context.NewPageAsync();
        await page.AddInitScriptAsync(NotThereYet);
        await page.GotoAsync("/docs/forms/", new PageGotoOptions { WaitUntil = WaitUntilState.Commit });
        return (context, page);
    }
}
