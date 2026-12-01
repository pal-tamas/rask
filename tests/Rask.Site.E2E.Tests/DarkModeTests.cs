using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     Dark mode on the published site, the way Flux does it: a <c>dark</c> class on <c>&lt;html&gt;</c>,
///     flipped by the moon in the top bar, remembered, and following the operating system until then.
/// </summary>
/// <remarks>
///     None of this is reachable from a unit test: whether the page IS dark is a question about the
///     cascade, a media query and <c>localStorage</c>, three things only a browser has. Two journeys, one per
///     operating-system preference: the preference a page first loads under is its context's.
/// </remarks>
public sealed partial class DarkModeTests
{
    private const string Moon = "header button[data-appearance-toggle]";

    private readonly WasmExampleAppFixture _app;
    private readonly PlaywrightFixture _pw;

    public DarkModeTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    {
        _app = app;
        _pw = pw;
    }

    [Fact]
    public async Task On_a_light_machine_the_page_starts_light_and_the_moon_the_d_key_and_system_turn_it()
    {
        await using var journey = await StartAsync(nameof(On_a_light_machine_the_page_starts_light_and_the_moon_the_d_key_and_system_turn_it), ColorScheme.Light);
        var page = journey.Page;
        await page.GotoAsync("/index.html");
        await Expect(page.Locator("h1")).ToContainTextAsync("The whole stack");

        await journey.StepAsync("with nothing stored the light operating system decides, and the text clears AA on its ground", () =>
            AssertTheMachineDecidesAsync(page, dark: false));

        await journey.StepAsync("the landing page's bar carries one moon of forty pixels named by its tooltip", () =>
            AssertTheMoonAsync(page));

        await journey.StepAsync("the moon flips the page dark and the choice is stored", async () =>
        {
            await page.Locator(Moon).ClickAsync();

            await Expect(page.Locator("html")).ToHaveClassAsync(DarkClass());
            Assert.Equal("dark", await StoredAsync(page));
            await AssertGroundAsync(page, dark: true);
        });

        await journey.StepAsync("the choice survives a reload, dark before the runtime is back and after it hydrates", async () =>
        {
            // Remembered, and already dark BEFORE the runtime is back: the script runs in <head>.
            await page.ReloadAsync();
            Assert.True(await IsDarkAsync(page), "the reloaded page did not start dark.");
            await Expect(page.Locator("body[data-rask-root='wasm']"))
                .ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            Assert.True(await IsDarkAsync(page), "hydration dropped the dark class.");
        });

        await journey.StepAsync("the choice survives a navigation, and the docs' bar carries the same moon", async () =>
        {
            // A navigation morphs <html>, which strips what the app did not render.
            await page.Locator("header a[data-rask-nav]", new PageLocatorOptions { HasTextString = "Docs" })
                .First.ClickAsync();
            await Expect(page.Locator("h1")).ToContainTextAsync("Guides");
            Assert.True(await IsDarkAsync(page), "the navigation dropped the dark class.");
            await AssertTheMoonAsync(page);
        });

        await journey.StepAsync("a choice beats the machine, and the moon flips back to light", async () =>
        {
            await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Dark });

            await page.Locator(Moon).ClickAsync();

            await Expect(page.Locator("html")).Not.ToHaveClassAsync(DarkClass());
            Assert.Equal("light", await StoredAsync(page));
            await AssertGroundAsync(page, dark: false);
        });

        await journey.StepAsync("system is stored as no key and follows the operating system while the page is open", async () =>
        {
            // The machine back to light first: the step before left it dark.
            await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Light });

            await page.EvaluateAsync("() => { Rask.appearance = 'dark'; Rask.appearance = 'system'; }");

            // System is the absence of a key, as Flux stores it.
            Assert.Null(await StoredAsync(page));
            Assert.False(await IsDarkAsync(page));
            await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Dark });
            await Expect(page.Locator("html")).ToHaveClassAsync(DarkClass());
            await page.EmulateMediaAsync(new PageEmulateMediaOptions { ColorScheme = ColorScheme.Light });
            await Expect(page.Locator("html")).Not.ToHaveClassAsync(DarkClass());
        });

        await journey.StepAsync("an unknown stored value is no choice, and the page stays on system", async () =>
        {
            // Only the exact strings are a choice: localStorage is reader-writable.
            await page.EvaluateAsync("() => localStorage.setItem('rask.appearance', 'dracula')");

            await page.ReloadAsync();

            Assert.False(await IsDarkAsync(page), "an unknown stored value was applied.");
            Assert.Equal("system", await page.EvaluateAsync<string>("() => Rask.appearance"));
        });

        await journey.StepAsync("the d key flips it too, and Control+d leaves it", async () =>
        {
            await Expect(page.Locator("h1")).ToContainTextAsync("Guides");

            await page.Keyboard.PressAsync("d");
            await Expect(page.Locator("html")).ToHaveClassAsync(DarkClass());
            await page.Keyboard.PressAsync("Control+d");

            await Expect(page.Locator("html")).ToHaveClassAsync(DarkClass());
        });
    }

    [Fact]
    public async Task On_a_dark_machine_the_page_starts_dark_and_a_kit_card_is_painted_by_its_dark_variant()
    {
        await using var journey = await StartAsync(nameof(On_a_dark_machine_the_page_starts_dark_and_a_kit_card_is_painted_by_its_dark_variant), ColorScheme.Dark);
        var page = journey.Page;
        await page.GotoAsync("/index.html");
        await Expect(page.Locator("h1")).ToContainTextAsync("The whole stack");

        await journey.StepAsync("with nothing stored the dark operating system decides, and the text clears AA on its ground", () =>
            AssertTheMachineDecidesAsync(page, dark: true));

        await journey.StepAsync("a kit card in the UI tab is painted by its dark variant, not by the site's own utility", async () =>
        {
            // The bug one stylesheet ends. The kit's card writes `bg-white dark:bg-white/10`; the site writes
            // `bg-white` on elements of its own. With the kit's precompiled sheet linked ahead of the site's,
            // both rules sat in an `@layer utilities` of their own with equal specificity, link order decided,
            // and every card on this page computed rgb(255, 255, 255) in dark mode.
            //
            // Reached the way a reader reaches it: the guides index, the bar's UI tab, then the card in its sidebar.
            await page.GotoAsync("/docs/");
            await Expect(page.Locator("body[data-rask-root='wasm']"))
                .ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 60_000 });
            await page.Locator("header.app-navbar a.ui-tab").ClickAsync();
            await Expect(page.Locator("main h1")).ToContainTextAsync("Introduction");
            await page.Locator("nav[data-ui-navlist] a[href*='/ui/card']").ClickAsync();
            await Expect(page.Locator("main h1")).ToContainTextAsync("Card");
            Assert.True(await IsDarkAsync(page));

            // ONE sheet carries Tailwind, the kit and the site's classes.
            await Expect(page.Locator("head link[rel='stylesheet'][href*='/css/app.css']")).ToHaveCountAsync(1);
            await Expect(page.Locator("head link[rel='stylesheet'][href*='rask-ui.css']")).ToHaveCountAsync(0);

            var card = page.Locator("[data-ui-card][class~='bg-white'][class~='dark:bg-white/10']").First;
            await Expect(card).ToBeVisibleAsync();
            var painted = await card.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");
            Assert.NotEqual("rgb(255, 255, 255)", painted);
            Assert.Contains("0.1", painted, StringComparison.Ordinal);
        });
    }

    // A journey over a context of its own whose operating system prefers `scheme`, slowed as the rest of the suite is.
    private async Task<Journey> StartAsync(string name, ColorScheme scheme)
    {
        var journey = await Journey.StartAsync(
            _pw.Browser,
            "site",
            $"{nameof(DarkModeTests)}.{name}",
            new BrowserNewContextOptions { BaseURL = _app.BaseUrl, ColorScheme = scheme });
        await SlowMachine.ApplyAsync(journey.Page);
        return journey;
    }

    private static async Task AssertTheMachineDecidesAsync(IPage page, bool dark)
    {
        Assert.Equal(dark, await IsDarkAsync(page));
        Assert.Null(await StoredAsync(page));
        // Flux's class alone: no theme attribute, and the browser's own parts turn with it.
        Assert.Null(await page.Locator("html").GetAttributeAsync("data-theme"));
        Assert.Equal(dark ? "dark" : "normal", await page.EvaluateAsync<string>("() => getComputedStyle(document.documentElement).colorScheme"));
        await AssertGroundAsync(page, dark);

        // Body text and the accent as text clear AA against whichever ground won.
        foreach (var colour in new[] { "inherit", "var(--color-accent-content)" })
        {
            var ratio = await Contrast(page, colour);
            Assert.True(ratio >= 4.5, $"{colour} measures {ratio:0.00}:1 on the {(dark ? "dark" : "light")} ground.");
        }
    }

    // One moon in the bar, named by its tooltip, shortcut and all, as on Flux's own header, and Flux's 40 pixels square.
    // That it is in the prerendered document with no handler and no theme picker beside it is SiteHeaderTests'.
    private static async Task AssertTheMoonAsync(IPage page)
    {
        var moon = page.Locator(Moon);
        await Expect(moon).ToHaveCountAsync(1);
        await Expect(moon).ToHaveAccessibleNameAsync("Toggle dark mode D");
        var box = await moon.BoundingBoxAsync();
        Assert.Equal((40, 40), ((int)box!.Width, (int)box.Height));
    }

    private static Task<bool> IsDarkAsync(IPage page) =>
        page.EvaluateAsync<bool>("() => document.documentElement.classList.contains('dark')");

    private static Task<string?> StoredAsync(IPage page) =>
        page.EvaluateAsync<string?>("() => localStorage.getItem('rask.appearance')");

    /// <summary>The ground actually painted that way — a dark class over a white page is the real failure.</summary>
    private static async Task AssertGroundAsync(IPage page, bool dark)
    {
        var luminance = await page.EvaluateAsync<double>(
            Rgb + "(() => lum(getComputedStyle(document.documentElement).backgroundColor))()");

        Assert.True(
            dark ? luminance < 0.2 : luminance > 0.7,
            $"the {(dark ? "dark" : "light")} page painted the wrong ground (luminance {luminance:0.000}).");
    }

    /// <summary>A colour's contrast against the document's own ground, as a browser composites it.</summary>
    private static Task<double> Contrast(IPage page, string colour) =>
        page.EvaluateAsync<double>(Rgb + $$"""
            (() => {
              const probe = document.createElement('span');
              probe.style.cssText = 'position:fixed;opacity:0';
              probe.style.color = '{{colour}}';
              document.body.appendChild(probe);
              const fg = lum(getComputedStyle(probe).color);
              probe.remove();
              const bg = lum(getComputedStyle(document.documentElement).backgroundColor);
              return (Math.max(fg, bg) + 0.05) / (Math.min(fg, bg) + 0.05);
            })()
            """);

    // Luminance through a 1x1 canvas: Chromium reports a computed colour in the space it was AUTHORED in
    // (oklch, oklab), so parsing the string as rgb() scores NaN and every assertion on it passes.
    private const string Rgb = """
        const lum = (value) => {
          const c = document.createElement('canvas');
          c.width = c.height = 1;
          const ctx = c.getContext('2d', { willReadFrequently: true });
          ctx.fillStyle = '#000';
          ctx.fillStyle = value;
          ctx.fillRect(0, 0, 1, 1);
          const d = ctx.getImageData(0, 0, 1, 1).data;
          const ch = (v) => { v /= 255; return v <= 0.04045 ? v / 12.92 : Math.pow((v + 0.055) / 1.055, 2.4); };
          return 0.2126 * ch(d[0]) + 0.7152 * ch(d[1]) + 0.0722 * ch(d[2]);
        };
        """;

    [GeneratedRegex(@"(^|\s)dark(\s|$)")]
    private static partial Regex DarkClass();
}
