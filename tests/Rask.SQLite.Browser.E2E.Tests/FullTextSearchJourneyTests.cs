using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.SQLite.Browser.E2E.Tests;

/// <summary>
///     #1129: <c>HasFullTextSearch</c>, <c>Search</c> and <c>FullText.Highlight</c>/<c>Snippet</c> on a browser SQLite
///     database — FTS5 in the e_sqlite3 a WebAssembly app links, and EF's query rewrite under the WASM runtime.
/// </summary>
public sealed class FullTextSearchJourneyTests(PlaywrightFixture playwright, FullTextFixtureHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<FullTextFixtureHost>
{
    // The first WASM boot downloads and starts the runtime, EF Core and SQLite.
    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 60_000 };
    private static readonly LocatorAssertionsToHaveTextOptions Text = new() { Timeout = 15_000 };
    private static readonly LocatorAssertionsToHaveCountOptions Count = new() { Timeout = 15_000 };

    [Fact]
    public async Task A_search_finds_its_rows_best_first_marks_its_terms_matches_a_last_word_as_a_prefix_and_finds_nothing_for_a_word_in_no_row()
    {
        // Its own context: its own IndexedDB, so the fixture migrates and seeds a new database.
        await using var journey = await Journey.StartAsync(playwright.Browser, "browser-sqlite", nameof(FullTextSearchJourneyTests));
        var page = journey.Page;
        var hit = page.Locator("#hits .hit");

        await journey.StepAsync("the fixture boots and is ready", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/");
            await Expect(page.Locator("#status")).ToHaveTextAsync("ready", Boot);
        });

        await journey.StepAsync("a search finds its row and marks every matched term", async () =>
        {
            await page.ClickAsync("#search-sqlite");
            await Expect(page.Locator("#status")).ToHaveTextAsync("searched 'sqlite': 1", Text);
            await Expect(hit).ToHaveCountAsync(1, Count);
            await Expect(hit.Locator(".title")).ToHaveTextAsync("All about SQLite");
            await Expect(hit.Locator(".title mark")).ToHaveTextAsync("SQLite");
        });

        await journey.StepAsync("every word must match and the last one matches as a prefix, marked in the snippet", async () =>
        {
            await page.ClickAsync("#search-prefix");
            await Expect(page.Locator("#status")).ToHaveTextAsync("searched 'offline stor': 1", Text);
            await Expect(hit.Locator(".title")).ToHaveTextAsync("Offline first");
            await Expect(hit.Locator(".excerpt mark")).ToHaveTextAsync("storage");
        });

        await journey.StepAsync("a word in no row finds nothing", async () =>
        {
            await page.ClickAsync("#search-nothing");
            await Expect(page.Locator("#status")).ToHaveTextAsync("searched 'zebra': 0", Text);
            await Expect(hit).ToHaveCountAsync(0, Count);
        });
    }
}
