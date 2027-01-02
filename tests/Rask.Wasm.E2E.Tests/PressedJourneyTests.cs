using Rask.Server.E2E.Tests;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A page drawn in WebAssembly while the reader presses a button waits for the click too: the same page and the same
///     gestures as the Server host's <c>PressedTests</c>.
/// </summary>
public sealed class PressedJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_page_that_arrives_during_a_press_is_drawn_after_its_click()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(PressedJourneyTests), new());
        var page = journey.Page;
        var errors = new List<string>();
        page.PageError += (_, error) => errors.Add(error);
        await PressedJourneys.InstallAsync(page);
        await page.GotoAsync(host.BaseUrl + "/pressed");

        foreach (var (name, run) in PressedJourneys.All)
        {
            await journey.StepAsync(name, () => run(page));
        }

        Assert.Empty(errors);
    }
}
