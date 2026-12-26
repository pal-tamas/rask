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
///     The first migration on SQL Server after a soft delete became an archive, read without a server: the differ
///     UseRaskSqlServer registers renames the <c>DeletedAt</c> it would drop to the <c>ArchivedAt</c> it would add, so a
///     row deleted before is archived after. The run against a server is Rask.Providers.E2E.Tests'
///     ArchivedAtRenameMigrationTests.
/// </summary>
public sealed class ArchivedAtRenameTests
{
    private static readonly IServiceProvider Services = new ConfigurationServices(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void A_nullable_DeletedAt_dropped_and_an_ArchivedAt_added_on_its_table_are_one_rename()
    {
        var operations = Differences(
            b => b.Entity<SoftDeletedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Removed); }),
            b => b.Entity<ArchivedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Archived); }));

        var renamed = Assert.IsType<RenameColumnOperation>(Assert.Single(operations));
        Assert.Equal(("crates", "DeletedAt", "ArchivedAt"), (renamed.Table, renamed.Name, renamed.NewName));
    }

    [Fact]
    public void A_snake_case_deleted_at_becomes_archived_at_and_is_altered_to_the_type_the_archive_stores()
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

        Assert.Equal(2, operations.Count);
        var renamed = Assert.IsType<RenameColumnOperation>(operations[0]);
        Assert.Equal(("deleted_at", "archived_at"), (renamed.Name, renamed.NewName));
        var altered = Assert.IsType<AlterColumnOperation>(operations[1]);
        Assert.Equal(("archived_at", "datetimeoffset", true), (altered.Name, altered.ColumnType, altered.IsNullable));
        Assert.Equal(("datetime2", true), (altered.OldColumn.ColumnType, altered.OldColumn.IsNullable));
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

        Assert.DoesNotContain(operations, static o => o is RenameColumnOperation);
        Assert.Single(operations.OfType<DropColumnOperation>(), static d => d.Name == "DeletedAt");
        Assert.Single(operations.OfType<AddColumnOperation>(), static a => a.Name == "ArchivedAt");
    }

    [Fact]
    public void A_DeletedAt_and_an_archived_at_in_different_namings_are_left_a_drop_and_an_add()
    {
        var operations = Differences(
            b => b.Entity<SoftDeletedCrate>(e => { e.ToTable("crates"); e.Ignore(c => c.Removed); }),
            // Of another type too: EF Core's own differ pairs a dropped and an added column alike in all but the name.
            b => b.Entity<ArchivedCrate>(e =>
            {
                e.ToTable("crates");
                e.Ignore(c => c.ArchivedAt);
                e.Property(c => c.Archived).HasColumnName("archived_at");
            }));

        Assert.DoesNotContain(operations, static o => o is RenameColumnOperation);
        Assert.Single(operations.OfType<DropColumnOperation>(), static d => d.Name == "DeletedAt");
        Assert.Single(operations.OfType<AddColumnOperation>(), static a => a.Name == "archived_at");
    }

    [Fact]
    public void A_DeletedAt_dropped_from_one_table_is_not_renamed_to_an_ArchivedAt_added_to_another()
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
            });

        Assert.DoesNotContain(operations, static o => o is RenameColumnOperation);
        Assert.Single(operations.OfType<DropColumnOperation>(), static d => (d.Table, d.Name) == ("crates", "DeletedAt"));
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
