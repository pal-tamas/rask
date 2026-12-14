using Microsoft.Playwright;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     Rask.Data in a TRIMMED browser publish (the fixture is published trimmed, full mode, EF Core rooted, no trim
///     warning of Rask.Data's own suppressed): an aggregate is written through its generated <c>Note.Create</c> into
///     SQLite in the tab, read back through a query, and a blank title is refused with the domain's own message. The
///     unit-level <c>TrimmingContractTests</c> prove the annotations; only a browser proves the trimmed bundle runs.
/// </summary>
public sealed class TrimmedDataJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 90_000 };
    private static readonly LocatorAssertionsToHaveCountOptions Count = new() { Timeout = 30_000 };

    [Fact]
    public async Task A_note_is_written_and_read_back_by_Rask_Data_in_the_trimmed_bundle_and_a_blank_title_is_refused()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(TrimmedDataJourneyTests), new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = journey.Page;
        var notes = page.Locator("#notes li");

        await journey.StepAsync("the page boots and its database is empty", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/data");
            try
            {
                await Expect(page.Locator("#note-count")).ToHaveTextAsync("notes=0", Boot);
            }
            catch (PlaywrightException error)
            {
                // The page says what the database did; the browser console says why.
                throw new InvalidOperationException(
                    "The page never listed its notes. Status: " + await page.InnerTextAsync("body")
                    + "\nConsole:\n  " + string.Join("\n  ", journey.Console), error);
            }
        });

        await journey.StepAsync("a note written through Note.Create is read back through the query", async () =>
        {
            await page.ClickAsync("#f-title");
            await page.Keyboard.TypeAsync("Trimmed and saved");
            await page.ClickAsync("#add-note");
            await Expect(notes).ToHaveCountAsync(1, Count);
            await Expect(notes.First).ToHaveTextAsync("Trimmed and saved", new() { Timeout = 30_000 });
            await Expect(page.Locator("#note-count")).ToHaveTextAsync("notes=1", new() { Timeout = 30_000 });
            await Expect(page.Locator("#data-error")).ToHaveCountAsync(0, Count);
        });

        await journey.StepAsync("a blank title is refused with the domain's message and nothing is written", async () =>
        {
            await page.ClickAsync("#f-title");
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.PressAsync("Backspace");
            await page.Keyboard.PressAsync("Tab");
            await Expect(page.Locator("#f-title-error")).ToContainTextAsync("A note needs a title.", new() { Timeout = 30_000 });
            await page.ClickAsync("#add-note");
            await Expect(page.Locator("#f-title-error")).ToContainTextAsync("A note needs a title.", new() { Timeout = 30_000 });
            await Expect(notes).ToHaveCountAsync(1, Count);
        });
    }
}
