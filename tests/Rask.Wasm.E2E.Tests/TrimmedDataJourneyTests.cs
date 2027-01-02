using Microsoft.Playwright;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary>
///     Rask.Data in a TRIMMED browser publish (the fixture is published trimmed, full mode, EF Core rooted, no trim
///     warning of Rask.Data's own suppressed): an aggregate is written through its generated <c>Note.Create</c> into
///     SQLite in the tab, read back through a query, changed through the request read off it
///     (<c>Note.RetitleRequest.Of</c>), and a blank title is refused with the domain's own message. The
///     unit-level <c>TrimmingContractTests</c> prove the annotations; only a browser proves the trimmed bundle runs.
/// </summary>
public sealed class TrimmedDataJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Boot = new() { Timeout = 90_000 };
    private static readonly LocatorAssertionsToHaveCountOptions Count = new() { Timeout = 30_000 };

    // What the publish left out (SchemaTableUseTask) throws for the one caller it can't see, a name put together as it runs, and takes nothing else with it.
    [Fact]
    public async Task The_schema_table_left_out_of_the_bundle_throws_and_the_reader_beside_it_reads_on()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(TrimmedDataJourneyTests) + "-schema");

        await journey.Page.GotoAsync(host.BaseUrl + "/schema-table");

        await Expect(journey.Page.Locator("#schema-table")).ToHaveTextAsync("NotSupportedException: Linked away | 7", Boot);
    }

    // The converter of a typed id is made by EF Core from its type alone; so is the value object a column is read into.
    [Fact]
    public async Task An_aggregate_with_a_typed_id_and_a_value_object_is_stored_read_and_changed_in_the_trimmed_bundle()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "wasm", nameof(TrimmedDataJourneyTests) + "-ids", new() { ViewportSize = new() { Width = 1280, Height = 800 } });
        var page = journey.Page;
        var parcels = page.Locator("#parcels li");

        await journey.StepAsync("the page boots and its table is there", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/parcels");
            await Expect(page.Locator("#parcel-count, #parcels-error").Last).ToHaveTextAsync("parcels=0", Boot);
        });

        await journey.StepAsync("a parcel is stored, read back and changed by its id", async () =>
        {
            await page.Locator("#f-label").FillAsync("Books");
            await page.ClickAsync("#add-parcel");
            await Expect(parcels).ToHaveCountAsync(1, Count);
            await Expect(parcels.First).ToContainTextAsync("Books");

            await parcels.First.GetByRole(AriaRole.Button).ClickAsync();
            await Expect(parcels.First).ToContainTextAsync("Books!", new() { Timeout = 30_000 });
        });
    }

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
            await page.ClickAsync("#add-note");
            await Expect(page.Locator("#f-title-error")).ToContainTextAsync("A note needs a title.", new() { Timeout = 30_000 });
            await Expect(notes).ToHaveCountAsync(1, Count);
        });

        await journey.StepAsync("an edit's form starts from the stored note, tells a blank title as the field is left, and saves the new one", async () =>
        {
            var title = page.Locator("#retitle");
            await Expect(title).ToHaveValueAsync("Trimmed and saved", new() { Timeout = 30_000 });
            await title.ClickAsync();
            await page.Keyboard.PressAsync("ControlOrMeta+A");
            await page.Keyboard.PressAsync("Delete");
            await page.Keyboard.PressAsync("Tab");
            await Expect(page.Locator("#retitle-error")).ToContainTextAsync("A note needs a title.", new() { Timeout = 30_000 });
            await Expect(notes.First).ToHaveTextAsync("Trimmed and saved");
            await title.ClickAsync();
            await page.Keyboard.TypeAsync("Renamed in the tab");
            await page.ClickAsync("#retitle-note");
            await Expect(notes.First).ToHaveTextAsync("Renamed in the tab", new() { Timeout = 30_000 });
        });
    }
}
