using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     WebRTC stands in a script of its own, on <c>PeersPage</c> — the same on the server host (<c>PeersTests</c>) and in WebAssembly
///     (<c>PeersJourneyTests</c>).
/// </summary>
internal static class PeersJourneys
{
    private const string Script = "**/rask-hooks/rtc.js*";

    /// <summary>All of it: refused while the script cannot be had, and working, in order, once it can.</summary>
    internal static async Task AllAsync(IPage page, Func<string, Func<Task>, Task> step)
    {
        var asked = 0;
        page.Request += (_, request) => asked += request.Url.Contains("/rask-hooks/rtc.js", StringComparison.Ordinal) ? 1 : 0;

        await step("a page that connects nobody yet has not asked for the script", async () =>
        {
            await Expect(page.Locator("#said")).ToHaveTextAsync("idle");
            Assert.Equal(0, asked);
        });

        await step("without the script the call is refused, and says which file is missing", async () =>
        {
            await page.RouteAsync(Script, static route => route.AbortAsync());
            await page.ClickAsync("#talk");

            await Expect(page.Locator("#said")).ToContainTextAsync("rtc.js");
            await Expect(page.Locator("#said")).ToContainTextAsync("could not be loaded");
            await page.UnrouteAsync(Script);
        });

        await step("asked for again it comes once, and the peers hear each other in order", async () =>
        {
            asked = 0;
            await page.ClickAsync("#talk");

            await Expect(page.Locator("#said")).ToHaveTextAsync("supported");
            await Expect(page.Locator("#heard")).ToHaveTextAsync("one two three", new() { Timeout = 30_000 });
            Assert.Equal(1, asked);
        });
    }
}
