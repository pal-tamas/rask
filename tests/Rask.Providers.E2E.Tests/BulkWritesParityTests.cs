using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Providers.E2E.Tests;

/// <summary>A month a ledger's slips are filed into: once closed, they stay.</summary>
public sealed class SlipMonth : Aggregate<int>
{
    private SlipMonth() { } // EF materialization

    public string Name { get; private set; } = "";

    public bool Closed { get; private set; }

    public static SlipMonth Open(string name) => new() { Name = name };
}

/// <summary>A slip with a label of its own, filed into a month: what the writes over many rows are held to.</summary>
public sealed class Slip : Aggregate<int>, IHasTimestamps, IVersioned, IDeletable
{
    public const string LabelTaken = "That label is taken.";

    private Slip() { } // EF materialization

    public int Month { get; private set; }

    public string Label { get; private set; } = "";

    public int Litres { get; private set; }

    public static Slip Into(int month, string label, int litres) => new() { Month = month, Label = label, Litres = litres };

    public void Pour(int litres) => Litres = litres;

    public static void Configure(EntityTypeBuilder<Slip> builder)
    {
        builder.HasIndex(s => s.Label).IsUnique(LabelTaken);
        builder.LockedBy(s => s.Month, (SlipMonth m) => m.Closed, m => $"{m.Name} is closed.");
    }
}

public sealed class SlipDbContext(DbContextOptions<SlipDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_bulk_writes";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<SlipMonth>();
        modelBuilder.Entity<Slip>(Slip.Configure);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     <c>UpdateWhere</c>, <c>DeleteWhere</c> and <c>UpdateEach</c>: the set statement keeps its stamps and asks its locks.
///     The statements are EF Core's and the rules Rask's, the same on every provider, so this runs on SQLite alone.
/// </summary>
public abstract class BulkWritesParityTests(ProviderLeg leg) : SlipParityTests(leg)
{
    [Fact]
    public async Task DeleteWhere_deletes_an_open_months_slips_and_refuses_a_closed_ones()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        var closed = await MonthAsync("March", close: false);
        await SlipsAsync(Slip.Into(open, "a1", 1), Slip.Into(open, "a2", 2), Slip.Into(closed, "m1", 3));
        await CloseAsync(closed);

        var (deleted, refused) = await OnTheSurface(async () =>
            (await Slip.DeleteWhere(s => s.Month == open, Ct),
             await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Slip.DeleteWhere(s => s.Month == closed, Ct))));

        await using var db = Open();
        Assert.Equal(2, deleted);
        Assert.Equal("March is closed.", Assert.Single(refused.Failures).Message);
        Assert.Equal(["m1"], await db.Set<Slip>().Select(s => s.Label).ToListAsync(Ct));
    }

    [Fact]
    public async Task UpdateWhere_bumps_the_version_and_refuses_a_move_into_a_closed_month()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        var closed = await MonthAsync("March", close: true);
        await SlipsAsync(Slip.Into(open, "a1", 1));

        var refused = await OnTheSurface(async () =>
        {
            await Slip.UpdateWhere(s => s.Label == "a1", s => s.SetProperty(x => x.Litres, 9), Ct);
            return await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
                Slip.UpdateWhere(s => s.Label == "a1", s => s.SetProperty(x => x.Month, closed), Ct));
        });

        await using var db = Open();
        var stored = await db.Set<Slip>().SingleAsync(Ct);
        Assert.Equal((9, 1, open), (stored.Litres, stored.Version, stored.Month));
        Assert.Equal(["Month"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task UpdateEach_saves_each_slip_through_its_method()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        await SlipsAsync(Slip.Into(open, "a1", 1), Slip.Into(open, "a2", 2));

        var updated = await OnTheSurface(() => Slip.UpdateEach(s => s.Month == open, s => s.Pour(s.Litres * 10), batchSize: 1, Ct));

        await using var db = Open();
        Assert.Equal(2, updated);
        Assert.Equal([10, 20], await db.Set<Slip>().OrderBy(s => s.Label).Select(s => s.Litres).ToListAsync(Ct));
    }
}

/// <summary>
///     An <c>Import</c> that meets a unique index sets the row aside and saves the rest of its batch — on every provider,
///     because the refusal is each server's own error, translated, and PostgreSQL ends a transaction at its first error.
/// </summary>
public abstract class ImportViolationParityTests(ProviderLeg leg) : SlipParityTests(leg)
{
    [Fact]
    public async Task Import_sets_aside_a_row_the_unique_index_refuses_and_saves_the_rest_of_its_batch()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        await SlipsAsync(Slip.Into(open, "a1", 1));
        (string Label, int Litres)[] rows = [("b1", 1), ("a1", 2), ("b2", 3)];

        var result = await OnTheSurface(() => Slip.Import(
            rows, row => Slip.Into(open, row.Label, row.Litres), static o => o.OnInvalid = ImportFailure.Collect, Ct));

        await using var db = Open();
        Assert.Equal((2, 1), (result.Inserted, Assert.Single(result.Failures).Index));
        Assert.Equal([Slip.LabelTaken], result.Failures[0].Refusal.Errors["Label"]);
        Assert.Equal(["a1", "b1", "b2"], await db.Set<Slip>().OrderBy(s => s.Label).Select(s => s.Label).ToListAsync(Ct));
    }
}

/// <summary>
///     <c>FindOrCreate</c> that loses the race to create: the unique index refuses its insert, and the caller is handed the
///     row that won — on every provider, because the refusal is each server's own error and PostgreSQL ends a transaction
///     at it, so the match is read again in a fresh one.
/// </summary>
public abstract class FindOrCreateParityTests(ProviderLeg leg) : SlipParityTests(leg)
{
    [Fact]
    public async Task Two_callers_that_create_at_once_both_get_the_slip_that_won()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        Slip? rival = null;

        var mine = await OnTheSurface(() => Slip.FindOrCreate(s => s.Label == "a1", async () =>
        {
            (rival, _) = await Slip.FindOrCreate(s => s.Label == "a1", () => Slip.Into(open, "a1", 1), Ct);
            return Slip.Into(open, "a1", 2);
        }, Ct));

        await using var db = Open();
        Assert.Equal((rival!.Id, 1, false), (mine.Row.Id, mine.Row.Litres, mine.Created));
        Assert.Equal(1, await db.Set<Slip>().CountAsync(Ct));
    }

    [Fact]
    public async Task A_found_slip_is_handed_back_and_none_is_written()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        await SlipsAsync(Slip.Into(open, "a1", 1));

        var (found, created) = await OnTheSurface(() => Slip.FindOrCreate(s => s.Label == "a1", () => Slip.Into(open, "a1", 2), Ct));

        await using var db = Open();
        Assert.Equal((1, 0, false), (found.Litres, found.Version, created));
        Assert.Equal(1, await db.Set<Slip>().CountAsync(Ct));
    }
}

/// <summary>
///     The generated <c>CreateOrUpdate</c> and <c>FindOrCreate</c> by a unique key that lose the race to create: the index
///     refuses the insert — each server's own error, PostgreSQL ending the transaction at it — and the key is read again in
///     a fresh one, so the update runs once on the row that won, or that row is handed back.
/// </summary>
public abstract class CreateOrUpdateParityTests(ProviderLeg leg) : SlipParityTests(leg)
{
    [Fact]
    public async Task A_caller_that_loses_the_race_to_create_updates_the_slip_that_won()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        var updates = 0;

        var (mine, created) = await OnTheSurface(() => Slip.CreateOrUpdate("a1", create: async () =>
        {
            await Slip.CreateOrUpdate("a1", create: () => Slip.Into(open, "a1", 1), update: _ => { }, Ct);
            return Slip.Into(open, "a1", 2);
        }, update: s =>
        {
            updates++;
            s.Pour(9);
        }, Ct));

        await using var db = Open();
        Assert.Equal((false, 1, 9), (created, updates, mine.Litres));
        Assert.Equal(9, await db.Set<Slip>().Select(s => s.Litres).SingleAsync(Ct));
    }

    [Fact]
    public async Task A_found_slip_is_updated_and_saved()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        await SlipsAsync(Slip.Into(open, "a1", 1));

        var (found, created) = await OnTheSurface(() =>
            Slip.CreateOrUpdate("a1", create: () => Slip.Into(open, "a1", 2), update: s => s.Pour(5), Ct));

        await using var db = Open();
        Assert.Equal((false, 1), (created, found.Version));
        Assert.Equal(5, await db.Set<Slip>().Select(s => s.Litres).SingleAsync(Ct));
    }

    [Fact]
    public async Task Find_or_create_by_the_key_hands_a_caller_that_loses_the_race_the_slip_that_won()
    {
        RequireServer();
        var open = await MonthAsync("April", close: false);
        Slip? rival = null;

        var (mine, created) = await OnTheSurface(() => Slip.FindOrCreate("a1", create: async () =>
        {
            (rival, _) = await Slip.FindOrCreate("a1", create: () => Slip.Into(open, "a1", 1), Ct);
            return Slip.Into(open, "a1", 2);
        }, Ct));

        await using var db = Open();
        Assert.Equal((false, rival!.Id, 1), (created, mine.Id, mine.Litres));
        Assert.Equal(1, await db.Set<Slip>().CountAsync(Ct));
    }
}

/// <summary>The slips and their months on one leg, and the writes on the type pointed at it.</summary>
public abstract class SlipParityTests(ProviderLeg leg) : ParityTests<SlipDbContext>(leg)
{
    private protected override SlipDbContext Open() => Leg.Open<SlipDbContext>(o => new SlipDbContext(o));

    private protected async Task<int> MonthAsync(string name, bool close)
    {
        await using var db = Open();
        var month = SlipMonth.Open(name);
        db.Add(month);
        await db.SaveChangesAsync(Ct);
        if (close)
        {
            await CloseAsync(month.Id);
        }

        return month.Id;
    }

    private protected async Task CloseAsync(int month)
    {
        await using var db = Open();
        await db.Set<SlipMonth>().Where(m => m.Id == month).ExecuteUpdateAsync(s => s.SetProperty(m => m.Closed, true), Ct);
    }

    private protected async Task SlipsAsync(params Slip[] slips)
    {
        await using var db = Open();
        db.AddRange(slips);
        await db.SaveChangesAsync(Ct);
    }
}

// Db.Configure is process-wide, so the SQLite legs run in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteBulkWritesParityTests() : BulkWritesParityTests(ProviderLeg.Sqlite("bulk-writes"));

[Collection(SqlServerCollection.Name)]
public sealed class SqliteImportViolationParityTests() : ImportViolationParityTests(ProviderLeg.Sqlite("import-violation"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerImportViolationParityTests() : ImportViolationParityTests(ProviderLeg.SqlServer("rask_e2e_import_violation"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresImportViolationParityTests() : ImportViolationParityTests(ProviderLeg.Postgres(SlipDbContext.Schema));

[Collection(SqlServerCollection.Name)]
public sealed class SqliteFindOrCreateParityTests() : FindOrCreateParityTests(ProviderLeg.Sqlite("find-or-create"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerFindOrCreateParityTests() : FindOrCreateParityTests(ProviderLeg.SqlServer("rask_e2e_find_or_create"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresFindOrCreateParityTests() : FindOrCreateParityTests(ProviderLeg.Postgres(SlipDbContext.Schema));

[Collection(SqlServerCollection.Name)]
public sealed class SqliteCreateOrUpdateParityTests() : CreateOrUpdateParityTests(ProviderLeg.Sqlite("create-or-update"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerCreateOrUpdateParityTests() : CreateOrUpdateParityTests(ProviderLeg.SqlServer("rask_e2e_create_or_update"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresCreateOrUpdateParityTests() : CreateOrUpdateParityTests(ProviderLeg.Postgres(SlipDbContext.Schema));
