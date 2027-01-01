using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The pages that never start the app: the home page and every guide with nothing live in it. They fetch no runtime, and what is the browser's works on them:
///     links, the sidebar's filter, the theme, the copy buttons, Back and Forward, to a page that starts the app and from it.
/// </summary>
public sealed class StillPagesTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string OnShow = "() => [...document.querySelectorAll('.side-nav a.side-nav-link')].filter(e => e.checkVisibility()).map(e => e.textContent.trim())";

    private readonly List<string> _runtime = [];

    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    private ILocator Heading => Page.Locator("main h1");

    private Task<bool> IsStill() => Page.EvaluateAsync<bool>("() => document.documentElement.hasAttribute('data-rask-still')");

    private async Task OpenAsync(string address)
    {
        Page.Request += (_, request) =>
        {
            if (request.Url.Contains("/_framework/", StringComparison.Ordinal))
            {
                lock (_runtime)
                {
                    _runtime.Add(request.Url);
                }
            }
        };
        await Page.GotoAsync(address);
        await WaitForInteractiveAsync();
    }

    private void NoRuntimeWasAskedFor()
    {
        lock (_runtime)
        {
            Assert.Empty(_runtime);
        }
    }

    [Theory]
    [InlineData("/", 1280, 800)]
    [InlineData("/", 390, 844)]
    [InlineData("/ui/cards/", 1280, 800)]
    [InlineData("/docs/", 1280, 800)]
    [InlineData("/docs/guides/getting-started/", 1280, 800)]
    [InlineData("/docs/guides/getting-started/", 390, 844)]
    [InlineData("/ui/components/tooltip/", 1280, 800)]
    public Task A_still_page_asks_for_no_runtime_however_long_it_is_read(string address, int width, int height) => RunAsync(async () =>
    {
        await Page.SetViewportSizeAsync(width, height);
        await OpenAsync(address);

        await Page.Mouse.WheelAsync(0, 600);
        await Page.Keyboard.PressAsync("Tab");
        await Page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.True(await IsStill());
        await Expect(Page.Locator("link[rel='manifest'][href^='data:application/manifest+json,']")).ToHaveCountAsync(1);
        NoRuntimeWasAskedFor();
    });

    [Fact]
    public Task The_filter_the_theme_and_a_link_to_a_section_work_without_the_app() => RunAsync(async () =>
    {
        await OpenAsync($"{Docs}/guides/ui-kit/");

        await StepAsync("the filter leaves the entries that match, and emptied it has them all again", async () =>
        {
            var filter = Page.Locator(".side-nav .side-nav-search input");
            var all = await Page.EvaluateAsync<string[]>(OnShow);

            await filter.FillAsync("LONG li");
            Assert.Equal(["Long lists"], await Page.EvaluateAsync<string[]>(OnShow));
            await filter.FillAsync("no guide is called this");
            await Expect(Page.Locator(".side-nav .side-nav-empty")).ToBeVisibleAsync();
            await filter.FillAsync("");

            await Expect(Page.Locator(".side-nav .side-nav-empty")).ToBeHiddenAsync();
            Assert.Equal(all, await Page.EvaluateAsync<string[]>(OnShow));
        });

        await StepAsync("the theme turns by its button and by its key", async () =>
        {
            var dark = await Page.EvaluateAsync<bool>("() => window.Rask.dark");
            await Page.Locator("[data-appearance-toggle]:visible").First.ClickAsync();
            Assert.Equal(!dark, await Page.EvaluateAsync<bool>("() => window.Rask.dark"));
            await Page.Locator("body").PressAsync("d");
            Assert.Equal(dark, await Page.EvaluateAsync<bool>("() => window.Rask.dark"));
        });

        await StepAsync("a link to a section stays on the page, and Back leaves the section", async () =>
        {
            var link = Page.Locator(".markdown-body p a[href^='#']").First;
            var section = await link.GetAttributeAsync("href");
            await link.ClickAsync();

            Assert.EndsWith("/guides/ui-kit/" + section, Page.Url, StringComparison.Ordinal);
            await Expect(Page.Locator(section!)).ToBeInViewportAsync();
            await Page.GoBackAsync();
            Assert.EndsWith("/guides/ui-kit/", Page.Url, StringComparison.Ordinal);
        });

        NoRuntimeWasAskedFor();
    });

    [Fact]
    public Task A_copy_button_copies_without_the_app() => RunAsync(async () =>
    {
        await Page.Context.GrantPermissionsAsync(["clipboard-read", "clipboard-write"]);
        await OpenAsync($"{UiTab}/timeline/");

        await Page.Locator("[data-rask-copy]:visible").First.ClickAsync();
        await Page.WaitForFunctionAsync("async () => (await navigator.clipboard.readText()).includes('namespace ')");

        NoRuntimeWasAskedFor();
    });

    [Fact]
    public Task Back_and_Forward_go_between_a_still_page_and_one_that_starts_the_app() => RunAsync(async () =>
    {
        await OpenAsync($"{Docs}/guides/getting-started/");
        var still = await Heading.TextContentAsync();

        await Page.Locator($".side-nav a.side-nav-link[href=\"{Docs}/guides/routing/\"]").ClickAsync();
        await Expect(Heading).ToHaveTextAsync("Routing");
        await WaitForInteractiveAsync();
        await Page.Locator("#nav-set-page1").ClickAsync();
        await Expect(Page.Locator("#nav-query")).ToContainTextAsync("page=1");
        Assert.False(await IsStill());

        await Page.GoBackAsync();
        await Expect(Heading).ToHaveTextAsync(still!);
        Assert.True(await IsStill());

        await Page.GoForwardAsync();
        await Expect(Heading).ToHaveTextAsync("Routing");
        await WaitForInteractiveAsync();
        await Page.Locator("#nav-set-page2").ClickAsync();
        await Expect(Page.Locator("#nav-query")).ToContainTextAsync("page=2");
    });
}
