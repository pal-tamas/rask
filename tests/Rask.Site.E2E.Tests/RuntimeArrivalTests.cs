using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     A page is read at once and the runtime loads behind it. What a reader does in the meantime (the menu, the search, the theme, View Code, Copy Page) works without
///     the runtime, and is not closed, moved or taken out of focus when it arrives.
/// </summary>
public sealed class RuntimeArrivalTests(WasmExampleAppFixture app, PlaywrightFixture pw)
{
    // What the first journey asserts after the runtime has come.
    private const string Reading = """
        () => [
            document.getElementById('site-search').open,
            document.querySelector('#site-search input').value,
            document.activeElement === document.querySelector('#site-search input'),
            document.documentElement.classList.contains('dark'),
            document.querySelector('details').open,
            Math.round(window.scrollY)
        ].join(' ')
        """;

    [Fact]
    public async Task The_search_View_Code_the_theme_and_Copy_Page_work_before_the_runtime_and_stay_as_they_are_when_it_arrives()
    {
        var (context, page, release) = await OpenHeldAsync(new ViewportSize { Width = 1280, Height = 800 }, "/docs/components/dialog/");
        try
        {
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);

            await page.Locator("details > summary").First.ClickAsync();
            Assert.True(await page.Locator("details").First.EvaluateAsync<bool>("d => d.open"));
            await page.Locator("[data-appearance-toggle]").ClickAsync();
            var dark = await page.EvaluateAsync<bool>("document.documentElement.classList.contains('dark')");
            await page.Locator("[data-copy-page]").ClickAsync();
            await Expect(page.Locator("[data-copy-page]")).ToHaveAttributeAsync("data-copied", "");
            await page.Mouse.WheelAsync(0, 500);
            await Settled.ScrolledToAsync(page, 500);
            var scrolled = await page.EvaluateAsync<double>("window.scrollY");
            await page.Keyboard.PressAsync("Control+k");
            await page.Keyboard.TypeAsync("but");
            await Expect(page.Locator("#site-search [data-results] a").First).ToBeVisibleAsync();
            var found = await page.Locator("#site-search [data-results] a").AllInnerTextsAsync();

            release();
            await Expect(page.Locator("body[data-rask-root='wasm']")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 90_000 });
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0);
            // Nothing moves any more: the reading the assertions make is the same two frames apart.
            await Settled.ReadingAsync(page, Reading);

            Assert.True(await page.EvaluateAsync<bool>("document.getElementById('site-search').open"), "the search closed when the runtime arrived");
            Assert.Equal("but", await page.Locator("#site-search input").InputValueAsync());
            Assert.Equal(found, await page.Locator("#site-search [data-results] a").AllInnerTextsAsync());
            Assert.True(await page.EvaluateAsync<bool>("document.activeElement === document.querySelector('#site-search input')"), "the search lost its focus");
            Assert.Equal(dark, await page.EvaluateAsync<bool>("document.documentElement.classList.contains('dark')"));
            Assert.True(await page.Locator("details").First.EvaluateAsync<bool>("d => d.open"), "View Code closed when the runtime arrived");
            Assert.InRange(await page.EvaluateAsync<double>("window.scrollY"), scrolled - 2, scrolled + 2);
        }
        finally
        {
            release();
            await context.CloseAsync();
        }
    }

    // Opened before any script of Rask's is there too: what opens it is in the page, and a quick hand is before them.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_phones_menu_is_open_and_where_it_was_scrolled_when_the_runtime_arrives(bool isBeforeTheScripts)
    {
        var (context, page, release) = await OpenHeldAsync(new ViewportSize { Width = 390, Height = 844 }, "/docs/forms/", isBeforeTheScripts);
        try
        {
            if (!isBeforeTheScripts)
            {
                await page.WaitForFunctionAsync("() => window.__raskHost !== undefined");
            }

            await page.Locator("[data-menu-toggle]").ClickAsync();
            var menu = page.Locator("#site-menu");
            await Expect(menu).ToBeVisibleAsync();
            await menu.EvaluateAsync("m => { m.scrollTop = m.scrollTop + 300; }");
            var scrolled = await menu.EvaluateAsync<double>("m => m.scrollTop");

            release();
            await Expect(page.Locator("body[data-rask-root='wasm']")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 90_000 });
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0);
            await Settled.ReadingAsync(page, "() => document.getElementById('site-menu').scrollTop + ' ' + (document.activeElement === document.querySelector('[data-menu-toggle]'))");

            await Expect(menu).ToBeVisibleAsync();
            Assert.InRange(await menu.EvaluateAsync<double>("m => m.scrollTop"), scrolled - 2, scrolled + 2);
            Assert.True(await page.EvaluateAsync<bool>("document.activeElement === document.querySelector('[data-menu-toggle]')"), "the menu button lost its focus");
        }
        finally
        {
            release();
            await context.CloseAsync();
        }
    }

    // The page's script is there and .NET is not, for as long as a slow phone takes to fetch it: every address is a published page, and the browser goes there by itself.
    [Theory]
    [InlineData(1280, "nav[aria-label='Pages before and after'] a[href]", "in the page")]
    [InlineData(1280, "#site-menu a[href='/docs/routing/']", "in the menu")]
    [InlineData(390, "#site-menu a[href='/docs/routing/']", "in the phone's menu")]
    public async Task A_link_pressed_before_the_runtime_leads_to_its_page(int width, string link, string where)
    {
        var (context, page, release) = await OpenHeldAsync(new ViewportSize { Width = width, Height = 844 }, "/docs/forms/");
        try
        {
            await page.WaitForFunctionAsync("() => window.__raskHost !== undefined");
            if (width < 700)
            {
                await page.Locator("[data-menu-toggle]").ClickAsync();
            }

            var to = page.Locator(link).Last;
            var address = (await to.GetAttributeAsync("href"))!;
            await to.ClickAsync();

            await Expect(page).ToHaveURLAsync(new Regex(Regex.Escape(address) + "$"));
            await Expect(page.Locator("h1")).Not.ToHaveTextAsync("Forms");
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);
            Assert.True(await page.Locator("main h1").IsVisibleAsync(), $"the page behind the link {where} shows nothing");
        }
        finally
        {
            release();
            await context.CloseAsync();
        }
    }

    // The entry he goes back to was written by the app before the page was loaded again, so the browser only tells of the move and loads nothing.
    [Fact]
    public async Task Back_pressed_before_the_runtime_shows_the_page_of_its_address()
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ServiceWorkers = ServiceWorkerPolicy.Block });
        var page = await context.NewPageAsync();
        var gate = new TaskCompletionSource();
        try
        {
            await page.GotoAsync("/docs/forms/");
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 90_000 });
            await page.Locator("#site-menu a[href='/docs/routing/']").ClickAsync();
            await Expect(page.Locator("h1")).ToHaveTextAsync("Routing");
            await page.RouteAsync("**/_framework/**", async route =>
            {
                await gate.Task;
                await route.ContinueAsync();
            });
            await page.ReloadAsync(new PageReloadOptions { WaitUntil = WaitUntilState.Commit });
            await page.WaitForFunctionAsync("() => window.__raskHost !== undefined");

            await page.EvaluateAsync("() => history.back()");

            await Expect(page).ToHaveURLAsync(new Regex("/docs/forms/$"));
            await Expect(page.Locator("h1")).ToHaveTextAsync("Forms");
            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(1);
        }
        finally
        {
            gate.TrySetResult();
            await context.CloseAsync();
        }
    }

    // As a theme does, in the head and before the first paint. Written into the page on its way here, before the first script it has of its own.
    [Fact]
    public async Task What_a_script_in_the_head_writes_on_the_page_is_there_after_the_runtime_arrives()
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ServiceWorkers = ServiceWorkerPolicy.Block });
        var page = await context.NewPageAsync();
        try
        {
            await page.RouteAsync("**/docs/forms/", async route =>
            {
                var html = await (await route.FetchAsync()).TextAsync();
                var own = html.IndexOf("<script", html.IndexOf("__raskWritten={", StringComparison.Ordinal), StringComparison.Ordinal);
                await route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html", Body = html.Insert(own, "<script>document.documentElement.setAttribute('data-theme','night')</script>") });
            });
            await page.GotoAsync("/docs/forms/");

            await Expect(page.Locator("html[data-rask-prerendered]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 90_000 });
            await Expect(page.Locator("html[data-rask-busy]")).ToHaveCountAsync(0);

            await Expect(page.Locator("html")).ToHaveAttributeAsync("data-theme", "night");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    [Fact]
    public async Task After_a_move_from_page_to_page_the_menu_shows_the_new_page()
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ViewportSize = new ViewportSize { Width = 1280, Height = 800 } });
        var page = await context.NewPageAsync();
        try
        {
            await page.GotoAsync("/docs/forms/");
            await Expect(page.Locator("body[data-rask-root='wasm']")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 90_000 });
            await page.Locator("#site-menu a[href=\"/docs/components/\"], #site-menu a[href=\"/docs/components/dialog/\"]").First.ScrollIntoViewIfNeededAsync();
            await page.Locator("#site-menu a[href=\"/docs/components/dialog/\"]").ClickAsync();
            await Expect(page).ToHaveURLAsync(new Regex("/docs/components/dialog/?$"));
            await Expect(page.Locator("#site-menu a[aria-current='page']")).ToHaveAttributeAsync("href", "/docs/components/dialog/");
            Assert.True(await page.EvaluateAsync<bool>("(() => { const a = document.querySelector('#site-menu a[aria-current=page]').getBoundingClientRect(), m = document.getElementById('site-menu').getBoundingClientRect(); return a.top >= m.top && a.bottom <= m.bottom; })()"),
                "the current page is not in view in the menu");
        }
        finally
        {
            await context.CloseAsync();
        }
    }

    // The page with the runtime's files held back until <c>release</c>: what is on screen is what the prerender wrote.
    private async Task<(IBrowserContext Context, IPage Page, Action Release)> OpenHeldAsync(ViewportSize size, string path, bool areScriptsHeld = false)
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions { BaseURL = app.BaseUrl, ViewportSize = size, ServiceWorkers = ServiceWorkerPolicy.Block });
        await context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        var page = await context.NewPageAsync();
        var gate = new TaskCompletionSource();
        await page.RouteAsync("**/_framework/**", async route =>
        {
            await gate.Task;
            await route.ContinueAsync();
        });
        if (areScriptsHeld)
        {
            await page.RouteAsync(new Regex("/(main|rask-hooks)[^/]*[.]js"), async route =>
            {
                await gate.Task;
                await route.ContinueAsync();
            });
        }

        await page.GotoAsync(path, new PageGotoOptions { WaitUntil = WaitUntilState.Commit });
        return (context, page, () => gate.TrySetResult());
    }
}
