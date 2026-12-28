using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// Children edited from a form, as Rails' accepts_nested_attributes_for: the generated Update writes each row onto the child
// its Id names, adds the rest and lets go of the unnamed; a child's own Updating(changed) and Deleting() are asked as a
// save changes or lets go of it, under its row; two rows of one save that a unique index keeps apart are told under the
// later.
public sealed class NestedChildrenTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_Update_writes_each_row_onto_the_child_its_id_names_adds_the_rest_and_lets_go_of_the_unnamed()
    {
        await using var database = await StartDatabaseAsync();
        var cabinet = Cabinet.Of("Hall", ("Top", 4), ("Middle", 6), ("Bottom", 8));
        await cabinet.Save(cancellationToken: Token);
        var (top, middle, bottom) = (cabinet.Shelves[0].Id, cabinet.Shelves[1].Id, cabinet.Shelves[2].Id);

        await Cabinet.Update(cabinet.Id, new() { Name = "Hall", Shelves = [new() { Label = "Floor", Slots = 8, Sealed = false, Id = bottom }, new() { Label = "Hat", Slots = 2, Sealed = false }, new() { Label = "Top", Slots = 3, Sealed = false, Id = top }] }, Token);

        var shelves = await database.Context.Set<CabinetShelf>().AsNoTracking().ToListAsync(Token);
        Assert.Equal([("Floor", 8), ("Hat", 2), ("Top", 3)], shelves.Select(static s => (s.Label, s.Slots)).Order());
        Assert.Equal(("Floor", 8), shelves.Where(s => s.Id == bottom).Select(static s => (s.Label, s.Slots)).Single());
        Assert.Equal(("Top", 3), shelves.Where(s => s.Id == top).Select(static s => (s.Label, s.Slots)).Single());
        Assert.DoesNotContain(shelves, s => s.Id == middle);
    }

    [Fact]
    public async Task A_childs_change_rules_refuse_a_change_of_a_sealed_shelf_under_its_row()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cabinet.Update(sealedOne.Cabinet, new() { Name = "Hall", Shelves = [new() { Label = "Top", Slots = 4, Sealed = false, Id = sealedOne.Top }, new() { Label = "Bottom", Slots = 9, Sealed = true, Id = sealedOne.Bottom }] }, Token));

        Assert.Equal(CabinetShelf.SealedStaysAsItIs, Assert.Single(refused.Errors["Shelves[1]"]));
        Assert.Equal(8, (await database.Context.Set<CabinetShelf>().AsNoTracking().SingleAsync(s => s.Id == sealedOne.Bottom, Token)).Slots);
    }

    [Fact]
    public async Task A_childs_change_rules_let_through_what_they_allow_and_a_kept_child_left_as_it_was()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        await Cabinet.Update(sealedOne.Cabinet, new() { Name = "Hall", Shelves = [new() { Label = "Top", Slots = 7, Sealed = false, Id = sealedOne.Top }, new() { Label = "Bottom", Slots = 8, Sealed = true, Id = sealedOne.Bottom }] }, Token);

        Assert.Equal(7, (await database.Context.Set<CabinetShelf>().AsNoTracking().SingleAsync(s => s.Id == sealedOne.Top, Token)).Slots);
    }

    [Fact]
    public async Task A_childs_deletion_rules_refuse_letting_go_of_a_sealed_shelf_under_the_collection()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cabinet.Update(sealedOne.Cabinet, new() { Name = "Hall", Shelves = [new() { Label = "Top", Slots = 4, Sealed = false, Id = sealedOne.Top }] }, Token));

        Assert.Equal(CabinetShelf.SealedStaysIn, Assert.Single(refused.Errors["Shelves"]));
        Assert.Equal(2, await database.Context.Set<CabinetShelf>().CountAsync(Token));
    }

    [Fact]
    public async Task A_dry_run_tells_what_a_childs_change_and_deletion_rules_would_refuse()
    {
        await using var database = await StartDatabaseAsync();
        var sealedOne = await SealedAsync();

        var changed = await Cabinet.DryRunUpdate(
            sealedOne.Cabinet, "Hall", [new CabinetShelfRow { Label = "Top", Slots = 4, Sealed = false, Id = sealedOne.Top }, new CabinetShelfRow { Label = "Bottom", Slots = 9, Sealed = true, Id = sealedOne.Bottom }], Token);
        var removed = await Cabinet.DryRunUpdate(sealedOne.Cabinet, "Hall", [new CabinetShelfRow { Label = "Top", Slots = 4, Sealed = false, Id = sealedOne.Top }], Token);

        Assert.Equal(["Shelves[1]"], Assert.Single(changed).Fields);
        Assert.Equal(["Shelves"], Assert.Single(removed).Fields);
    }

    [Fact]
    public async Task Two_rows_of_one_save_with_one_label_are_told_under_the_later_row_by_a_dry_run_and_by_the_save()
    {
        await using var database = await StartDatabaseAsync();
        var cabinet = Cabinet.Of("Hall", ("Top", 4));
        await cabinet.Save(cancellationToken: Token);
        CabinetShelfRow[] rows =
        [
            new() { Label = "Hat", Slots = 1, Sealed = false },
            new() { Label = "Top", Slots = 4, Sealed = false, Id = cabinet.Shelves[0].Id },
            new() { Label = "Shoe", Slots = 2, Sealed = false },
            new() { Label = "Hat", Slots = 3, Sealed = false },
        ];

        var failures = await Cabinet.DryRunUpdate(cabinet.Id, "Hall", rows, Token);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cabinet.Update(cabinet.Id, new()
        {
            Name = "Hall",
            Shelves = [.. rows.Select(static r => new Cabinet.UpdateRequest.ShelvesRow { Label = r.Label, Slots = r.Slots, Sealed = r.Sealed, Id = r.Id })],
        }, Token));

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
        var pantry = await Pantry.Create(new() { Name = "Larder", Jars = [new() { Label = "Rice", Grams = 900 }, new() { Label = "Flour", Grams = 1000 }] }, Token);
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
    private static async Task<(Guid Cabinet, Guid Top, Guid Bottom)> SealedAsync()
    {
        var cabinet = Cabinet.Of("Hall", ("Top", 4), ("Bottom", 8));
        await cabinet.Save(cancellationToken: Token);
        var stored = (await Cabinet.Find(cabinet.Id, Token))!;
        var (top, bottom) = (stored.Shelves.Single(s => s.Label == "Top").Id, stored.Shelves.Single(s => s.Label == "Bottom").Id);
        stored.Seal(bottom);
        await stored.Save(cancellationToken: Token);
        return (cabinet.Id, top, bottom);
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
