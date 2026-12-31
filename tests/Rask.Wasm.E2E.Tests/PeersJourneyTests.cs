using Rask.Server.E2E.Tests;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>Two peers over WebRTC in the browser host: the same page and walk as the server's <c>PeersTests</c>.</summary>
public sealed class PeersJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task WebRtc_comes_with_the_first_call_and_a_call_without_it_is_refused()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(PeersJourneyTests));

        await journey.StepAsync("the page boots", async () =>
        {
            await journey.Page.GotoAsync(host.BaseUrl + "/peers");
            await Expect(journey.Page.Locator("#talk")).ToBeVisibleAsync(new() { Timeout = 90_000 });
        });

        await PeersJourneys.AllAsync(journey.Page, journey.StepAsync);
    }
}
