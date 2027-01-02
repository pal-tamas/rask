using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>A published, trimmed app keeps what its pages use of what no other app downloads (<c>NumberPage</c>).</summary>
public sealed class NumberJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_page_with_big_numbers_reads_them_from_its_address_and_its_form()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(NumberJourneyTests), new());
        var page = journey.Page;
        await page.GotoAsync(host.BaseUrl + "/number/123456789012345678901234567890");

        await journey.StepAsync("from the address", () => Expect(page.Locator("#value")).ToHaveTextAsync("value=123456789012345678901234567891", new() { Timeout = 60_000 }));
        await journey.StepAsync("from the form", async () =>
        {
            await page.FillAsync("#amount", "999999999999999999999999999999");
            await page.Locator("#amount").BlurAsync();
            await Expect(page.Locator("#amount-read")).ToHaveTextAsync("amount=1000000000000000000000000000000");
        });
        await journey.StepAsync("an element answers", async () =>
        {
            await page.ClickAsync("#ask");
            await Expect(page.Locator("#wide")).ToHaveTextAsync("wide=True seen=True");
        });
    }
}
