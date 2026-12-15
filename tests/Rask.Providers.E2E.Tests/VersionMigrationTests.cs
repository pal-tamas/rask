using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A pallet of an app that once said no <c>IVersioned</c> and no timestamps: it declares nothing still.</summary>
public sealed class PlainPallet : Aggregate<Guid>
{
    private PlainPallet() { } // EF materialization

    public string Label { get; private set; } = "";

    public static PlainPallet Labelled(string label) => new() { Label = label };

    public void Relabel(string label) => Label = label;
}

/// <summary>A pallet of an app that once said <c>IHasTimestamps, IVersioned</c>: it declares its stamps now.</summary>
public sealed class StampedPallet : Aggregate<Guid>
{
    private StampedPallet() { } // EF materialization

    public Timestamp CreatedAt { get; }

    public Timestamp UpdatedAt { get; }

    public string Label { get; private set; } = "";
}

/// <summary>The app before: its pallets had no Version — what Rask mapped for an aggregate that said no IVersioned.</summary>
public sealed class PalletBeforeContext(DbContextOptions<PalletBeforeContext> options) : DbContext(options)
{
    public const string Schema = "rask_version_migration";

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        PalletTables.Map(modelBuilder, Database.IsSqlite()).Ignore(p => p.Version);
}

/// <summary>The app after: every aggregate has a Version.</summary>
public sealed class PalletAfterContext(DbContextOptions<PalletAfterContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => PalletTables.Map(modelBuilder, Database.IsSqlite());
}

internal static class PalletTables
{
    internal static Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<PlainPallet> Map(ModelBuilder modelBuilder, bool sqlite)
    {
        modelBuilder.HasDefaultSchema(sqlite ? null : PalletBeforeContext.Schema);
        var pallet = modelBuilder.Entity<PlainPallet>();
        pallet.ToTable("pallets");
        modelBuilder.Entity<StampedPallet>().ToTable("stamped_pallets");
        modelBuilder.ApplyRaskConventions();
        return pallet;
    }
}

/// <summary>
///     The migration an app sees when every aggregate gets a Version: one that said <c>IVersioned</c> (and declares its stamps
///     now) sees nothing; one that said nothing sees its <c>Version</c> added — and the rows already there start at 1, so a
///     form read before the migration saves, and one read since a save is refused.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class VersionMigrationTests(ProviderLeg leg) : IAsyncLifetime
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
    public async Task Only_the_table_that_had_no_version_gains_one_and_the_stamped_one_keeps_its_shape()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using var before = Before();
        await using var after = After();

        var operations = Differences(before, after);

        var added = Assert.IsType<AddColumnOperation>(Assert.Single(operations));
        Assert.Equal(("pallets", Columns.Version, (object?)1), (added.Table, added.Name, added.DefaultValue));
        Assert.Equal(
            ["CreatedAt", "Id", "Label", "UpdatedAt", "Version"],
            after.Model.FindEntityType(typeof(StampedPallet))!.GetProperties().Select(static p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task The_rows_a_migration_finds_start_at_version_1_and_a_stale_save_is_refused_after()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using (var db = Before())
        {
            db.AddRange(PlainPallet.Labelled("north"), PlainPallet.Labelled("south"));
            await db.SaveChangesAsync(Ct);
        }

        await MigrateAsync();

        await using var after = After();
        Assert.Equal([new RowVersion(1), new RowVersion(1)], await after.Set<PlainPallet>().Select(p => p.Version).ToListAsync(Ct));
        var first = await after.Set<PlainPallet>().SingleAsync(p => p.Label == "north", Ct);
        await using var other = After();
        var stale = await other.Set<PlainPallet>().SingleAsync(p => p.Label == "north", Ct);
        first.Relabel("east");
        await after.SaveChangesAsync(Ct);
        stale.Relabel("west");
        await Assert.ThrowsAnyAsync<DbUpdateConcurrencyException>(() => other.SaveChangesAsync(Ct));
        await using var read = After();
        var stored = await read.Set<PlainPallet>().AsNoTracking().SingleAsync(p => p.Id == first.Id, Ct);
        Assert.Equal(("east", 2), (stored.Label, stored.Version.Value));
    }

    private static IReadOnlyList<MigrationOperation> Differences(DbContext before, DbContext after) =>
        after.GetService<IMigrationsModelDiffer>().GetDifferences(Model(before), Model(after));

    private async Task MigrateAsync()
    {
        await using var before = Before();
        await using var after = After();
        var commands = after.GetService<IMigrationsSqlGenerator>().Generate(Differences(before, after), after.GetService<IDesignTimeModel>().Model);
        await after.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, after.GetService<IRelationalConnection>(), Ct);
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private PalletBeforeContext Before() => leg.Open<PalletBeforeContext>(static o => new PalletBeforeContext(o));

    private PalletAfterContext After() => leg.Open<PalletAfterContext>(static o => new PalletAfterContext(o));
}

public sealed class SqliteVersionMigrationTests() : VersionMigrationTests(ProviderLeg.Sqlite("version-migration"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerVersionMigrationTests() : VersionMigrationTests(ProviderLeg.SqlServer("rask_e2e_version_migration"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresVersionMigrationTests() : VersionMigrationTests(ProviderLeg.Postgres(PalletBeforeContext.Schema));
