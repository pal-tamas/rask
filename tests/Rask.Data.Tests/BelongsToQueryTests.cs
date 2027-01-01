using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A <see cref="BelongsTo{TTarget}" /> wherever an app names one — a column default, a projection's watch, a query's
///     projection, <c>Contains</c>, join and comparison, an <c>ExecuteUpdate</c>'s setters and predicate — read as its column,
///     with no <c>EF.Property</c> in the app.
/// </summary>
public sealed class BelongsToQueryTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_reference_left_unset_takes_the_id_its_column_defaults_to()
    {
        await using var database = await StartAsync();
        database.Context.Add(Jetty.Named("house", Jetty.HouseId));
        var punt = Punt.Named("pearl");

        database.Context.Add(punt);
        await database.Context.SaveChangesAsync(Token);

        await using var read = Db.CreateOwnContext();
        var stored = await read.Set<Punt>().SingleAsync(p => p.Id == punt.Id, Token);
        Assert.Equal(Jetty.HouseId, stored.Home?.Id);
    }

    [Fact]
    public async Task A_required_reference_s_default_id_is_its_column_s_default()
    {
        await using var database = await StartAsync();
        database.Context.Add(Jetty.Named("house", Jetty.HouseId));
        var rowboat = Rowboat.Named("tern");

        database.Context.Add(rowboat);
        await database.Context.SaveChangesAsync(Token);

        await using var read = Db.CreateOwnContext();
        var column = read.Model.FindEntityType(typeof(Rowboat))!.FindProperty("KeptAtId")!;
        var stored = await read.Set<Rowboat>().SingleAsync(d => d.Id == rowboat.Id, Token);
        Assert.Equal((Jetty.HouseId, Jetty.HouseId), (column.GetDefaultValue(), stored.KeptAt.Id));
    }

    [Fact]
    public async Task A_projection_watching_a_reference_raises_its_event_when_the_reference_moves()
    {
        await using var database = await StartAsync();
        var (north, south) = await JettiesAsync(database);
        var punt = Punt.Named("pearl", north);
        database.Context.Add(punt);
        await database.Context.SaveChangesAsync(Token);
        using var events = Events.Fake();

        punt.MoveTo(south);
        await database.Context.SaveChangesAsync(Token);

        Assert.Equal(1, events.Published<PuntsMoved>().Only().Punts);
    }

    [Fact]
    public async Task A_reference_cast_to_its_id_is_its_column_in_a_projection_a_Contains_and_a_join()
    {
        await using var database = await StartAsync();
        var (north, south) = await JettiesAsync(database);
        database.Context.AddRange(Punt.Named("pearl", north), Punt.Named("opal", south), Punt.Named("jet"));
        await database.Context.SaveChangesAsync(Token);
        List<JettyId?> wanted = [north.Id];
        var db = database.Context;

        var ids = await db.Set<Punt>().Where(p => wanted.Contains((JettyId?)p.MooredAt)).Select(p => (JettyId?)p.MooredAt).ToListAsync(Token);
        var joined = await (from p in db.Set<Punt>()
                            join j in db.Set<Jetty>() on (JettyId?)p.MooredAt equals (JettyId?)j.Id
                            orderby j.Name
                            select p.Name + "@" + j.Name).ToListAsync(Token);

        Assert.Equal([(JettyId?)north.Id], ids);
        Assert.Equal(["pearl@north", "opal@south"], joined);
    }

    [Fact]
    public async Task A_set_of_ids_contains_a_reference_as_its_column_over_a_query_or_a_list()
    {
        await using var database = await StartAsync();
        var (north, south) = await JettiesAsync(database);
        database.Context.AddRange(Punt.Named("pearl", north), Punt.Named("opal", south), Punt.Named("jet"));
        await database.Context.SaveChangesAsync(Token);
        var db = database.Context;
        var northern = db.Set<Jetty>().Where(j => j.Name == "north").Select(j => j.Id);
        List<JettyId> southern = [south.Id];

        var queried = await db.Set<Punt>().Where(p => northern.Contains(p.MooredAt)).Select(p => p.Name).ToListAsync(Token);
        var listed = await db.Set<Punt>().Where(p => southern.Contains(p.MooredAt)).Select(p => p.Name).ToListAsync(Token);

        Assert.Equal(["pearl", "opal"], [.. queried, .. listed]);
    }

    [Fact]
    public void A_reference_known_to_be_set_reads_its_plain_id_and_an_unset_one_none()
    {
        var north = Jetty.Named("north");
        var moored = Punt.Named("pearl", north);
        var adrift = Punt.Named("jet");

        JettyId forgiven = moored.MooredAt!.Id;
        JettyId? branched = moored.MooredAt is not null ? moored.MooredAt.Id : null;
        JettyId? none = adrift.MooredAt?.Id;

        Assert.Equal((north.Id, (JettyId?)north.Id, (JettyId?)null), (forgiven, branched, none));
    }

    [Fact]
    public async Task Two_references_of_the_query_s_rows_compare_as_their_columns()
    {
        await using var database = await StartAsync();
        var (north, south) = await JettiesAsync(database);
        database.Context.AddRange(Punt.Named("pearl", north, previous: north), Punt.Named("opal", north, previous: south), Punt.Named("jet", south));
        await database.Context.SaveChangesAsync(Token);
        var db = database.Context;

        var stayed = await db.Set<Punt>().Where(p => p.Previous == p.MooredAt).Select(p => p.Name).ToListAsync(Token);
        var shared = await db.Set<Punt>()
            .Where(p => db.Set<Punt>().Any(o => o.Id != p.Id && o.MooredAt == p.MooredAt))
            .OrderBy(p => p.Name).Select(p => p.Name).ToListAsync(Token);

        Assert.Equal(["pearl"], stayed);
        Assert.Equal(["opal", "pearl"], shared);
    }

    // What only the query can read, the row another one points at: the ids it matches are read first, and the statement names them.
    [Fact]
    public async Task A_set_write_runs_over_what_a_query_finds_by_the_rows_referred_to()
    {
        await using var database = await StartAsync();
        var (north, south) = await JettiesAsync(database);
        database.Context.AddRange(Punt.Named("pearl", north), Punt.Named("opal", south), Punt.Named("jet"));
        await database.Context.SaveChangesAsync(Token);
        var named = (await Jetty.Where(j => j.Id == north.Id).Single(Token)).Name;

        var changed = await Punt.Where(p => p.MooredAt!.Name == named).ExecuteUpdate(s => s.SetProperty(p => p.Name, "found"), Token);
        var deleted = await Punt.Where(p => p.MooredAt == south.Id).ExecuteDelete(Token);

        Assert.Equal((1, 1), (changed, deleted));
        await using var read = Db.CreateOwnContext();
        Assert.Equal(["found", "jet"], await read.Set<Punt>().OrderBy(p => p.Name).Select(p => p.Name).ToListAsync(Token));
    }

    [Fact]
    public async Task ExecuteUpdate_sets_a_reference_to_an_id_or_another_reference_and_ExecuteDelete_matches_none()
    {
        await using var database = await StartAsync();
        var (north, south) = await JettiesAsync(database);
        database.Context.AddRange(Punt.Named("pearl", north), Punt.Named("opal"), Punt.Named("jet"));
        await database.Context.SaveChangesAsync(Token);

        var moored = await Punt.Where(p => p.MooredAt == null && p.Name == "opal").ExecuteUpdate(s => s.SetProperty(p => p.MooredAt, south.Id), Token);
        var copied = await Punt.Where(p => p.MooredAt != null).ExecuteUpdate(s => s.SetProperty(p => p.Previous, p => p.MooredAt), Token);
        var deleted = await Punt.Where(p => p.MooredAt == null).ExecuteDelete(Token);

        Assert.Equal((1, 2, 1), (moored, copied, deleted));
        await using var read = Db.CreateOwnContext();
        var punts = await read.Set<Punt>().OrderBy(p => p.Name).ToListAsync(Token);
        (string, JettyId?, JettyId?)[] expected = [("opal", south.Id, south.Id), ("pearl", north.Id, north.Id)];
        Assert.Equal(expected, punts.Select(p => (p.Name, p.MooredAt?.Id, p.Previous?.Id)));
    }

    private static async Task<(Jetty North, Jetty South)> JettiesAsync(TestDatabase database)
    {
        var (north, south) = (Jetty.Named("north"), Jetty.Named("south"));
        database.Context.AddRange(Jetty.Named("house", Jetty.HouseId), north, south);
        await database.Context.SaveChangesAsync(Token);
        return (north, south);
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
