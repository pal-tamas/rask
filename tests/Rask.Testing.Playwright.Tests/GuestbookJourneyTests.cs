using System.Text;
using Microsoft.Playwright;

namespace Rask.Testing.Playwright.Tests;

/// <summary>
///     The journey helpers over a real app in Chromium: Rask.Testing.Fixture.App's guestbook (/guests), its form, its
///     listboxes (by label and by bound member), a row's grouped menu, its checkbox, its rows' ⋯ and the confirmation a delete asks in, driven the way an app's journey drives
///     its own pages.
/// </summary>
public sealed class GuestbookJourneyTests(RaskSite<Program> site) : IClassFixture<RaskSite<Program>>
{
    [Fact]
    public async Task A_guest_signs_the_guestbook_finds_their_row_downloads_the_list_and_leaves_it()
    {
        await using var journey = await site.Journey(nameof(GuestbookJourneyTests));
        var page = journey.Page;
        IReadOnlyList<string> refused = [], rows = [], sideways = [], inDialog = [];
        (string Name, byte[] Bytes) file = ("", []);

        await journey.Step("opens the guestbook", async () =>
        {
            await page.GotoAsync(global::Rask.Testing.Fixture.App.Routes.GuestsPage());
            await page.Settled();
        });
        await journey.Step("signing it empty is refused", async () =>
        {
            await page.Submit();
            refused = await page.FormErrors();
        });
        await journey.Step("signs it", async () =>
        {
            await page.Fill(("Name", "Ann"));
            await Listbox.ChooseExactly(page.Locator("form"), "Colour", "Green");
            await Listbox.Choose(page.Locator("form"), "Seat", "Aisle");
            await Controls.Tick(page.GetByLabel("Agreed"));
            await page.Submit();
            await Controls.Said(page, "Ann signed in Green by the Aisle, agreed.");
        });
        await journey.Step("reads the list", async () => rows = await page.Rows(1));
        await journey.Step("downloads the list", async () => file = await Controls.Download(page, () => page.EvaluateAsync(
            "() => { const link = document.createElement('a'); link.href = '/guests.txt'; link.download = ''; document.body.append(link); link.click(); }")));
        await journey.Step("waves from Ann's own grouped menu", async () =>
        {
            await RowMenu.Choose(await page.RowOf("Ann"), "wave");
            await Controls.Said(page, "Ann waved.");
        });
        await journey.Step("keeps Ann on a no", async () =>
        {
            await RowMenu.Choose(await page.RowOf("Ann"), "remove");
            await Controls.Answer(page, "No");
        });
        await journey.Step("lets Ann leave on a yes", async () =>
        {
            await RowMenu.Choose(await page.RowOf("Ann"), "remove");
            await Controls.Answer(page);
            await Controls.Said(page, "Ann left.");
        });
        await journey.Step("fits a phone and a wide screen", async () =>
        {
            await page.AsPhone();
            sideways = await page.ScrollingSideways();
            inDialog = await page.ScrollingSidewaysInDialog();
            await page.AsWide();
        });

        Assert.Equal(["Fill this in."], refused);
        Assert.Contains("Ann", rows);
        Assert.Equal("guests.txt", file.Name);
        Assert.Contains("Ann", Encoding.UTF8.GetString(file.Bytes), StringComparison.Ordinal);
        Assert.Empty(sideways);
        Assert.Empty(inDialog);
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_list_that_loads_is_read_once_its_skeleton_is_gone_and_a_dialog_table_by_its_own_rows()
    {
        await using var journey = await site.Journey(nameof(GuestbookJourneyTests) + "Roster");
        var page = journey.Page;
        IReadOnlyList<string> loaded = [], reloaded = [], staff = [];

        await journey.Step("opens the roster", () => page.GotoAsync(global::Rask.Testing.Fixture.App.Routes.RosterPage()));
        await journey.Step("reads it once it has loaded", async () => loaded = await page.Rows(2));
        await journey.Step("reads it again after it reloads", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Reload" }).ClickAsync();
            reloaded = await page.Rows(2);
        });
        await journey.Step("reads the table in the dialog", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Staff" }).ClickAsync();
            staff = await page.Rows(2);
        });

        Assert.Equal(["Ann | Guest", "Bob | Guest"], loaded);
        Assert.Equal(loaded, reloaded);
        Assert.Equal(["Cook | Kitchen", "Host | Door"], staff);
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_journey_stops_at_the_step_whose_page_met_a_failed_answer_and_keeps_its_trace()
    {
        const string name = "A failing journey";
        var journey = await site.Journey(name);
        await journey.Step("meets a missing page it expects", () => journey.Page.GotoAsync("/nowhere"),
            problem => problem.StartsWith("404", StringComparison.Ordinal));

        var failed = await Assert.ThrowsAsync<JourneyException>(() => journey.Step("meets it unexpected", () => journey.Page.GotoAsync("/nowhere")));
        var after = await Assert.ThrowsAsync<InvalidOperationException>(() => journey.Step("never runs", () => Task.CompletedTask));
        await journey.DisposeAsync();

        var kept = JourneyArtifacts.Folder(name);
        Assert.Equal("meets it unexpected", failed.Step);
        Assert.Contains(failed.Problems, problem => problem.StartsWith("404", StringComparison.Ordinal));
        Assert.Contains(kept, failed.Message, StringComparison.Ordinal);
        Assert.Contains("\"never runs\" was not run", after.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(kept, "step.txt")));
        Assert.True(File.Exists(Path.Combine(kept, "page-1.png")));
        Assert.True(File.Exists(Path.Combine(kept, "trace-1.zip")));
        Directory.Delete(kept, recursive: true);
    }
}
