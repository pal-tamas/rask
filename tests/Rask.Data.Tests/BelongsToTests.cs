using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests;

// BelongsTo<T>: a reference to another aggregate the row holds by id — one column, read and written through the entity's
// indexer, read through the other aggregate's read face by Include, and never loaded, tracked or saved as part of this one.
public sealed class BelongsToTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_reference_is_the_id_it_was_given_and_nothing_without_one()
    {
        var excavator = NewExcavator("Liebherr", quarry: null);

        var dig = NewDig(excavator.Id, 12m);

        Assert.Equal(excavator.Id, dig.Excavator.Id);
        Assert.Null(dig.DumpedAt);
        Assert.Null(dig.DumpedAt?.Id);
        Assert.Equal(dig.Excavator, NewDig(excavator.Id, 3m).Excavator);
    }

    [Fact]
    public void A_reference_is_made_of_a_typed_id_of_an_aggregate_or_of_nothing()
    {
        var excavator = NewExcavator("Liebherr", quarry: null);
        ExcavatorId? none = null;
        Excavator? nobody = null;

        BelongsTo<Excavator> fromId = excavator.Id;
        BelongsTo<Excavator>? fromNullableId = (ExcavatorId?)excavator.Id;
        BelongsTo<Excavator> fromAggregate = excavator;
        BelongsTo<Excavator>? fromNone = none;
        BelongsTo<Excavator>? fromNobody = nobody;

        Assert.Equal(excavator.Id, fromId.Id);
        Assert.Equal(excavator.Id, fromNullableId?.Id);
        Assert.Equal(fromId, fromAggregate);
        Assert.Null(fromNone);
        Assert.Null(fromNobody);
    }

    [Fact]
    public void A_typed_id_compares_with_the_reference_holding_it()
    {
        var excavator = NewExcavator("Liebherr", quarry: null);
        var dig = NewDig(excavator.Id, 12m);
        ExcavatorId? none = null;

        var same = dig.Excavator == excavator.Id;
        var other = dig.Excavator != ExcavatorId.Create();
        var empty = dig.DumpedAt == null;

        Assert.True(same);
        Assert.True(other);
        Assert.True(empty);
        Assert.False(dig.Excavator == none);
        Assert.True(excavator.Id == dig.Excavator);
        Assert.False(excavator.Id != dig.Excavator);
        Assert.False(none == dig.Excavator);
    }

    [Fact]
    public async Task A_reference_is_written_as_its_column_and_read_back_from_it()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        var dig = NewDig(excavator.Id, 12m);
        dig.Dump(quarry);
        await dig.Save(cancellationToken: Token);
        database.Context.ChangeTracker.Clear();

        var stored = (await database.Context.Set<Dig>().FirstAsync(d => d.Id == dig.Id, Token))!;
        var untracked = await database.Context.Set<Dig>().AsNoTracking().FirstAsync(d => d.Id == dig.Id, Token);

        Assert.Equal(excavator.Id, stored.Excavator.Id);
        Assert.Equal(quarry.Id, stored.DumpedAt?.Id);
        Assert.Equal(quarry.Id, untracked.DumpedAt?.Id);
    }

    [Fact]
    public async Task Changing_a_reference_saves_its_column_alone_and_an_unchanged_one_saves_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        var dig = NewDig(excavator.Id, 12m);
        await dig.Save(cancellationToken: Token);
        var context = database.Context;
        context.ChangeTracker.Clear();
        var loaded = await context.Set<Dig>().FirstAsync(d => d.Id == dig.Id, Token);

        var untouched = context.ChangeTracker.HasChanges();
        loaded.Dump(quarry);
        var changed = context.Entry(loaded).Property("DumpedAtId").IsModified || context.ChangeTracker.HasChanges();
        await context.SaveChangesAsync(Token);
        context.ChangeTracker.Clear();

        Assert.False(untouched);
        Assert.True(changed);
        Assert.Equal(quarry.Id, (await context.Set<Dig>().FirstAsync(d => d.Id == dig.Id, Token)).DumpedAt?.Id);
    }

    [Fact]
    public async Task Reload_and_SetValues_write_the_row_back_into_the_reference()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        var dig = NewDig(excavator.Id, 12m);
        dig.Dump(quarry);
        await dig.Save(cancellationToken: Token);
        var context = database.Context;
        context.ChangeTracker.Clear();
        var loaded = await context.Set<Dig>().FirstAsync(d => d.Id == dig.Id, Token);

        await context.Database.ExecuteSqlRawAsync("UPDATE digs SET dumped_at_id = NULL", Token);
        await context.Entry(loaded).ReloadAsync(Token);
        var reloaded = loaded.DumpedAt;
        context.Entry(loaded).CurrentValues.SetValues(new Dictionary<string, object?> { ["DumpedAtId"] = quarry.Id });
        var set = loaded.DumpedAt?.Id;

        Assert.Null(reloaded);
        Assert.Equal(quarry.Id, set);
    }

    [Fact]
    public async Task A_query_of_the_aggregate_compares_a_reference_with_an_id_or_with_nothing()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        var dumped = NewDig(excavator.Id, 1m);
        dumped.Dump(quarry);
        await dumped.Save(cancellationToken: Token);
        await NewDig(excavator.Id, 2m).Save(cancellationToken: Token);
        var id = excavator.Id;
        var set = database.Context.Set<Dig>();

        var byExcavator = await set.CountAsync(d => d.Excavator == id, Token);
        var byOther = await set.CountAsync(d => d.Excavator != id, Token);
        var undumped = await set.CountAsync(d => d.DumpedAt == null, Token);
        var dumpedHere = await set.CountAsync(d => d.DumpedAt != null && d.Excavator == excavator.Id, Token);
        var idFirst = await set.CountAsync(d => id == d.Excavator, Token);
        var otherIdFirst = await set.CountAsync(d => id != d.Excavator, Token);
        var dumpedHereIdFirst = await set.CountAsync(d => quarry.Id == d.DumpedAt, Token);

        Assert.Equal((2, 0, 1, 1), (byExcavator, byOther, undumped, dumpedHere));
        Assert.Equal((2, 0, 1), (idFirst, otherIdFirst, dumpedHereIdFirst));
    }

    [Fact]
    public async Task A_query_of_the_read_face_compares_a_navigation_with_an_id_as_its_column()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        var dumped = NewDig(excavator.Id, 1m);
        dumped.Dump(quarry);
        await dumped.Save(cancellationToken: Token);
        await NewDig(excavator.Id, 2m).Save(cancellationToken: Token);
        var id = excavator.Id;

        var byExcavator = await Dig.Count(d => d.Excavator == id, Token);
        var byOther = await Dig.Count(d => d.Excavator != id, Token);
        var dumpedHere = await Dig.Where(d => quarry.Id == d.DumpedAt).Select(d => d.Tonnes);
        var undumped = await Dig.Count(d => d.DumpedAt == null, Token);
        var sameAsColumn = await Dig.Count(d => d.ExcavatorId == id, Token);
        var idFirst = await Dig.Count(d => id == d.Excavator, Token);
        var otherIdFirst = await Dig.Count(d => id != d.Excavator, Token);

        Assert.Equal((2, 0, 1, 2), (byExcavator, byOther, undumped, sameAsColumn));
        Assert.Equal((2, 0), (idFirst, otherIdFirst));
        Assert.Equal([1m], dumpedHere);
    }

    [Fact]
    public async Task A_read_face_row_is_the_row_an_id_names_in_memory()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        await NewDig(excavator.Id, 1m).Save(cancellationToken: Token);

        var row = await Dig.Include(d => d.Excavator).First(Token);

        Assert.True(row.Excavator == excavator.Id);
        Assert.False(row.Excavator != excavator.Id);
        Assert.False(row.DumpedAt == quarry.Id);
        Assert.True(excavator.Id == row.Excavator);
        Assert.False(excavator.Id != row.Excavator);
        Assert.False(quarry.Id == row.DumpedAt);
    }

    [Fact]
    public async Task Include_and_ThenInclude_load_the_aggregate_referred_to_and_its_own_reference()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        await NewDig(excavator.Id, 12m).Save(cancellationToken: Token);

        var plain = await Dig.All.First(Token);
        var row = await Dig.Include(d => d.Excavator).ThenInclude(e => e.Quarry).First(Token);

        Assert.Null(plain.Excavator);
        Assert.Equal("Liebherr", row.Excavator.Make);
        Assert.Equal(quarry.Id, row.Excavator.Quarry!.Id);
        Assert.Equal("Gánt", row.Excavator.Quarry.Name);
    }

    [Fact]
    public async Task ThenInclude_after_the_rows_that_point_here_loads_a_reference_of_each()
    {
        await using var database = await StartDatabaseAsync();
        var (quarry, excavator) = await SeedAsync();
        var dig = NewDig(excavator.Id, 12m);
        dig.Dump(quarry);
        await dig.Save(cancellationToken: Token);

        var row = await Excavator.Include(e => e.Digs).ThenInclude(d => d.DumpedAt).First(Token);

        Assert.Equal("Gánt", Assert.Single(row.Digs).DumpedAt!.Name);
    }

    [Fact]
    public async Task Loading_and_saving_an_aggregate_never_tracks_the_one_it_refers_to()
    {
        await using var database = await StartDatabaseAsync();
        var (_, excavator) = await SeedAsync();
        var dig = NewDig(excavator.Id, 12m);
        await dig.Save(cancellationToken: Token);
        var context = database.Context;

        var loaded = await context.Set<Dig>().FirstAsync(d => d.Id == dig.Id, Token);

        Assert.Equal(excavator.Id, loaded.Excavator.Id);
        Assert.Empty(context.ChangeTracker.Entries<Excavator>());
    }

    [Fact]
    public async Task A_reference_to_a_row_that_does_not_exist_is_refused_by_the_store_under_the_reference()
    {
        await using var database = await StartDatabaseAsync();
        var orphan = NewDig(ExcavatorId.Create(), 1m);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => orphan.Save(cancellationToken: Token));

        Assert.Equal(["No such excavator."], refused.Errors["Excavator"]);
        Assert.IsType<DbUpdateException>(refused.InnerException);
    }

    // The internal factories alone: built, not saved. Their generated entries (which save) take a token, so a test method
    // calling the factories by name reads to xUnit as a call that drops one.
    private static Excavator NewExcavator(string make, Quarry? quarry) => Excavator.Made(make, quarry);

    private static Dig NewDig(ExcavatorId excavator, decimal tonnes) => Dig.By(excavator, tonnes);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    private static async Task<(Quarry Quarry, Excavator Excavator)> SeedAsync()
    {
        var quarry = Quarry.Named("Gánt");
        await quarry.Save(cancellationToken: Token);
        var excavator = NewExcavator("Liebherr", quarry);
        await excavator.Save(cancellationToken: Token);
        return (quarry, excavator);
    }
}
