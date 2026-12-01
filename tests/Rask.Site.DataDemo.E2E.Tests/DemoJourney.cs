using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.DataDemo.E2E.Tests;

/// <summary>How every data demo journey opens: its own context (its own IndexedDB, so the three seeded notes), the demo booted.</summary>
internal static class DemoJourney
{
    public const string Suite = "data-demo";

    // The first boot downloads and starts the runtime, EF Core and SQLite, then builds and seeds the schema.
    public static readonly LocatorAssertionsToHaveCountOptions Boot = new() { Timeout = 60_000 };
    public static readonly LocatorAssertionsToHaveTextOptions Text = new() { Timeout = 15_000 };
    public static readonly LocatorAssertionsToHaveCountOptions Count = new() { Timeout = 15_000 };

    public static async Task<Journey> StartAsync(
        PlaywrightFixture playwright,
        DataDemoHost host,
        string name,
        BrowserNewContextOptions? options = null,
        Func<IBrowserContext, Task>? prepare = null)
    {
        var journey = await Journey.StartAsync(playwright.Browser, Suite, name, options, prepare);
        await journey.StepAsync("the demo boots and lists its three seeded notes", async () =>
        {
            await journey.Page.GotoAsync(host.DemoUrl);
            try
            {
                await Expect(journey.Page.Locator("#notes li")).ToHaveCountAsync(3, Boot);
            }
            catch (PlaywrightException error)
            {
                // A boot that never reaches the list fails with the browser console attached: that is where it says why.
                throw new InvalidOperationException(
                    "The demo never listed its seeded notes. Browser console:\n  " + string.Join("\n  ", journey.Console)
                    + "\nBody:\n" + await journey.Page.InnerTextAsync("body"), error);
            }
        });
        return journey;
    }

    /// <summary>The database is written to IndexedDB every two seconds: wait out one tick, then reload.</summary>
    public static async Task KeepAndReloadAsync(IPage page)
    {
        await page.WaitForTimeoutAsync(3_000);
        await page.ReloadAsync();
    }
}
