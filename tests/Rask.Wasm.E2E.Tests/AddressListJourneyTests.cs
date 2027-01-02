using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A <c>[QueryParam]</c> member is the page's address in the browser host too: the same page and the same walk as the server's
///     <c>AddressListTests</c> (<c>AddressListPage</c>, linked into the fixture, and <c>AddressListJourneys</c>).
/// </summary>
public sealed class AddressListJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The first WASM boot downloads and starts the runtime.
    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 60_000 };

    [Fact]
    public async Task A_reader_filters_a_list_by_the_members_of_its_address()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(AddressListJourneyTests), new() { ViewportSize = new() { Width = 1280, Height = 900 } });
        var page = journey.Page;

        await journey.StepAsync("the page boots filtered as its address says", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/address-list?search=pine&size=large&page=2");
            await Expect(page.Locator("#rows")).ToHaveTextAsync("red pine Large 11", Boot);
            await Expect(page.Locator("#search")).ToHaveValueAsync("pine");

            await page.GotoAsync(host.BaseUrl + "/address-list");
            await Expect(page.Locator("#shown")).ToHaveTextAsync("|Any|1", Boot);
        });
        await journey.StepAsync("a search is typed with a blank in it", () => AddressListJourneys.SearchesAsync(page));
        await journey.StepAsync("a size is chosen and a page is turned", () => AddressListJourneys.ChoosesAsync(page));
        await journey.StepAsync("a link, and Back", () => AddressListJourneys.GoesBackAsync(page));
        await journey.StepAsync("a form moves all of it at its submit", () => AddressListJourneys.SubmitsAsync(page));
        await journey.StepAsync("an answer to an older address arrives last", () => AddressListJourneys.KeepsTheNewerAnswerAsync(page));
        await journey.StepAsync("a form that asks before it is left is not asked", () => AddressListJourneys.DoesNotAskAsync(page));
    }
}
