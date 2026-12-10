using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

public sealed class CultureProbeJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_browser_runtime_answers_the_probe()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(CultureProbeJourneyTests), new() { Locale = "hu-HU" });
        var page = journey.Page;

        await page.GotoAsync(host.BaseUrl + "/probe");
        await Expect(page.Locator("#probe")).ToContainTextAsync("week.hu", new() { Timeout = 60_000 });

        Assert.Fail(await page.Locator("#probe").InnerTextAsync());
    }
}
