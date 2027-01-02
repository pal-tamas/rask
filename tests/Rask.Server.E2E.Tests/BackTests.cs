using Rask.Core;
using Rask.Core.Components;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>Back shows the reader the page where he left it (rask-back.ts). The same walk in WebAssembly is <c>BackJourneyTests</c>.</summary>
public sealed class BackTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    public static TheoryData<string, int, string> Ways => BackJourneys.Ways;

    [Theory]
    [MemberData(nameof(Ways))]
    public async Task Back_shows_the_page_where_the_reader_left_it(string from, int place, string through)
    {
        await using var host = await LiveServerHost.StartAsync<BackApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await BackJourneys.ComesBackToHisPlaceAsync(page, host.BaseUrl, from, place, through);

        await page.CloseAsync();
    }

    [Fact]
    public async Task A_reader_who_scrolls_himself_meanwhile_is_left_alone()
    {
        await using var host = await LiveServerHost.StartAsync<BackApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await BackJourneys.ScrollsHimselfMeanwhileAsync(page, host.BaseUrl);

        await page.CloseAsync();
    }

    [Fact]
    public async Task A_section_of_the_page_is_a_stop_of_its_own()
    {
        await using var host = await LiveServerHost.StartAsync<BackApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await BackJourneys.ComesBackToASectionAsync(page, host.BaseUrl);

        await page.CloseAsync();
    }

    [Fact]
    public async Task His_place_outlives_a_reload()
    {
        await using var host = await LiveServerHost.StartAsync<BackApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await BackJourneys.ComesBackAfterAReloadAsync(page, host.BaseUrl);

        await page.CloseAsync();
    }

    [Fact]
    public async Task Back_pressed_twice_in_a_row_finds_both_places()
    {
        await using var host = await LiveServerHost.StartAsync<BackApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await BackJourneys.GoesBackTwiceAsync(page, host.BaseUrl);

        await page.CloseAsync();
    }

    public static TheoryData<string> Acts => SectionJourneys.Acts;

    [Fact]
    public Task A_link_to_a_section_that_comes_later_leads_to_it_and_holds_it_there() => WalkAsync(SectionJourneys.IsLedToItAsync);

    [Theory]
    [MemberData(nameof(Acts))]
    public Task A_reader_who_does_something_himself_is_not_taken_to_it(string act) => WalkAsync((page, at) => SectionJourneys.DoesSomethingHimselfAsync(page, at, act));

    [Fact]
    public Task A_reader_in_a_field_keeps_it() => WalkAsync(SectionJourneys.IsInAFieldAsync);

    [Fact]
    public Task Back_before_it_has_come_wins() => WalkAsync(SectionJourneys.GoesBackMeanwhileAsync);

    [Fact]
    public Task A_section_that_never_comes_moves_nothing() => WalkAsync(SectionJourneys.NeverComesAsync);

    private async Task WalkAsync(Func<Microsoft.Playwright.IPage, string, Task> walk)
    {
        await using var host = await LiveServerHost.StartAsync<BackApp>(blockWebSockets: false);
        var page = await playwright.Browser.NewPageAsync(new() { ViewportSize = new() { Width = 1000, Height = 700 } });

        await walk(page, host.BaseUrl);

        await page.CloseAsync();
    }

    private sealed partial class BackApp : Component
    {
        protected override Component? Render() => Router;
    }
}
