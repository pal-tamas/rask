using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A bin of an app that soft-deleted it once: it is archived now.</summary>
public sealed class RetiredBin : Aggregate<Guid>
{
    private RetiredBin() { } // EF materialization

    public Moment? ArchivedAt { get; }

    public new void Archive() => base.Archive();

    public new void Restore() => base.Restore();

    public string Label { get; private set; } = "";
}

/// <summary>The bins' table as the app's snapshot holds it from before: a <c>DeletedAt</c> its soft delete stamped.</summary>
public sealed class SoftDeletedBinRow
{
    public Guid Id { get; set; }

    public string Label { get; set; } = "";

    public int Version { get; set; } = 1;

    public Moment? DeletedAt { get; set; }
}

/// <summary>The app before: soft delete.</summary>
public sealed class SoftDeletedBinContext(DbContextOptions<SoftDeletedBinContext> options) : DbContext(options)
{
    public const string Schema = "rask_archived_at_rename";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        var bin = modelBuilder.Entity<SoftDeletedBinRow>().ToTable("bins");
        ValueObjectColumn.MapMoment(bin.Property(r => r.DeletedAt));
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The app after: the archive that replaces it.</summary>
public sealed class RetiredBinContext(DbContextOptions<RetiredBinContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : SoftDeletedBinContext.Schema);
        modelBuilder.Entity<RetiredBin>().ToTable("bins");
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>
///     The migration an app sees when its soft delete becomes an archive and no snapshot retired the <c>DeletedAt</c> first,
///     on every provider: the <c>ArchivedAt</c> is added and the stamps copied into it before the <c>DeletedAt</c> is
///     dropped, so a row its soft delete stamped is archived after the migration, still hidden, and one it did not is not.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class ArchivedAtRenameMigrationTests(ProviderLeg leg) : IAsyncLifetime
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
    public async Task The_ArchivedAt_is_added_the_stamps_copied_into_it_and_only_then_the_DeletedAt_dropped()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using var before = Before();
        await using var after = After();

        var operations = Differences(before, after);

        Assert.Equal(3, operations.Count);
        var added = Assert.IsType<AddColumnOperation>(operations[0]);
        var dropped = Assert.IsType<DropColumnOperation>(operations[2]);
        Assert.Equal(("bins", "ArchivedAt"), (added.Table, added.Name));
        Assert.StartsWith("UPDATE ", Assert.IsType<SqlOperation>(operations[1]).Sql, StringComparison.Ordinal);
        Assert.Equal(("bins", "DeletedAt"), (dropped.Table, dropped.Name));
    }

    [Fact]
    public async Task A_row_the_soft_delete_stamped_is_archived_after_the_migration_and_one_it_did_not_is_not()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        var deletedAt = new Moment(new DateTime(2026, 3, 1, 8, 30, 0, DateTimeKind.Utc));
        await using (var db = Before())
        {
            db.AddRange(new SoftDeletedBinRow { Id = Guid.NewGuid(), Label = "gone", DeletedAt = deletedAt },
                new SoftDeletedBinRow { Id = Guid.NewGuid(), Label = "kept" });
            await db.SaveChangesAsync(Ct);
        }

        await MigrateAsync();

        await using var after = After();
        var bins = await after.Set<RetiredBin>().AsNoTracking().OrderBy(b => b.Label).Select(b => new { b.Label, b.ArchivedAt }).ToListAsync(Ct);
        Assert.Equal([("gone", (Moment?)deletedAt), ("kept", null)], bins.Select(static b => (b.Label, b.ArchivedAt)));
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

    private SoftDeletedBinContext Before() => leg.Open<SoftDeletedBinContext>(static o => new SoftDeletedBinContext(o));

    private RetiredBinContext After() => leg.Open<RetiredBinContext>(static o => new RetiredBinContext(o));
}

public sealed class SqliteArchivedAtRenameMigrationTests() : ArchivedAtRenameMigrationTests(ProviderLeg.Sqlite("archived-at-rename"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerArchivedAtRenameMigrationTests() : ArchivedAtRenameMigrationTests(ProviderLeg.SqlServer("rask_e2e_archived_at_rename"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresArchivedAtRenameMigrationTests() : ArchivedAtRenameMigrationTests(ProviderLeg.Postgres(SoftDeletedBinContext.Schema));
