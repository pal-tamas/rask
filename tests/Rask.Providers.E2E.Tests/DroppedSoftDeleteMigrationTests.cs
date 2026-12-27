using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Providers.E2E.Tests;

/// <summary>Rask.Auth's passkeys table, as it is after soft delete retired: every delete is a real one.</summary>
public sealed class DroppedKey : Aggregate<Guid>
{
    private DroppedKey() { } // EF materialization

    public string Label { get; private set; } = "";

    public new void Delete() => base.Delete();
}

/// <summary>An app's own table that soft-deleted once and keeps no row now: what comes back is the app's to decide.</summary>
public sealed class DroppedAppKey : Aggregate<Guid>
{
    private DroppedAppKey() { } // EF materialization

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

/// <summary>The app's own table from before, its soft delete's stamp beside it.</summary>
public sealed class SoftDeletedAppKeyRow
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
        var key = modelBuilder.Entity<SoftDeletedKeyRow>().ToTable("auth_passkeys");
        ValueObjectColumn.MapMoment(key.Property(r => r.DeletedAt));
        var own = modelBuilder.Entity<SoftDeletedAppKeyRow>().ToTable("app_keys");
        ValueObjectColumn.MapMoment(own.Property(r => r.DeletedAt));
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The app after: no soft delete, no archive.</summary>
public sealed class DroppedKeyContext(DbContextOptions<DroppedKeyContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : SoftDeletedKeyContext.Schema);
        modelBuilder.Entity<DroppedKey>().ToTable("auth_passkeys");
        modelBuilder.Entity<DroppedAppKey>().ToTable("app_keys");
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>
///     The migration an app sees when a soft-deleting table keeps no row any more and no snapshot retired its stamp first,
///     on every provider: on Rask.Auth's own tables the rows its <c>DeletedAt</c> stamped are deleted before the column is
///     dropped, so a passkey removed before the upgrade does not come back after it; on an app's own table the migration
///     fails while such a row is left, saying to archive or delete it — Rask deletes none of an app's rows.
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
    public async Task Rask_s_stamped_rows_are_deleted_before_its_DeletedAt_is_dropped_and_an_app_s_table_is_guarded()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using var before = Before();
        await using var after = After();

        var operations = Differences(before, after).ToList();

        var steps = operations.OfType<SqlOperation>().ToList();
        Assert.Equal(2, steps.Count);
        var delete = Assert.Single(steps, static o => o.Sql.StartsWith("DELETE FROM ", StringComparison.Ordinal));
        var guard = Assert.Single(steps, static o => o.Sql.Contains("still holds rows its soft delete hid", StringComparison.Ordinal));
        Assert.Contains("auth_passkeys", delete.Sql, StringComparison.Ordinal);
        Assert.Contains("app_keys", guard.Sql, StringComparison.Ordinal);
        Assert.True(operations.IndexOf(delete) < operations.FindIndex(static o => o is DropColumnOperation { Table: "auth_passkeys", Name: "DeletedAt" }));
        Assert.True(operations.IndexOf(guard) < operations.FindIndex(static o => o is DropColumnOperation { Table: "app_keys", Name: "DeletedAt" }));
    }

    [Fact]
    public async Task A_removed_passkey_is_gone_after_the_migration_and_an_app_s_live_row_is_kept()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using (var db = Before())
        {
            db.AddRange(new SoftDeletedKeyRow { Id = Guid.NewGuid(), Label = "removed", DeletedAt = new Moment(new DateTime(2026, 3, 1, 8, 30, 0, DateTimeKind.Utc)) },
                new SoftDeletedKeyRow { Id = Guid.NewGuid(), Label = "kept" });
            db.Add(new SoftDeletedAppKeyRow { Id = Guid.NewGuid(), Label = "app's" });
            await db.SaveChangesAsync(Ct);
        }

        await MigrateAsync();

        await using var after = After();
        Assert.Equal(["kept"], await after.Set<DroppedKey>().AsNoTracking().Select(static k => k.Label).ToListAsync(Ct));
        Assert.Equal(["app's"], await after.Set<DroppedAppKey>().AsNoTracking().Select(static k => k.Label).ToListAsync(Ct));
    }

    [Fact]
    public async Task An_app_s_row_its_soft_delete_hid_fails_the_migration_saying_what_to_do_and_Rask_deletes_none_of_it()
    {
        Assert.SkipUnless(leg.Available, leg.SkipReason);
        await using (var db = Before())
        {
            db.Add(new SoftDeletedAppKeyRow { Id = Guid.NewGuid(), Label = "hidden", DeletedAt = new Moment(new DateTime(2026, 3, 1, 8, 30, 0, DateTimeKind.Utc)) });
            await db.SaveChangesAsync(Ct);
        }

        var refused = await Record.ExceptionAsync(MigrateAsync);

        Assert.NotNull(refused);
        Assert.Contains("still holds rows its soft delete hid", refused.ToString(), StringComparison.Ordinal);
        await using var still = Before();
        Assert.Equal(["hidden"], await still.Set<SoftDeletedAppKeyRow>().AsNoTracking().Select(static k => k.Label).ToListAsync(Ct));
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
