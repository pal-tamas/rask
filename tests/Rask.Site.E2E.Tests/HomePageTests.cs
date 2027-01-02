using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>The home page: a whole app as its two files, followed by hand, by keyboard and with no script at all.</summary>
public sealed class HomePageTests(WasmExampleAppFixture app, PlaywrightFixture pw)
{
    private async Task<IPage> OpenAsync(int width = 1280, int height = 800, bool script = true, ReducedMotion motion = ReducedMotion.NoPreference)
    {
        var context = await pw.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            BaseURL = app.BaseUrl,
            ViewportSize = new ViewportSize { Width = width, Height = height },
            JavaScriptEnabled = script,
            ReducedMotion = motion,
            // The worker, once it answers for the page, would fetch past the route that holds the runtime back.
            ServiceWorkers = ServiceWorkerPolicy.Block,
        });
        return await context.NewPageAsync();
    }

    private static ILocator Step(IPage page, string flow, string key) =>
        page.Locator("details", new PageLocatorOptions { HasText = flow }).Locator($"a.step[data-step={key}]");

    [Theory]
    [InlineData(390, 844)]
    [InlineData(820, 1000)]
    [InlineData(1280, 800)]
    public async Task A_step_lights_its_line_and_brings_its_file_forward(int width, int height)
    {
        var page = await OpenAsync(width, height);
        try
        {
            await page.GotoAsync("/");

            await Step(page, "Add a todo", "create").ClickAsync();

            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("#code-create")).ToBeInViewportAsync();
            await Expect(page.Locator(".says")).ToHaveTextAsync("The todo is made and stored.");
            await Expect(page.Locator("a.step[aria-current]")).ToHaveCountAsync(1);

            await page.Locator("summary", new PageLocatorOptions { HasText = "Delete it" }).ClickAsync();
            await Expect(page.Locator("#code-remove")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("#code-remove")).ToBeInViewportAsync();
            await Expect(page.Locator("details[open]")).ToHaveCountAsync(1);
            await Expect(page.Locator("[data-lit]")).ToHaveCountAsync(1);
            Assert.True(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= innerWidth"), "the page scrolls sideways");
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    // The docs' colours, on the sheet and on the light of the line that is followed.
    [Theory]
    [InlineData(ColorScheme.Light)]
    [InlineData(ColorScheme.Dark)]
    public async Task The_code_is_coloured_and_every_word_clears_AA_on_the_line_that_is_followed_too(ColorScheme scheme)
    {
        var page = await OpenAsync();
        try
        {
            await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = scheme, ReducedMotion = ReducedMotion.Reduce });
            await page.GotoAsync("/");
            await Step(page, "Add a todo", "create").ClickAsync();
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");

            var words = await page.EvaluateAsync<string[]>("""
                () => {
                    const ctx = Object.assign(document.createElement("canvas"), {width: 1, height: 1}).getContext("2d", {willReadFrequently: true});
                    // The colours laid over each other, as the browser composites them.
                    const lum = (...layers) => {
                        layers.forEach(c => { ctx.fillStyle = c; ctx.fillRect(0, 0, 1, 1); });
                        const [r, g, b] = [...ctx.getImageData(0, 0, 1, 1).data].map(v => (v /= 255) <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4);
                        return 0.2126 * r + 0.7152 * g + 0.0722 * b;
                    };
                    return [...document.querySelectorAll(".home .code-row, .home .code-row span")].map(word => {
                        const sheet = getComputedStyle(word.closest(".pane")).backgroundColor, lit = word.closest("[data-lit]");
                        const wash = lit ? [getComputedStyle(word.closest(".code").querySelector(".beam")).backgroundColor] : [];
                        const colour = getComputedStyle(word).color, [a, b] = [lum(sheet, ...wash), lum(sheet, ...wash, colour)].sort((x, y) => y - x);
                        return `${word.className} ${lit ? "lit" : "plain"} ${colour} ${((a + 0.05) / (b + 0.05)).toFixed(2)}`;
                    });
                }
                """);

            var seen = words.Distinct(StringComparer.Ordinal).ToList();
            Assert.True(seen.Count(static word => word.Contains(" lit ", StringComparison.Ordinal)) >= 3, string.Join(" | ", seen));
            Assert.True(seen.Select(static word => word.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count() >= 4, string.Join(" | ", seen));
            Assert.DoesNotContain(seen, static word => double.Parse(word.Split(' ')[^1], System.Globalization.CultureInfo.InvariantCulture) < 4.5);
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task The_keyboard_follows_the_steps_and_what_was_followed_stays_when_the_app_takes_the_page_over()
    {
        var page = await OpenAsync();
        var arrives = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            // The runtime comes when the steps have been followed, never before.
            await page.RouteAsync("**/_framework/**", async route =>
            {
                await arrives.Task;
                await route.ContinueAsync();
            });
            await page.GotoAsync("/");

            await Step(page, "Add a todo", "field").FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator("#code-field")).ToHaveAttributeAsync("data-lit", "");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");

            await Expect(Step(page, "Add a todo", "create")).ToBeFocusedAsync();
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator(".says")).ToHaveTextAsync("The todo is made and stored.");
            arrives.SetResult();
            await Expect(page.Locator("html:not([data-rask-prerendered])")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("a.step[aria-current]")).ToHaveAttributeAsync("data-step", "create");
            await Expect(page.Locator("html[data-rask-busy]")).ToHaveCountAsync(0);
            await Expect(page.Locator(".says")).ToHaveTextAsync("The todo is made and stored.");
            await Expect(page.Locator(".files")).ToHaveAttributeAsync("data-file", await page.Locator(".file:has(#code-create)").EvaluateAsync<string>("file => file.id.replace('file-', '')"));
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    // What the app's first frame does to the page, at the moment of the test's choosing: the frame may come long after the page stops being
    // called prerendered (it waits for a stylesheet), and a light put back before it was wiped by it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_was_followed_is_lit_again_whenever_a_frame_wipes_it(bool putsAnotherElementInItsPlace)
    {
        var page = await OpenAsync();
        try
        {
            await page.GotoAsync("/");
            await Expect(page.Locator("html:not([data-rask-prerendered])")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await Step(page, "Add a todo", "field").ClickAsync();
            // By the keyboard, which leaves the address at the step before.
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");

            await page.EvaluateAsync("""
                another => {
                    const home = document.querySelector("[data-show]");
                    home.removeAttribute("data-script");
                    home.querySelector("[data-lit]").removeAttribute("data-lit");
                    home.querySelector("a.step[aria-current]").removeAttribute("aria-current");
                    if (another) home.replaceWith(home.cloneNode(true));
                }
                """, putsAnotherElementInItsPlace);

            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("a.step[aria-current]")).ToHaveAttributeAsync("data-step", "create");
            await Expect(page.Locator(".says")).ToHaveTextAsync("The todo is made and stored.");
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task Without_a_script_a_step_is_a_link_and_the_browser_lights_its_line()
    {
        var page = await OpenAsync(390, 844, script: false);
        try
        {
            await page.GotoAsync("/");
            await Expect(page.Locator("#file-page")).ToBeVisibleAsync();
            await Expect(page.Locator("#file-todo")).ToBeHiddenAsync();

            await Step(page, "Add a todo", "create").ClickAsync();

            await Expect(page.Locator("#code-create")).ToBeInViewportAsync();
            await Expect(page.Locator("#code-create .tell")).ToHaveTextAsync("Makes the todo and stores it.");
            await Expect(page.Locator("#file-page")).ToBeHiddenAsync();
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    [Fact]
    public async Task Under_reduced_motion_the_light_does_not_glide()
    {
        var page = await OpenAsync(motion: ReducedMotion.Reduce);
        try
        {
            await page.GotoAsync("/");

            await Step(page, "Add a todo", "read").ClickAsync();

            await Expect(page.Locator("#code-read")).ToHaveAttributeAsync("data-lit", "");
            Assert.Equal("0s", await page.Locator("#file-page .beam").EvaluateAsync<string>("b => getComputedStyle(b).transitionDuration.split(',')[0]"));
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }
}
