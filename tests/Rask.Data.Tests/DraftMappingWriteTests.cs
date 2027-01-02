using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// The generated mapping of a draft at run time: a draft of the app's own builds the aggregate and its rows, a null for a
// required member is refused under it, and an edit — the app's own or the generated UpdateRequest — merges the child rows
// by id: a row with an id writes that child, one without adds a child, a child no row names goes, and a null list keeps
// them all; a member the edit does not name is kept.
public sealed class DraftMappingWriteTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_draft_of_the_apps_own_builds_the_aggregate_and_its_rows()
    {
        await using var database = await StartDatabaseAsync();

        var dhow = await Dhow.Create(new DhowDraft("Zephyr", 4, "Oman", [new AmphoraRow { Litres = 40, Wine = "Red" }, new AmphoraRow { Litres = 20 }]));

        var stored = await database.Load<Dhow>(dhow.Id, Token);
        Assert.Equal(("Zephyr", 4, "Oman"), (stored!.Name, stored.Crew, stored.Flag));
        Assert.Equal([(40, "Red"), (20, null)], stored.Amphorae.OrderByDescending(static a => a.Litres).Select(static a => (a.Litres, a.Wine)));
    }

    [Fact]
    public async Task A_null_for_a_required_member_is_refused_under_that_member_and_nothing_is_saved()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Dhow.Create(new DhowDraft("Zephyr", Crew: null)));

        Assert.Equal(["Crew"], Assert.Single(refused.Failures).Fields);
        Assert.Empty(await database.Context.Set<Dhow>().ToListAsync(Token));
    }

    [Fact]
    public async Task An_edit_writes_a_named_row_adds_a_new_one_drops_a_missing_one_and_keeps_what_it_does_not_name()
    {
        await using var database = await StartDatabaseAsync();
        var dhow = await Dhow.Create(new DhowDraft("Zephyr", 4, "Oman", [new AmphoraRow { Litres = 40, Wine = "Red" }, new AmphoraRow { Litres = 20, Wine = "White" }]));
        var red = dhow.Amphorae.Single(static a => a.Wine == "Red");

        await Dhow.Update(dhow.Id, dhow.Version, new DhowEdit(6, [new AmphoraRow { Litres = 60, Wine = "Red", Id = red.Id }, new AmphoraRow { Litres = 10, Wine = "Rosé" }]), Token);

        var stored = (await database.Load<Dhow>(dhow.Id, Token))!;
        Assert.Equal(("Zephyr", 6, "Oman"), (stored.Name, stored.Crew, stored.Flag));
        Assert.Equal(60, stored.Amphorae.Single(a => a.Id == red.Id).Litres);
        Assert.Equal(["Red", "Rosé"], stored.Amphorae.Select(static a => a.Wine!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_edit_with_no_rows_keeps_every_child()
    {
        await using var database = await StartDatabaseAsync();
        var dhow = await Dhow.Create(new DhowDraft("Zephyr", 4, Amphorae: [new AmphoraRow { Litres = 40, Wine = "Red" }, new AmphoraRow { Litres = 20, Wine = "White" }]));

        await Dhow.Update(dhow.Id, dhow.Version, new DhowEdit(5, Amphorae: null), Token);

        var stored = (await database.Load<Dhow>(dhow.Id, Token))!;
        Assert.Equal(5, stored.Crew);
        Assert.Equal(["Red", "White"], stored.Amphorae.Select(static a => a.Wine!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_update_request_read_off_the_aggregate_merges_its_rows_by_id_through_the_opener()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Swift", Masts = 2, Hogsheads = [new() { Litres = 40, Contents = "Rum" }, new() { Litres = 10, Contents = "Water" }] }, Token);
        var request = await Schooner.UpdateRequest.Of(schooner.Id, Token);
        request.Name = "Swifter";
        request.Hogsheads.Single(static h => h.Contents == "Rum").Litres = 60;
        request.Hogsheads.RemoveAll(static h => h.Contents == "Water");
        request.Hogsheads.Add(new() { Litres = 5, Contents = "Tea" });

        var saved = await Schooner.Update(schooner.Id, request, Token);

        var stored = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal(("Swifter", 2), (saved.Name, saved.Version.Value));
        Assert.Equal([("Rum", 60), ("Tea", 5)], stored.Hogsheads.Select(static h => (h.Contents!, h.Litres)).OrderBy(static h => h.Item1, StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_Update_whose_request_says_no_rows_keeps_every_child()
    {
        await using var database = await StartDatabaseAsync();
        var schooner = await Schooner.Create(new() { Name = "Swift", Masts = 2, Hogsheads = [new() { Litres = 40, Contents = "Rum" }, new() { Litres = 10, Contents = "Water" }] }, Token);

        await Schooner.Update(schooner.Id, schooner.Version, new() { Name = "Swifter", Masts = 3 }, Token);

        var stored = (await database.Load<Schooner>(schooner.Id, Token))!;
        Assert.Equal(("Swifter", 3), (stored.Name, stored.Masts));
        Assert.Equal(["Rum", "Water"], stored.Hogsheads.Select(static h => h.Contents!).Order(StringComparer.Ordinal));
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
