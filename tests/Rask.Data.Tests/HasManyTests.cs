using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// HasMany<TChild>: an aggregate's children as one property only it changes — one at a time by its own verbs, and as a
// form's rows by its generated Update — mapped by EF Core as the aggregate's collection, so the save writes exactly what
// changed.
public sealed class HasManyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_generated_Update_writes_the_children_its_rows_name_adds_the_rest_and_lets_go_of_the_unnamed()
    {
        await using var database = await StartDatabaseAsync();
        var (id, a, b, c) = await LoadedAsync();

        await Cargo.Update(id, new() { Ship = "Aurora", Parts = [new() { Hold = "C", Tonnes = 35, Id = c }, new() { Hold = "D", Tonnes = 5 }, new() { Hold = "A", Tonnes = 10, Id = a }] }, Token);

        var stored = (await database.Load<Cargo>(id, Token))!;
        Assert.Equal([("C", 35m), ("D", 5m), ("A", 10m)], stored.Parts.Select(static p => (p.Hold, p.Tonnes)));
        Assert.Equal([c, a], stored.Parts.Where(static p => p.Hold != "D").Select(static p => p.Id));
        Assert.Empty(await database.Context.Set<CargoPart>().AsNoTracking().Where(p => p.Id == b).ToListAsync(Token));
    }

    [Fact]
    public async Task Two_rows_naming_one_child_are_refused_and_the_children_stay()
    {
        await using var database = await StartDatabaseAsync();
        var (id, a, _, _) = await LoadedAsync();

        await Assert.ThrowsAnyAsync<ArgumentException>(() => Cargo.Update(id, new() { Ship = "Aurora", Parts = [new() { Hold = "A", Tonnes = 11, Id = a }, new() { Hold = "A", Tonnes = 12, Id = a }] }, Token));

        var stored = (await database.Load<Cargo>(id, Token))!;
        Assert.Equal([10m, 20m, 30m], stored.Parts.Select(static p => p.Tonnes));
    }

    [Fact]
    public async Task A_new_aggregates_children_are_inserted_and_load_back_into_its_property()
    {
        await using var database = await StartDatabaseAsync();
        var cargo = Cargo.Load("Aurora", [new(null, "A", 10), new(null, "B", 20)]);

        await cargo.Save(cancellationToken: Token);

        var loaded = await database.Load<Cargo>(cargo.Id, Token);
        Assert.Equal(["A", "B"], loaded!.Parts.Select(p => p.Hold).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Children_load_back_in_the_order_the_last_Update_gave_them_whatever_order_their_ids_sort_in()
    {
        await using var database = await StartDatabaseAsync();
        var cargo = Cargo.Load("Aurora", [new(null, "A", 1), new(null, "B", 2), new(null, "C", 3), new(null, "D", 4)]);
        await cargo.Save(cancellationToken: Token);
        var againstTheIds = cargo.Parts.OrderByDescending(static p => p.Id.ToString(), StringComparer.Ordinal).ToList();

        await Cargo.Update(cargo.Id, new() { Ship = "Aurora", Parts = [.. againstTheIds.Select(static p => new Cargo.UpdateRequest.PartsRow { Hold = p.Hold, Tonnes = p.Tonnes, Id = p.Id })] }, Token);
        var loaded = (await database.Load<Cargo>(cargo.Id, Token))!;
        await Cargo.Update(cargo.Id, new() { Ship = "Aurora", Parts = [.. loaded.Parts.Reverse().Select(static p => new Cargo.UpdateRequest.PartsRow { Hold = p.Hold, Tonnes = p.Tonnes, Id = p.Id })] }, Token);
        var reversed = (await database.Load<Cargo>(cargo.Id, Token))!;

        Assert.Equal(againstTheIds.Select(static p => p.Hold), loaded.Parts.Select(static p => p.Hold));
        Assert.Equal(againstTheIds.Select(static p => p.Hold).Reverse(), reversed.Parts.Select(static p => p.Hold));
    }

    [Fact]
    public async Task A_childs_rule_is_refused_under_its_row_in_the_childrens_order()
    {
        await using var database = await StartDatabaseAsync();
        var cargo = Cargo.Load("Aurora", [new(null, "A", 10), new(null, "B", 0)]);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => cargo.Save(cancellationToken: Token));

        Assert.Equal("A part weighs something.", Assert.Single(refused.Errors["Parts[1].Tonnes"]));
    }

    [Fact]
    public async Task A_child_the_aggregate_adds_or_removes_itself_is_inserted_or_deleted_on_save()
    {
        await using var database = await StartDatabaseAsync();
        var cargo = Cargo.Load("Aurora", [new(null, "A", 10)]);
        await cargo.Save(cancellationToken: Token);
        var stored = (await Cargo.Find(cargo.Id, Token))!;

        var stowed = stored.Stow("B", 7);
        var unloaded = stored.Unload(stored.Parts.Single(p => p.Hold == "A"));
        await stored.Save(cancellationToken: Token);

        Assert.True(unloaded);
        var parts = await database.Context.Set<CargoPart>().AsNoTracking().ToListAsync(Token);
        Assert.Equal(stowed.Id, Assert.Single(parts).Id);
    }

    [Fact]
    public async Task A_child_renamed_to_the_name_of_one_removed_in_the_same_save_is_written_after_the_delete()
    {
        await using var database = await StartDatabaseAsync();
        var barge = Barge.Named("Duna", "A", "B");
        await barge.Save(cancellationToken: Token);
        var stored = (await Barge.Find(barge.Id, Token))!;
        var b = stored.Holds.Single(h => h.Name == "B");

        var saved = await Record.ExceptionAsync(() => Barge.Update(barge.Id, new() { Name = "Duna", Holds = [new() { Name = "A", Id = b.Id }] }, Token));

        Assert.Null(saved);
        var holds = await database.Context.Set<BargeHold>().AsNoTracking().ToListAsync(Token);
        var only = Assert.Single(holds);
        Assert.Equal((b.Id, "A"), (only.Id, only.Name));
    }

    [Fact]
    public async Task Children_added_together_and_removed_by_a_match_or_all_at_once_are_written_on_save()
    {
        await using var database = await StartDatabaseAsync();
        var cargo = Cargo.Load("Aurora", [new(null, "A", 10)]);
        await cargo.Save(cancellationToken: Token);
        var stored = (await Cargo.Find(cargo.Id, Token))!;

        stored.StowAll(new(null, "B", 1), new(null, "C", 20));
        var light = stored.UnloadLighterThan(5);
        await stored.Save(cancellationToken: Token);
        var afterMatch = await database.Context.Set<CargoPart>().AsNoTracking().Select(p => p.Hold).ToListAsync(Token);
        var emptied = (await Cargo.Find(cargo.Id, Token))!;
        emptied.UnloadAll();
        await emptied.Save(cancellationToken: Token);

        Assert.Equal(1, light);
        Assert.Equal(["A", "C"], afterMatch.Order(StringComparer.Ordinal));
        Assert.Empty(await database.Context.Set<CargoPart>().AsNoTracking().ToListAsync(Token));
    }

    [Fact]
    public async Task Only_children_declared_in_order_get_a_position_column()
    {
        await using var database = await StartDatabaseAsync();

        var model = database.Context.Model;

        Assert.NotNull(model.FindEntityType(typeof(CargoPart))!.FindProperty(Columns.Position));
        Assert.Null(model.FindEntityType(typeof(BargeHold))!.FindProperty(Columns.Position));
    }

    // A stored cargo of three parts, A, B and C, by their ids.
    private static async Task<(Guid Cargo, Guid A, Guid B, Guid C)> LoadedAsync()
    {
        var cargo = Cargo.Load("Aurora", [new(null, "A", 10), new(null, "B", 20), new(null, "C", 30)]);
        await cargo.Save(cancellationToken: Token);
        return (cargo.Id, cargo.Parts[0].Id, cargo.Parts[1].Id, cargo.Parts[2].Id);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
