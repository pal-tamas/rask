using System.Text.RegularExpressions;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;
using static Rask.Site.DataDemo.E2E.Tests.DemoJourney;

namespace Rask.Site.DataDemo.E2E.Tests;

/// <summary>The data demo on a phone, for a reader who chose dark on rask.sh: it fits, it carries the kit's colours, it is dark.</summary>
public sealed class PhoneInTheDarkJourneyTests(PlaywrightFixture playwright, DataDemoHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<DataDemoHost>
{
    [Fact]
    public async Task On_a_phone_the_demo_fits_without_scrolling_sideways_and_is_dark_when_the_site_was_chosen_dark()
    {
        // Same origin as rask.sh, so the demo reads the key the site's moon writes; the system itself says light.
        await using var journey = await StartAsync(
            playwright,
            host,
            nameof(PhoneInTheDarkJourneyTests),
            new BrowserNewContextOptions { ViewportSize = new() { Width = 390, Height = 844 }, ColorScheme = ColorScheme.Light },
            context => context.AddInitScriptAsync("localStorage.setItem('rask.appearance', 'dark')"));
        var page = journey.Page;

        await journey.StepAsync("it fits 390px without scrolling sideways and the add button is in view in the kit's colour", async () =>
        {
            var overflow = await page.EvaluateAsync<int>(
                "() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
            Assert.True(overflow <= 0, $"The demo scrolls sideways by {overflow}px at 390px wide.");
            await Expect(page.Locator("#add-note")).ToBeInViewportAsync();

            // The kit's colours reach the page: without them the layout is intact, which every other check sees.
            var primary = await page.EvaluateAsync<string>("() => getComputedStyle(document.querySelector('#add-note')).backgroundColor");
            Assert.NotEqual("rgba(0, 0, 0, 0)", primary);
        });

        await journey.StepAsync("it is dark, on the kit's dark ground", async () =>
        {
            await Expect(page.Locator("html")).ToHaveClassAsync(new Regex(@"(^|\s)dark(\s|$)"));
            var ground = await page.EvaluateAsync<string>("() => getComputedStyle(document.body).backgroundColor");
            Assert.Equal("rgb(39, 39, 42)", ground);
        });
    }
}
