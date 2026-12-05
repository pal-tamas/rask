using static Microsoft.Playwright.Assertions;
using static Rask.Site.DataDemo.E2E.Tests.DemoJourney;

namespace Rask.Site.DataDemo.E2E.Tests;

/// <summary>
///     The data demo the way a reader first uses it: the mouse into a field, the keyboard to type, the mouse on the
///     button. EF Core writes a Rask.Data aggregate to SQLite in the tab, the save reads the page's query again, FTS5
///     ranks and marks a match, and the database survives a reload.
/// </summary>
public sealed class NotesJourneyTests(PlaywrightFixture playwright, DataDemoHost host)
    : IClassFixture<PlaywrightFixture>, IClassFixture<DataDemoHost>
{
    [Fact]
    public async Task A_note_is_added_listed_found_by_word_and_prefix_kept_across_a_reload_and_a_miss_says_so()
    {
        await using var journey = await StartAsync(playwright, host, nameof(NotesJourneyTests));
        var page = journey.Page;
        var hit = page.Locator("#hits .hit");

        await journey.StepAsync("a note added with the mouse is listed newest first and the form starts over", async () =>
        {
            await page.ClickAsync("#note-title");
            await page.Keyboard.TypeAsync("Zebra crossing");
            await page.ClickAsync("#note-body");
            await page.Keyboard.TypeAsync("Stripes on the road tell drivers to stop for walkers.");
            await page.ClickAsync("#add-note");

            // The save refreshed the list with nothing written at the call site: newest first, four rows now.
            var notes = page.Locator("#notes li");
            await Expect(notes).ToHaveCountAsync(4, Count);
            await Expect(notes.First.Locator(".note-title")).ToHaveTextAsync("Zebra crossing", Text);
            await Expect(page.Locator("#note-title")).ToHaveValueAsync("");
        });

        await journey.StepAsync("a search ranks it by FTS5 and marks the matched word", async () =>
        {
            await page.ClickAsync("#search");
            await page.Keyboard.TypeAsync("zebra");
            await Expect(hit).ToHaveCountAsync(1, Count);
            await Expect(hit.Locator(".hit-title")).ToHaveTextAsync("Zebra crossing", Text);
            await Expect(hit.Locator(".hit-title mark")).ToHaveTextAsync("Zebra", Text);
            await Expect(page.Locator("#results-heading")).ToHaveTextAsync("1 match for “zebra”", Text);
        });

        await journey.StepAsync("a prefix of the last word matches in the body", async () =>
        {
            await page.ClickAsync("#search");
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.TypeAsync("walk");
            // The search follows the box, so "w" and "wa" had results of their own: wait for the last word's before
            // reading the marks, or a strict locator can land on an earlier result list.
            await Expect(page.Locator("#results-heading")).ToHaveTextAsync("1 match for “walk”", Text);
            await Expect(hit.Locator(".note-body mark")).ToHaveTextAsync("walkers", Text);
        });

        await journey.StepAsync("a search that matches nothing says so", async () =>
        {
            await page.ClickAsync("#search");
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.TypeAsync("quokka");
            await Expect(page.Locator("#no-hits")).ToBeVisibleAsync(new() { Timeout = 15_000 });
            await Expect(hit).ToHaveCountAsync(0, Count);
        });

        await journey.StepAsync("the note is still there after the database is kept and the page reloaded", async () =>
        {
            await KeepAndReloadAsync(page);
            await Expect(page.Locator("#notes li")).ToHaveCountAsync(4, Boot);
            await Expect(page.Locator("#notes li .note-title").First).ToHaveTextAsync("Zebra crossing", Text);
        });
    }
}
