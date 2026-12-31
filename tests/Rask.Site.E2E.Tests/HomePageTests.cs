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

    [Fact]
    public async Task The_keyboard_follows_the_steps_and_what_was_followed_stays_when_the_app_takes_the_page_over()
    {
        var page = await OpenAsync();
        try
        {
            await page.GotoAsync("/");

            await Step(page, "Add a todo", "field").FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator("#code-field")).ToHaveAttributeAsync("data-lit", "");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");

            await Expect(Step(page, "Add a todo", "create")).ToBeFocusedAsync();
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("html:not([data-rask-prerendered])")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("a.step[aria-current]")).ToHaveAttributeAsync("data-step", "create");
        }
        finally
        {
            await page.Context.CloseAsync();
        }
    }

    // What the app's first frame does to the page, at the moment of the test's choosing: the frame may come long after the page stops being
    // called prerendered (it waits for a stylesheet), and a light put back before it was wiped by it.
    [Fact]
    public async Task A_frame_that_wipes_the_light_gets_it_back_whenever_it_comes()
    {
        var page = await OpenAsync();
        try
        {
            await page.GotoAsync("/");
            await Expect(page.Locator("html:not([data-rask-prerendered])")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await Step(page, "Add a todo", "create").ClickAsync();
            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");

            await page.EvaluateAsync("""
                () => {
                    document.querySelector("[data-show]").removeAttribute("data-script");
                    document.querySelector("[data-lit]").removeAttribute("data-lit");
                    document.querySelector("a.step[aria-current]").removeAttribute("aria-current");
                }
                """);

            await Expect(page.Locator("#code-create")).ToHaveAttributeAsync("data-lit", "");
            await Expect(page.Locator("a.step[aria-current]")).ToHaveAttributeAsync("data-step", "create");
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
