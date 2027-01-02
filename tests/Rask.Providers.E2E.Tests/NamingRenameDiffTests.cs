using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Rask.Data.Tests.NamingShapes;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     The migration an existing app gets once Rask names its model: from EF Core's names and a few stated by hand to
///     Rask's own, nothing is dropped and nothing added — every table, column, index and constraint is renamed.
/// </summary>
/// <remarks>Proved without a server: the differ compares two models, and a model needs a provider but no connection.</remarks>
public sealed class NamingRenameDiffTests
{
    private const string OfflineSqlServer = "Server=(local);Database=rask_model_only;Trusted_Connection=True";
    private const string OfflinePostgres = "Host=localhost;Database=rask_model_only";

    [Fact]
    public void On_sqlite_the_next_migration_only_renames()
    {
        using var legacy = new LegacyNamedContext(new DbContextOptionsBuilder<LegacyNamedContext>().UseRaskSqliteAt("Data Source=:memory:").Options);
        using var named = new RaskNamedContext(new DbContextOptionsBuilder<RaskNamedContext>().UseRaskSqliteAt("Data Source=:memory:").Options);

        var operations = Differences(legacy, named);

        Assert.All(operations, o => Assert.Contains(o.GetType(), SqliteRenames));
        Assert.Contains(operations, o => o is RenameTableOperation { Name: "Parcel", NewName: "parcels" });
        Assert.Contains(operations, o => o is RenameColumnOperation { Name: "shelfId", NewName: "shelf_id" });
        Assert.Contains(operations, o => o is RenameColumnOperation { Name: "Id", NewName: "Id_rask_renamed" });
        Assert.Contains(operations, o => o is RenameColumnOperation { Name: "Id_rask_renamed", NewName: "id" });
    }

    [Fact]
    public void On_sql_server_the_next_migration_only_renames_and_renames_each_constraint_in_place()
    {
        using var legacy = new LegacyNamedContext(new DbContextOptionsBuilder<LegacyNamedContext>().UseRaskSqlServerAt(OfflineSqlServer).Options);
        using var named = new RaskNamedContext(new DbContextOptionsBuilder<RaskNamedContext>().UseRaskSqlServerAt(OfflineSqlServer).Options);

        var operations = Differences(legacy, named);
        var sql = operations.OfType<SqlOperation>().Select(static s => s.Sql).ToList();

        Assert.All(operations, o => Assert.Contains(o.GetType(), Renames));
        Assert.Contains("EXEC sp_rename N'[Parcel_pkey]', N'pk_parcels', N'OBJECT';", sql);
        Assert.Contains(sql, s => Renamed(s, "sp_rename N'[FK_Parcel_Shelf", "N'fk_parcels_shelf_id', N'OBJECT'"));
        Assert.Contains(sql, s => Renamed(s, "sp_rename N'[AK_Shelf_Number]'", "N'uq_shelves_number', N'OBJECT'"));
        Assert.Contains(sql, s => s.Contains("c.name = N'flagged'", StringComparison.Ordinal) && s.Contains("N'df_parcels_flagged', N'OBJECT'", StringComparison.Ordinal));
    }

    [Fact]
    public void On_postgresql_the_next_migration_only_renames_and_renames_each_constraint_in_place()
    {
        using var legacy = new LegacyNamedContext(new DbContextOptionsBuilder<LegacyNamedContext>().UseRaskPostgresAt(OfflinePostgres).Options);
        using var named = new RaskNamedContext(new DbContextOptionsBuilder<RaskNamedContext>().UseRaskPostgresAt(OfflinePostgres).Options);

        var operations = Differences(legacy, named);
        var sql = operations.OfType<SqlOperation>().Select(static s => s.Sql).ToList();

        Assert.All(operations, o => Assert.Contains(o.GetType(), Renames));
        Assert.Contains("ALTER TABLE parcels RENAME CONSTRAINT \"Parcel_pkey\" TO pk_parcels;", sql);
        Assert.Contains(sql, s => Renamed(s, "ALTER TABLE parcels RENAME CONSTRAINT \"FK_Parcel_Shelf", "TO fk_parcels_shelf_id;"));
        Assert.Contains(operations, o => o is RenameIndexOperation { Name: "Parcel_createdAt_idx", NewName: "ix_parcels_created_at" });
    }

    [Fact]
    public void Going_back_to_the_old_names_is_renames_too()
    {
        using var legacy = new LegacyNamedContext(new DbContextOptionsBuilder<LegacyNamedContext>().UseRaskPostgresAt(OfflinePostgres).Options);
        using var named = new RaskNamedContext(new DbContextOptionsBuilder<RaskNamedContext>().UseRaskPostgresAt(OfflinePostgres).Options);

        var operations = Differences(named, legacy);

        Assert.All(operations, o => Assert.Contains(o.GetType(), Renames));
        Assert.NotEmpty(operations);
    }

    private static readonly Type[] SqliteRenames = [typeof(RenameTableOperation), typeof(RenameColumnOperation), typeof(RenameIndexOperation)];

    private static readonly Type[] Renames =
        [typeof(RenameTableOperation), typeof(RenameColumnOperation), typeof(RenameIndexOperation), typeof(SqlOperation)];

    private static bool Renamed(string sql, string from, string to) =>
        sql.Contains(from, StringComparison.Ordinal) && sql.Contains(to, StringComparison.Ordinal);

    private static List<MigrationOperation> Differences(DbContext from, DbContext to) =>
        [.. to.GetService<IMigrationsModelDiffer>().GetDifferences(
            from.GetService<IDesignTimeModel>().Model.GetRelationalModel(),
            to.GetService<IDesignTimeModel>().Model.GetRelationalModel())];
}
