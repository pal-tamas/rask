using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     Measured virtual lists drawn by the browser host: the same page and the same
///     journeys as the Server host's <c>VirtualListTests</c> (<c>VirtualListPage</c>, linked into the fixture, and
///     <c>VirtualListJourneys</c>) — in WebAssembly the scroll is heard in the same process that draws the rows, so
///     what the socket's round trip hid would show here (#1326).
/// </summary>
/// <remarks>
///     At a desktop's width only: a list measures its own box, which a phone's viewport only makes narrower.
/// </remarks>
public sealed class VirtualListJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // VirtualListPage's numbers: the fixture is published, so the page's own constants are not referenced from here.
    private const int Rows = 3000;
    private const int Initial = 1234;
    private const int Target = 2345;
    private const int FirstLog = 400;
    private const int Added = 5;

    // The first WASM boot downloads and starts the runtime.
    private static readonly LocatorAssertionsToBeVisibleOptions Boot = new() { Timeout = 60_000 };

    [Fact]
    public async Task A_list_opens_at_its_initial_item_scrolls_to_a_row_and_true_to_either_end_a_log_follows_its_tail_and_a_table_scrolls_true()
    {
        const int width = 1280;
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(VirtualListJourneyTests), new() { ViewportSize = new() { Width = width, Height = 900 } });
        var page = journey.Page;
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);

        await journey.StepAsync("the page boots with the runtime's hooks loaded", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/virtual");
            await Expect(page.Locator("#mixed-box [data-rask-virtual]")).ToBeVisibleAsync(Boot);
            await page.WaitForFunctionAsync(
                "() => performance.getEntriesByType('resource').some(e => e.name.includes('rask-hooks') && e.responseEnd > 0) && window.__raskHookSeam && !window.__raskHookSeam.missed");
        });

        await journey.StepAsync("a list opens with its initial item at the top of its box",
            () => VirtualListJourneys.OpensAtAsync(page, "#mixed-box", Initial));
        await journey.StepAsync("scroll-to lands its row at the top and finishes once it is there",
            () => VirtualListJourneys.ScrollsToAsync(page, "#mixed-box", "#go", "#landed", Target));
        await journey.StepAsync("rows of mixed heights scroll true to either end with no bare box and no drift",
            () => VirtualListJourneys.ScrollsTrueAsync(page, "#mixed-box", Rows));
        await journey.StepAsync("a log anchored to its end follows its tail and stops once scrolled up",
            () => VirtualListJourneys.FollowsTheTailAsync(page, "#log-box", "#append", "#log-count", FirstLog, Added));
        await journey.StepAsync("a table's rows are held by the runtime and scroll true",
            () => VirtualListJourneys.HoldsATableAsync(page, "#table-box", Rows));

        await journey.StepAsync("the page raised no error along the way", () =>
        {
            Assert.Empty(errors);
            return Task.CompletedTask;
        });
    }
}
