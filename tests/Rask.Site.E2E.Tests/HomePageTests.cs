using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The home page, an app of its own that joins the published site: what stands there before the app, the app itself, and the way to the docs.</summary>
public sealed partial class HomePageTests(WasmExampleAppFixture app, PlaywrightFixture pw)
{
    private const string Alive = "html:not([data-rask-prerendered])";

    private static LocatorAssertionsToHaveCountOptions Boot => new() { Timeout = 60_000 };

    private async Task<IPage> OpenAsync(BrowserNewContextOptions? options = null)
    {
        options ??= new BrowserNewContextOptions();
        options.BaseURL = app.BaseUrl;
        var page = await (await pw.Browser.NewContextAsync(options)).NewPageAsync();
        await SlowMachine.ApplyAsync(page);
        return page;
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task What_a_reader_does_lights_the_lines_that_did_it(int width, int height)
    {
        var page = await OpenAsync(new BrowserNewContextOptions { ViewportSize = new ViewportSize { Width = width, Height = height } });
        try
        {
            await page.GotoAsync("/");
            await Expect(page.Locator(Alive)).ToHaveCountAsync(1, Boot);
            await Expect(page.Locator("[data-app][inert]")).ToHaveCountAsync(0);

            // Too long: told under the field, and the light rests on the rule.
            var title = page.GetByLabel("Title");
            await title.FillAsync("Buy bread, butter, milk, tea and a big cake");
            await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Add", Exact = true }).ClickAsync();
            await Expect(page.Locator("[data-slot=field-error]")).ToHaveTextAsync("Enter at most 40 characters.");
            await Expect(page.Locator(".ln[data-k=rule]")).ToHaveAttributeAsync("data-lit", "");

            await title.FillAsync("Buy bread");
            await title.PressAsync("Enter");
            await Expect(page.Locator(".app li")).ToHaveCountAsync(3);
            await Expect(page.Locator(".app")).ToContainTextAsync("2 left");
            await Expect(page.Locator(".ln[data-k=create]")).ToHaveAttributeAsync("data-lit", "");

            await page.GetByLabel("Buy bread").CheckAsync();
            await Expect(page.Locator(".app")).ToContainTextAsync("1 left");
            await Expect(page.Locator(".ln[data-k=complete]")).ToHaveAttributeAsync("data-lit", "");

            await page.Locator(".app li").Last.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Delete", Exact = true }).ClickAsync();
            await Expect(page.Locator(".app li:not([inert])")).ToHaveCountAsync(2);
            await Expect(page.Locator(".ln[data-k=gone]")).ToHaveAttributeAsync("data-lit", "");
            Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"), "the page scrolls sideways");
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    /// <summary>The runtime's files are held back, so the page is the published one for as long as the test looks.</summary>
    [Fact]
    public async Task Before_the_app_is_there_the_page_reads_whole_says_so_and_explains_a_line()
    {
        var page = await OpenAsync();
        try
        {
            await page.RouteAsync("**/_framework/**", route => route.AbortAsync());
            await page.GotoAsync("/");

            await Expect(page.Locator("main h1")).ToContainTextAsync("Touch the app.");
            await Expect(page.Locator(".app li")).ToHaveCountAsync(2);
            await Expect(page.Locator(".saying")).ToContainTextAsync("The app is loading.");
            await Expect(page.Locator("[data-app]")).ToHaveAttributeAsync("inert", "");

            await page.Locator(".ln[data-k=read]").FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator(".ln[data-k=read]")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator(".saying")).ToContainTextAsync("Reads the todos again after every save.");

            await page.Locator("[data-appearance-toggle]").ClickAsync();
            await Expect(page.Locator("html")).ToHaveClassAsync(Dark());
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task Under_reduced_motion_nothing_slides()
    {
        var page = await OpenAsync(new BrowserNewContextOptions { ReducedMotion = ReducedMotion.Reduce });
        try
        {
            await page.GotoAsync("/");
            await Expect(page.Locator(Alive)).ToHaveCountAsync(1, Boot);
            await page.EvaluateAsync("() => { window.__moved = 0; const animate = Element.prototype.animate; Element.prototype.animate = function (...a) { window.__moved++; return animate.apply(this, a); }; }");

            await page.GetByLabel("Call grandma").CheckAsync();
            await page.Locator(".app li").First.GetByRole(AriaRole.Button).ClickAsync();
            await Expect(page.Locator(".app li")).ToHaveCountAsync(1);

            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__moved"));
            Assert.Equal("0s", await page.Locator(".beam").First.EvaluateAsync<string>("b => getComputedStyle(b).transitionDuration.split(',')[0]"));
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_docs_and_the_home_page_lead_to_each_other()
    {
        var page = await OpenAsync();
        try
        {
            await page.GotoAsync("/");
            await page.Locator("header a.docs-tab").ClickAsync();
            await Expect(page.Locator("main h1")).ToContainTextAsync("Guides");
            await Expect(page.Locator("body[data-rask-root='wasm']")).ToHaveCountAsync(1, Boot);

            await page.Locator("header a.app-brand").ClickAsync();
            await Expect(page.Locator("main h1")).ToContainTextAsync("Touch the app.");
            await Expect(page.Locator(Alive)).ToHaveCountAsync(1, Boot);
            await Expect(page.Locator(".app li")).ToHaveCountAsync(2);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    /// <summary>What a reader downloads, compressed as the publish compresses it (gzip, what the host sends). A number that grows is looked at, not raised.</summary>
    [Fact]
    public void The_home_page_stays_within_its_weight()
    {
        var root = app.PublishedWwwroot;
        var html = File.ReadAllText(Path.Combine(root, "index.html"));
        long Zipped(string file)
        {
            using var to = new MemoryStream();
            using (var zip = new System.IO.Compression.GZipStream(to, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                zip.Write(File.ReadAllBytes(Path.Combine(root, file)));
            }

            return to.Length;
        }

        var firstPaint = Zipped("index.html") + Zipped("css/home.css") + Zipped("home.js");
        var data = Directory.EnumerateFiles(Path.Combine(root, "_framework"), "Microsoft.EntityFrameworkCore.*.wasm").Count();

        Assert.True(firstPaint < 60_000, $"the page, its sheet and its script are {firstPaint:N0} bytes before the app is asked for");
        Assert.True(data > 0, "the home page's database is not in the bundle");
        Assert.DoesNotContain("Rask.Site.Home", File.ReadAllText(Path.Combine(root, "docs", "index.html")), StringComparison.Ordinal);
        Assert.Contains("rel=\"canonical\"", html, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"\bdark\b", RegexOptions.None, 1000)]
    private static partial Regex Dark();
}
