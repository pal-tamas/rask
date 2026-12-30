using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     A page baked into its document shows an image that fails long before .NET is there to hear it: its <c>OnError</c> runs once the page is live, and
///     runs once. On the server: <c>ImageFailedEarlyTests</c>, over the same page.
/// </summary>
public sealed class EarlyImageJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The page as a publish bakes it: the markup of its first drawing, in the shell's body.
    private const string Baked =
        "<main><div><img src=\"data:image/gif;base64,AAAA\" alt=\"\" data-rask-on-error=\"baked\"><p id=\"said\">failed 0</p>"
        + "<button id=\"again\">Draw again</button><p id=\"drawn\">0</p></div></main>";

    [Fact]
    public async Task An_image_that_failed_on_the_baked_page_runs_its_OnError_once_it_is_live()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(EarlyImageJourneyTests));
        var page = journey.Page;
        await page.AddInitScriptAsync("addEventListener('error', e => { if (e.target instanceof HTMLImageElement) window.__failed = (window.__failed || 0) + 1; }, true)");
        await page.RouteAsync("**/early-image", async route =>
        {
            var shell = await route.FetchAsync();
            var html = await shell.TextAsync();
            await route.FulfillAsync(new() { Response = shell, Body = html.Replace("<body data-rask-root>", "<body data-rask-root>" + Baked, StringComparison.Ordinal) });
        });
        // The runtime is let through only after the image has failed.
        await page.RouteAsync("**/main*.js", async route =>
        {
            await page.WaitForFunctionAsync("() => window.__failed === 1");
            await route.ContinueAsync();
        });

        await journey.StepAsync("the image fails on the baked page, and the live page is told", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/early-image", new() { WaitUntil = WaitUntilState.Commit });
            await Expect(page.Locator("#said")).ToHaveTextAsync("failed 1", new() { Timeout = 90_000 });
        });

        await journey.StepAsync("a later drawing does not tell it again", async () =>
        {
            await page.ClickAsync("#again");
            await Expect(page.Locator("#drawn")).ToHaveTextAsync("1");

            Assert.Equal("failed 1", await page.TextContentAsync("#said"));
            Assert.Equal(2, await page.EvaluateAsync<int>("() => window.__failed"));
        });
    }
}
