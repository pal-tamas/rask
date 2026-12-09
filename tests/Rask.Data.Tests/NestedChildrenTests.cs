using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// Children edited from a form, as Rails' accepts_nested_attributes_for: Set(rows) writes each row onto the child its Id
// names, adds the rest and lets go of the unnamed; a child's own ChangeRules() and DeletionRules() are asked as a save
// changes or lets go of it, under its row; two rows of one save that a unique index keeps apart are told under the later.
public sealed class NestedChildrenTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Set_writes_each_row_onto_the_child_its_id_names_adds_the_rest_and_lets_go_of_the_unnamed()
    {
        var cabinet = Cabinet.Of("Hall", new(null, "Top", 4), new(null, "Middle", 6), new(null, "Bottom", 8));
        var (top, middle, bottom) = (cabinet.Shelves[0], cabinet.Shelves[1], cabinet.Shelves[2]);

        cabinet.Arrange([new(bottom.Id, "Floor", 8), new(null, "Hat", 2), new(top.Id, "Top", 3)]);

        Assert.Equal([bottom, cabinet.Shelves[1], top], cabinet.Shelves);
        Assert.Equal([("Floor", 8), ("Hat", 2), ("Top", 3)], cabinet.Shelves.Select(static s => (s.Label, s.Slots)));
        Assert.DoesNotContain(middle, cabinet.Shelves);
        Assert.NotEqual(Guid.Empty, cabinet.Shelves[1].Id);
    }

    [Fact]
    public void Set_with_a_factory_makes_a_new_child_through_it_and_writes_a_kept_one_from_its_row()
    {
        var cabinet = Cabinet.Of("Hall", new ShelfRow(null, "Top", 4));
        var top = cabinet.Shelves[0];

        var set = cabinet.ArrangeLabelled([new(top.Id, "Upper", 5), new(null, "Hat", 2)]);

        Assert.Equal(("Upper", 5), (top.Label, top.Slots));
        Assert.Equal("Hall Hat", Assert.Single(set.Added).Label);
        Assert.Equal([top], set.Changed);
    }

    [Fact]
    public void A_row_naming_a_member_the_child_has_not_is_refused_and_the_children_stay()
    {
        var cabinet = Cabinet.Of("Hall", new ShelfRow(null, "Top", 4));
        var top = cabinet.Shelves[0];

        var refused = Assert.Throws<ArgumentException>(() => cabinet.Paint([new(top.Id, "Red")]));

        Assert.Contains("ShelfColourRow.Colour", refused.Message, StringComparison.Ordinal);
        Assert.Equal([top], cabinet.Shelves);
    }

    [Fact]
    public async Task A_set_of_a_loaded_aggregate_updates_the_kept_child_in_place_inserts_the_new_and_deletes_the_unnamed()
    {
        await using var database = await StartDatabaseAsync();
        var cabinet = Cabinet.Of("Hall", new(null, "Top", 4), new(null, "Bottom", 8));
        await cabinet.Save(cancellationToken: Token);
        var stored = (await Cabinet.Find(cabinet.Id, Token))!;
        var (top, bottom) = (stored.Shelves.Single(s => s.Label == "Top"), stored.Shelves.Single(s => s.Label == "Bottom"));

        stored.Arrange([new(top.Id, "Top", 5), new(null, "Hat", 2)]);
        await stored.Save(cancellationToken: Token);

        var shelves = await database.Context.Set<CabinetShelf>().AsNoTracking().ToListAsync(Token);
        Assert.Equal([("Hat", 2), ("Top", 5)], shelves.Select(static s => (s.Label, s.Slots)).Order());
        Assert.Contains(shelves, s => s.Id == top.Id);
        Assert.DoesNotContain(shelves, s => s.Id == bottom.Id);
    }

    [Fact]
    public async Task A_childs_change_rules_refuse_a_change_of_a_sealed_shelf_under_its_row()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var stored = (await Cabinet.Find(sealedOne.Cabinet, Token))!;
        stored.Arrange([new(sealedOne.Top, "Top", 4), new(sealedOne.Bottom, "Bottom", 9)]);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        Assert.Equal(CabinetShelf.SealedStaysAsItIs, Assert.Single(refused.Errors["Shelves[1]"]));
        Assert.Equal(8, (await database.Context.Set<CabinetShelf>().AsNoTracking().SingleAsync(s => s.Id == sealedOne.Bottom, Token)).Slots);
    }

    [Fact]
    public async Task A_childs_change_rules_let_through_what_they_allow_and_a_kept_child_left_as_it_was()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var stored = (await Cabinet.Find(sealedOne.Cabinet, Token))!;
        stored.Arrange([new(sealedOne.Top, "Top", 7), new(sealedOne.Bottom, "Bottom", 8)]);
        await stored.Save(cancellationToken: Token);

        Assert.Equal(7, (await database.Context.Set<CabinetShelf>().AsNoTracking().SingleAsync(s => s.Id == sealedOne.Top, Token)).Slots);
    }

    [Fact]
    public async Task A_childs_deletion_rules_refuse_letting_go_of_a_sealed_shelf_under_the_collection()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var stored = (await Cabinet.Find(sealedOne.Cabinet, Token))!;
        stored.Arrange([new(sealedOne.Top, "Top", 4)]);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        Assert.Equal(CabinetShelf.SealedStaysIn, Assert.Single(refused.Errors["Shelves"]));
        Assert.Equal(2, await database.Context.Set<CabinetShelf>().CountAsync(Token));
    }

    [Fact]
    public async Task A_dry_run_tells_what_a_childs_change_and_deletion_rules_would_refuse()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var changed = await Cabinet.DryRunArrange(sealedOne.Cabinet, [new(sealedOne.Top, "Top", 4), new(sealedOne.Bottom, "Bottom", 9)], Token);
        var removed = await Cabinet.DryRunArrange(sealedOne.Cabinet, [new(sealedOne.Top, "Top", 4)], Token);

        Assert.Equal(["Shelves[1]"], Assert.Single(changed).Fields);
        Assert.Equal(["Shelves"], Assert.Single(removed).Fields);
    }

    [Fact]
    public async Task Two_rows_of_one_save_with_one_label_are_told_under_the_later_row_by_a_dry_run_and_by_the_save()
    {
        await using var database = await StartDatabaseAsync();
        var cabinet = Cabinet.Of("Hall", new ShelfRow(null, "Top", 4));
        await cabinet.Save(cancellationToken: Token);
        ShelfRow[] rows = [new(null, "Hat", 1), new(cabinet.Shelves[0].Id, "Top", 4), new(null, "Shoe", 2), new(null, "Hat", 3)];

        var failures = await Cabinet.DryRunArrange(cabinet.Id, rows, Token);
        var stored = (await Cabinet.Find(cabinet.Id, Token))!;
        stored.Arrange(rows);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => stored.Save(cancellationToken: Token));

        var failure = Assert.Single(failures);
        Assert.Equal(Cabinet.LabelTaken, failure.Message);
        Assert.Contains("Shelves[3].Label", failure.Fields);
        Assert.All(failure.Fields, static f => Assert.StartsWith("Shelves[3].", f, StringComparison.Ordinal));
        Assert.Equal(Cabinet.LabelTaken, Assert.Single(refused.Errors["Shelves[3].Label"]));
        Assert.DoesNotContain(refused.Errors.Keys, static k => k.StartsWith("Shelves[0]", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_generated_update_request_carries_the_children_as_rows_and_saves_them_by_id()
    {
        await using var database = await StartDatabaseAsync();
        var pantry = await Pantry.Create("Larder", [new PantryJarRow("Rice", 900), new PantryJarRow("Flour", 1000)], Token);
        var rice = pantry.Jars.Single(static j => j.Label == "Rice");

        var request = await Pantry.UpdateRequest.Of(pantry.Id, Token);
        var read = request.Jars.Select(static r => (r.Id, r.Label)).ToList();
        request.Jars.RemoveAll(static r => r.Label == "Flour");
        request.Jars.Single(static r => r.Label == "Rice").Grams = 400;
        request.Jars.Add(new() { Label = "Salt", Grams = 100 });
        await Pantry.Update(pantry.Id, request, Token);

        Assert.Contains((rice.Id, "Rice"), read.Select(static r => (r.Id ?? Guid.Empty, r.Label!)));
        var jars = await database.Context.Set<PantryJar>().AsNoTracking().ToListAsync(Token);
        Assert.Equal([("Rice", 400), ("Salt", 100)], jars.Select(static j => (j.Label, j.Grams)).Order());
        Assert.Contains(jars, j => j.Id == rice.Id);
    }

    // A cabinet of two shelves, the bottom one sealed.
    private async Task<(Guid Cabinet, Guid Top, Guid Bottom)> SealedAsync()
    {
        var cabinet = Cabinet.Of("Hall", new(null, "Top", 4), new(null, "Bottom", 8));
        await cabinet.Save(cancellationToken: Token);
        var stored = (await Cabinet.Find(cabinet.Id, Token))!;
        var (top, bottom) = (stored.Shelves.Single(s => s.Label == "Top").Id, stored.Shelves.Single(s => s.Label == "Bottom").Id);
        stored.Seal(bottom);
        await stored.Save(cancellationToken: Token);
        return (cabinet.Id, top, bottom);
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
