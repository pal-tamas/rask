using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>A key of an app that soft-deleted it once and keeps no row now: every delete is a real one.</summary>
public sealed class DroppedKey : Aggregate<Guid>
{
    private DroppedKey() { } // EF materialization

    public string Label { get; private set; } = "";

    public new void Delete() => base.Delete();
}

/// <summary>The keys' table as the app's snapshot holds it from before: a <c>DeletedAt</c> its soft delete stamped.</summary>
public sealed class SoftDeletedKeyRow
{
    public Guid Id { get; set; }

    public string Label { get; set; } = "";

    public int Version { get; set; } = 1;

    public Moment? DeletedAt { get; set; }
}

/// <summary>The app before: soft delete.</summary>
public sealed class SoftDeletedKeyContext(DbContextOptions<SoftDeletedKeyContext> options) : DbContext(options)
{
    public const string Schema = "rask_dropped_soft_delete";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        var key = modelBuilder.Entity<SoftDeletedKeyRow>().ToTable("keys");
        ValueObjectColumn.MapMoment(key.Property(r => r.DeletedAt));
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The app after: no soft delete, no archive.</summary>
public sealed class DroppedKeyContext(DbContextOptions<DroppedKeyContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : SoftDeletedKeyContext.Schema);
        modelBuilder.Entity<DroppedKey>().ToTable("keys");
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>
///     The migration an app sees when a soft-deleting table keeps no row any more, on every provider: the rows its
///     <c>DeletedAt</c> stamped are deleted before the column is dropped, so a row deleted before the upgrade does not come
///     back after it — Rask.Auth's signed-out sessions and removed passkeys among them.
/// </summary>
/// <param name="leg">The provider.</param>
public abstract class DroppedSoftDeleteMigrationTests(ProviderLeg leg) : IAsyncLifetime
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
    public async Task The_stamped_rows_are_deleted_before_the_DeletedAt_column_is_dropped()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using var before = Before();
        await using var after = After();

        var operations = Differences(before, after);

        var delete = Assert.IsType<SqlOperation>(operations[0]);
        Assert.StartsWith("DELETE FROM ", delete.Sql, StringComparison.Ordinal);
        Assert.Contains("IS NOT NULL", delete.Sql, StringComparison.Ordinal);
        Assert.Contains(operations, static o => o is DropColumnOperation { Table: "keys", Name: "DeletedAt" });
    }

    [Fact]
    public async Task A_row_the_soft_delete_stamped_is_gone_after_the_migration_and_one_it_did_not_is_kept()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using (var db = Before())
        {
            db.AddRange(new SoftDeletedKeyRow { Id = Guid.NewGuid(), Label = "removed", DeletedAt = new Moment(new DateTime(2026, 3, 1, 8, 30, 0, DateTimeKind.Utc)) },
                new SoftDeletedKeyRow { Id = Guid.NewGuid(), Label = "kept" });
            await db.SaveChangesAsync(Ct);
        }

        await MigrateAsync();

        await using var after = After();
        var keys = await after.Set<DroppedKey>().AsNoTracking().Select(static k => k.Label).ToListAsync(Ct);
        Assert.Equal(["kept"], keys);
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

    private SoftDeletedKeyContext Before() => leg.Open<SoftDeletedKeyContext>(static o => new SoftDeletedKeyContext(o));

    private DroppedKeyContext After() => leg.Open<DroppedKeyContext>(static o => new DroppedKeyContext(o));
}

public sealed class SqliteDroppedSoftDeleteMigrationTests() : DroppedSoftDeleteMigrationTests(ProviderLeg.Sqlite("dropped-soft-delete"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerDroppedSoftDeleteMigrationTests() : DroppedSoftDeleteMigrationTests(ProviderLeg.SqlServer("rask_e2e_dropped_soft_delete"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresDroppedSoftDeleteMigrationTests() : DroppedSoftDeleteMigrationTests(ProviderLeg.Postgres(SoftDeletedKeyContext.Schema));
