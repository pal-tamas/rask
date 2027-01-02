using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>A published, trimmed app keeps what its pages use of what no other app downloads (<c>NumberPage</c>).</summary>
public sealed class NumberJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_form_reads_a_big_number_and_an_element_answers()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(NumberJourneyTests), new());
        var page = journey.Page;
        await page.GotoAsync(host.BaseUrl + "/number");

        await Expect(page.Locator("#amount-read")).ToHaveTextAsync("amount=1", new() { Timeout = 60_000 });
        // A field's value goes with the reader's next press.
        await journey.StepAsync("from the form, and an element answers", async () =>
        {
            await page.FillAsync("#amount", "999999999999999999999999999999");
            await page.ClickAsync("#ask");
            await Expect(page.Locator("#amount-read")).ToHaveTextAsync("amount=1000000000000000000000000000000");
            await Expect(page.Locator("#wide")).ToHaveTextAsync("wide=True seen=True");
        });
    }
}
