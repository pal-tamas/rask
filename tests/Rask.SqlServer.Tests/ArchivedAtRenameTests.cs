using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;

namespace Rask.SqlServer.Tests;

/// <summary>A crate's table as a retired soft delete left it: the stamp it set.</summary>
public sealed class SoftDeletedCrate
{
    public int Id { get; set; }

    public DateTime? DeletedAt { get; set; }

    public DateTime Removed { get; set; }
}

/// <summary>The crate after: the archive that replaced the soft delete.</summary>
public sealed class ArchivedCrate
{
    public int Id { get; set; }

    public DateTime? ArchivedAt { get; set; }

    public DateTimeOffset? Archived { get; set; }
}

/// <summary>
///     The first migration on SQL Server after a soft delete became an archive, read without a server, where no snapshot
///     retired the <c>DeletedAt</c> first: the differ UseRaskSqlServer registers adds the <c>ArchivedAt</c>, copies the
///     stamps into it and only then drops the <c>DeletedAt</c>, so a row deleted before is archived after. The run against
///     a server is Rask.Providers.E2E.Tests' ArchivedAtRenameMigrationTests.
/// </summary>
public sealed class ArchivedAtRenameTests
{
    private static readonly IServiceProvider Services = new ConfigurationServices(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void A_nullable_DeletedAt_dropped_beside_an_ArchivedAt_added_is_copied_into_it_before_it_goes()
    {
        var operations = Differences(
            b => b.Entity<SoftDeletedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Removed); }),
            b => b.Entity<ArchivedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Archived); }));

        Assert.Equal(3, operations.Count);
        var added = Assert.IsType<AddColumnOperation>(operations[0]);
        var dropped = Assert.IsType<DropColumnOperation>(operations[2]);
        Assert.Equal(("crates", "ArchivedAt"), (added.Table, added.Name));
        Assert.Equal(
            "UPDATE [crates] SET [ArchivedAt] = [DeletedAt] WHERE [DeletedAt] IS NOT NULL;",
            Assert.IsType<SqlOperation>(operations[1]).Sql);
        Assert.Equal(("crates", "DeletedAt"), (dropped.Table, dropped.Name));
    }

    [Fact]
    public void A_snake_case_deleted_at_is_copied_into_the_archived_at_of_the_type_the_archive_stores()
    {
        var operations = Differences(
            b => b.Entity<SoftDeletedCrate>(e =>
            {
                e.ToTable("crates");
                e.Property(c => c.DeletedAt).HasColumnName("deleted_at");
                e.Ignore(c => c.Removed);
            }),
            b => b.Entity<ArchivedCrate>(e =>
            {
                e.ToTable("crates");
                e.Ignore(c => c.ArchivedAt);
                e.Property(c => c.Archived).HasColumnName("archived_at");
            }));

        var added = Assert.IsType<AddColumnOperation>(operations[0]);
        Assert.Equal(("archived_at", "datetimeoffset", true), (added.Name, added.ColumnType, added.IsNullable));
        Assert.Equal(
            "UPDATE [crates] SET [archived_at] = [deleted_at] WHERE [deleted_at] IS NOT NULL;",
            Assert.IsType<SqlOperation>(operations[1]).Sql);
        Assert.Equal("deleted_at", Assert.IsType<DropColumnOperation>(operations[2]).Name);
    }

    [Fact]
    public void A_DeletedAt_that_is_not_nullable_is_no_soft_deletes_stamp_and_is_dropped()
    {
        var operations = Differences(
            b => b.Entity<SoftDeletedCrate>(e =>
            {
                e.ToTable("crates");
                e.Ignore(c => c.DeletedAt);
                e.Property(c => c.Removed).HasColumnName("DeletedAt");
            }),
            b => b.Entity<ArchivedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Archived); }));

        Assert.DoesNotContain(operations, static o => o is RenameColumnOperation or SqlOperation);
        Assert.Single(operations.OfType<DropColumnOperation>(), static d => d.Name == "DeletedAt");
        Assert.Single(operations.OfType<AddColumnOperation>(), static a => a.Name == "ArchivedAt");
    }

    [Fact]
    public void A_DeletedAt_dropped_from_a_table_that_keeps_no_archive_is_guarded_and_never_copied_into_another_s()
    {
        var operations = Differences(
            b =>
            {
                b.Entity<SoftDeletedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Removed); });
                b.Entity<ArchivedCrate>(e => { e.ToTable("pallets"); e.Ignore(c => c.ArchivedAt); e.Ignore(c => c.Archived); });
            },
            b =>
            {
                b.Entity<SoftDeletedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.DeletedAt); e.Ignore(c => c.Removed); });
                b.Entity<ArchivedCrate>(e => { e.ToTable("pallets"); e.Ignore(c => c.Archived); });
            }).ToList();

        var guard = Assert.Single(operations.OfType<SqlOperation>());
        Assert.StartsWith("IF EXISTS (SELECT 1 FROM [crates] WHERE [DeletedAt] IS NOT NULL) THROW 50000, N'crates still holds rows its soft delete hid", guard.Sql, StringComparison.Ordinal);
        Assert.True(operations.IndexOf(guard) < operations.FindIndex(static o => o is DropColumnOperation { Table: "crates", Name: "DeletedAt" }));
        Assert.Single(operations.OfType<AddColumnOperation>(), static a => (a.Table, a.Name) == ("pallets", "ArchivedAt"));
    }

    private static IReadOnlyList<MigrationOperation> Differences(Action<ModelBuilder> before, Action<ModelBuilder> after)
    {
        using var from = new CrateContext(Options(), before);
        using var to = new CrateContext(Options(), after);
        return to.GetService<IMigrationsModelDiffer>().GetDifferences(Model(from), Model(to));
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private static DbContextOptions<CrateContext> Options() =>
        new DbContextOptionsBuilder<CrateContext>().UseRaskSqlServer(Services).ReplaceService<IModelCacheKeyFactory, PerInstanceModels>().Options;

    // Each context its own model: the two sides of a test, and each test, map the crates differently.
    private sealed class PerInstanceModels : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (context, designTime);
    }

    private sealed class CrateContext(DbContextOptions<CrateContext> options, Action<ModelBuilder> map) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => map(modelBuilder);
    }
}
