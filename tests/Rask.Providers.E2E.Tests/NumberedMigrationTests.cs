using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A parcel as an older version of the app kept it: numbered by nothing.</summary>
public sealed class LedgerParcel
{
    public Guid Id { get; set; }

    public string? Shelf { get; set; }

    public int Hour { get; set; }

    public bool Merged { get; set; }

    public Guid? FillId { get; set; }

    public int? Sequence { get; set; }

    public static LedgerParcel At(string? shelf, int hour, int? sequence, bool merged = false) =>
        new() { Id = Guid.NewGuid(), Shelf = shelf, Hour = hour, Sequence = sequence, Merged = merged };

    public static LedgerParcel PartOf(LedgerParcel fill, int hour) =>
        new() { Id = Guid.NewGuid(), Shelf = fill.Shelf, Hour = hour, FillId = fill.Id };
}

/// <summary>
///     The same row once the app numbers it — a type of its own, so the numbering a save keeps never reaches the older
///     version's saves of the same table.
/// </summary>
public sealed class NumberedLedgerParcel
{
    public Guid Id { get; set; }

    public string? Shelf { get; set; }

    public int Hour { get; set; }

    public bool Merged { get; set; }

    public Guid? FillId { get; set; }

    public int? Sequence { get; set; }
}

/// <summary>A share distributed from a parcel, which leaves that parcel out of its shelf's count.</summary>
public sealed class LedgerShare
{
    public Guid Id { get; set; }

    public Guid FromId { get; set; }
}

/// <summary>The app before: the parcels with no numbering.</summary>
public sealed class LedgerBeforeContext(DbContextOptions<LedgerBeforeContext> options) : DbContext(options)
{
    public const string Schema = "rask_numbered_migration";

    protected override void OnModelCreating(ModelBuilder modelBuilder) => LedgerTables.Map<LedgerParcel>(modelBuilder, Database.IsSqlite());
}

/// <summary>The app after: the parcels numbered at their shelf by hour, a merged or shared one left out, a part its fill's.</summary>
public sealed class LedgerNumberedContext(DbContextOptions<LedgerNumberedContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        LedgerTables.Map<NumberedLedgerParcel>(modelBuilder, Database.IsSqlite());
        modelBuilder.Entity<NumberedLedgerParcel>()
            .Numbered(f => f.Sequence, within: f => f.Shelf, by: f => new { f.Hour, f.Id }, skip: f => f.Merged)
            .Same(f => f.FillId)
            .SkipWhen<LedgerShare, Guid>((f, shares) => shares.Any(s => s.FromId == f.Id), s => s.FromId);
    }
}

internal static class LedgerTables
{
    internal static void Map<TParcel>(ModelBuilder modelBuilder, bool sqlite)
        where TParcel : class
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : LedgerBeforeContext.Schema);
        modelBuilder.Entity<LedgerShare>(b => b.ToTable("ledger_shares"));
        modelBuilder.Entity<TParcel>(b =>
        {
            b.ToTable("ledger_parcels");
            b.Property<Guid>("Id").ValueGeneratedNever();
        });
    }
}

/// <summary>
///     A numbering declared on a table that has rows is numbered by the migration that brings it, on every provider, in the
///     SQL the provider's Rask generator writes: every row once, by the rules a save numbers by, only the changed written.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class NumberedMigrationParityTests(ProviderLeg leg) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Recreate(db);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (leg.Available)
        {
            await using var db = Before();
            await leg.Drop(db);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Every_row_is_numbered_once_a_part_its_fill_s_number_and_a_left_out_row_none()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        var rows = await SeedAsync();

        await MigrateAsync();

        await using var after = After();
        var stored = await after.Set<NumberedLedgerParcel>().AsNoTracking().ToDictionaryAsync(static f => f.Id, static f => f.Sequence, Ct);
        Assert.Equal([1, null, 2, 2, null, null, 1], rows.Select(f => stored[f.Id]));
    }

    [Fact]
    public async Task The_numbering_step_run_again_changes_no_row()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await SeedAsync();
        await MigrateAsync();

        await using var after = After();
        // PostgreSQL's generator opens every migration with the collations it needs; the numbering is the one UPDATE.
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(
            [NumberedMigration.Numbering("ledger_parcels", after.Database.IsSqlite() ? null : LedgerBeforeContext.Schema, "Sequence")],
            after.GetService<IDesignTimeModel>().Model);
        var numbering = Assert.Single(commands, static c => c.CommandText.Contains("rask_counted", StringComparison.Ordinal));
        var changed = await after.Database.ExecuteSqlRawAsync(numbering.CommandText, Ct);

        Assert.Equal(0, changed);
    }

    // A number where none belongs (merged, shared, in no group), none where one does (a part stored NULL), one out of place.
    private async Task<LedgerParcel[]> SeedAsync()
    {
        await using var db = Before();
        var first = LedgerParcel.At("a", hour: 8, sequence: 5);
        var merged = LedgerParcel.At("a", hour: 9, sequence: 2, merged: true);
        var fill = LedgerParcel.At("a", hour: 10, sequence: null);
        var part = LedgerParcel.PartOf(fill, hour: 11);
        var shared = LedgerParcel.At("a", hour: 7, sequence: 1);
        var nowhere = LedgerParcel.At(null, hour: 6, sequence: 3);
        var other = LedgerParcel.At("b", hour: 12, sequence: 9);
        LedgerParcel[] rows = [first, merged, fill, part, shared, nowhere, other];
        db.AddRange(rows);
        db.Add(new LedgerShare { Id = Guid.NewGuid(), FromId = shared.Id });
        await db.SaveChangesAsync(Ct);
        return rows;
    }

    private async Task MigrateAsync()
    {
        await using var before = Before();
        await using var after = After();
        var operations = after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));
        // PostgreSQL's generator opens every migration with the collations it needs; the numbering is the one UPDATE.
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(operations, after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private LedgerBeforeContext Before() => leg.Open<LedgerBeforeContext>(static o => new LedgerBeforeContext(o));

    private LedgerNumberedContext After() => leg.Open<LedgerNumberedContext>(static o => new LedgerNumberedContext(o));
}

public sealed class SqliteNumberedMigrationParityTests() : NumberedMigrationParityTests(ProviderLeg.Sqlite("numbered-migration"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerNumberedMigrationParityTests() : NumberedMigrationParityTests(ProviderLeg.SqlServer("rask_e2e_numbered_migration"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresNumberedMigrationParityTests() : NumberedMigrationParityTests(ProviderLeg.Postgres(LedgerBeforeContext.Schema));
