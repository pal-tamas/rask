using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>An image the browser gave up on before the page's script was there still runs its <c>OnError</c>, once. In WebAssembly: <c>EarlyImageJourneyTests</c>.</summary>
public sealed class ImageFailedEarlyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task An_image_that_failed_before_the_page_was_live_runs_its_OnError_once()
    {
        // The script is let through only after the image has failed.
        await using var session = await HookSession.OpenAsync<EarlyImagePage>(playwright, journey: nameof(ImageFailedEarlyTests), beforeLoad: async page =>
        {
            await page.AddInitScriptAsync("addEventListener('error', e => { if (e.target instanceof HTMLImageElement) window.__failed = true; }, true)");
            await page.RouteAsync("**/rask/rask.js*", async route =>
            {
                await page.WaitForFunctionAsync("() => window.__failed === true");
                await route.ContinueAsync();
            });
        });

        await Expect(session.Page.Locator("#said")).ToHaveTextAsync("failed 1");
        await session.Page.ClickAsync("#again");
        await Expect(session.Page.Locator("#drawn")).ToHaveTextAsync("1");

        Assert.Equal("failed 1", await session.Page.TextContentAsync("#said"));
    }
}
