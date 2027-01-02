using Microsoft.Playwright;
using Rask.DevTools.E2E.Tests.Apps;
using Rask.DevTools.E2E.Tests.Infrastructure;

namespace Rask.DevTools.E2E.Tests;

/// <summary>
///     The tools stand inside other people's pages: whatever a page says of every element and of shadcn's own variables, the pill, the bar and the panel
///     look as they do anywhere, and the page looks as it did without them.
/// </summary>
[Collection(DevToolsHostCollection.Name)]
public sealed class PanelStylesTests(PlaywrightFixture playwright)
{
    private const string Loud =
        """
        :root { --primary: lime; --primary-foreground: lime; --background: lime; --muted: lime; --border: lime; --color-zinc-800: lime; --radius: 40px; }
        * { letter-spacing: 9px; text-transform: uppercase; font-family: cursive !important; color: lime !important; }
        button, div { background: lime !important; border-radius: 40px !important; padding: 40px !important; }
        """;

    // What is drawn of an element and everything in it, in numbers and colours.
    private const string Look =
        """
        root => [root, ...root.querySelectorAll('*')].map(e => {
            const s = getComputedStyle(e), b = e.getBoundingClientRect();
            return [e.tagName, s.color, s.backgroundColor, s.borderRadius, s.padding, s.fontFamily, s.fontSize, s.letterSpacing, s.textTransform, s.colorScheme,
                    Math.round(b.width), Math.round(b.height)].join(' ');
        }).join('\n')
        """;

    [Fact]
    public async Task A_loud_page_leaves_the_tools_as_they_are()
    {
        await using var host = await DevToolsServerHost.StartAsync<BoardApp>();
        await using var journey = await Journey.StartAsync(playwright.Browser, "devtools", nameof(A_loud_page_leaves_the_tools_as_they_are));
        var tools = await DevToolsPage.OpenAsync(journey.Page, host.BaseUrl + "/");
        await tools.OpenPanelAsync();
        var (pill, drawer, tabs) = await LooksAsync(tools);

        await tools.Page.AddStyleTagAsync(new() { Content = Loud });

        // That the page took it, or nothing below would say anything.
        Assert.Equal("rgb(0, 255, 0)", await tools.Page.Locator("#add-task").EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor"));
        Assert.Equal((pill, drawer, tabs), await LooksAsync(tools));
    }

    [Fact]
    public async Task The_page_is_drawn_as_it_was_before_the_panel_opened()
    {
        await using var host = await DevToolsServerHost.StartAsync<BoardApp>();
        await using var journey = await Journey.StartAsync(playwright.Browser, "devtools", nameof(The_page_is_drawn_as_it_was_before_the_panel_opened));
        var tools = await DevToolsPage.OpenAsync(journey.Page, host.BaseUrl + "/");
        var (page, sheets) = await PageAsync(tools.Page);

        await tools.OpenPanelAsync();

        Assert.Equal((page, sheets), await PageAsync(tools.Page));
    }

    private static async Task<(string Pill, string Drawer, string Tabs)> LooksAsync(DevToolsPage tools) =>
        (await tools.Pill.EvaluateAsync<string>(Look), await tools.Drawer.EvaluateAsync<string>(Look),
            await tools.Panel.Locator("[role=tablist]").EvaluateAsync<string>(Look));

    private static async Task<(string Page, int Sheets)> PageAsync(IPage page) =>
        (await page.Locator("body").EvaluateAsync<string>(Look), await page.EvaluateAsync<int>("() => document.styleSheets.length"));
}
