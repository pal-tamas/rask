using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;

namespace Rask.Wasm.E2E.Tests;

/// <summary>Back shows the reader the page where he left it in the browser host too: the page and the walk of the server's <c>BackTests</c>.</summary>
public sealed class BackJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Back_shows_the_page_where_the_reader_left_it()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(BackJourneyTests), new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        foreach (var way in BackJourneys.Ways)
        {
            var (from, place, through) = way.Data;
            await journey.StepAsync($"{from} at {place}, by {through}", () => BackJourneys.ComesBackToHisPlaceAsync(journey.Page, host.BaseUrl, from, place, through));
        }

        await journey.StepAsync("he scrolls himself meanwhile", () => BackJourneys.ScrollsHimselfMeanwhileAsync(journey.Page, host.BaseUrl));
        await journey.StepAsync("a section of the page", () => BackJourneys.ComesBackToASectionAsync(journey.Page, host.BaseUrl));
        await journey.StepAsync("a reload between", () => BackJourneys.ComesBackAfterAReloadAsync(journey.Page, host.BaseUrl));
        await journey.StepAsync("Back twice in a row", () => BackJourneys.GoesBackTwiceAsync(journey.Page, host.BaseUrl));
    }

    [Fact]
    public async Task A_link_to_a_section_that_comes_later_leads_to_it_unless_the_reader_does_something_himself()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(BackJourneyTests) + ".Section", new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await journey.StepAsync("led to it", () => SectionJourneys.IsLedToItAsync(journey.Page, host.BaseUrl));
        foreach (var act in SectionJourneys.Acts)
        {
            await journey.StepAsync("meanwhile: " + act.Data, () => SectionJourneys.DoesSomethingHimselfAsync(journey.Page, host.BaseUrl, act.Data));
        }

        await journey.StepAsync("in a field", () => SectionJourneys.IsInAFieldAsync(journey.Page, host.BaseUrl));
        await journey.StepAsync("Back before it has come", () => SectionJourneys.GoesBackMeanwhileAsync(journey.Page, host.BaseUrl));
        await journey.StepAsync("it never comes", () => SectionJourneys.NeverComesAsync(journey.Page, host.BaseUrl));
    }
}
