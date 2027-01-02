using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;

namespace Rask.SqlServer.Tests;

/// <summary>A crate whose columns come and go between two releases.</summary>
public sealed class RetiringBox
{
    public int Id { get; set; }

    public string Label { get; set; } = "";

    public string Note { get; set; } = "";

    public DateTime? DeletedAt { get; set; }

    public DateTime? ArchivedAt { get; set; }
}

/// <summary>A table the release before had.</summary>
public sealed class RetiringLabel
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>
///     The two steps of a retirement on SQL Server, read without a server: the expand step defaults and marks what left the
///     model, copies a moved column and sees to a soft delete's rows; the contract step guards its drop against the same run.
///     The snapshot's retirement is written here as the convention writes it (<c>Rask:Retired</c>); the run against servers is
///     Rask.Providers.E2E.Tests' RetirementMigrationTests.
/// </summary>
public sealed class RetirementDifferTests
{
    private const string Retired = "Rask:Retired";

    private static readonly IServiceProvider Services = new ConfigurationServices(
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void The_expand_step_gives_a_column_that_left_the_model_its_default_says_it_and_marks_it_for_the_run()
    {
        var (operations, _) = Differences(
            b => Box(b, "crates"),
            b => Box(b, "crates", e => Plain(e, () => RetiredShadow(e, nameof(RetiringBox.Note), "Note").IsRequired().HasDefaultValueSql("N''"))));

        var given = Assert.Single(operations.OfType<AlterColumnOperation>());
        var mark = Assert.Single(operations.OfType<SqlOperation>());
        Assert.Equal((false, false, "N''"), (given.IsNullable, given.OldColumn.IsNullable, given.DefaultValueSql));
        Assert.Equal(
            "/* Rask: the release before reads N'' in Note of a row this one adds. */ "
            + "IF OBJECT_ID('tempdb..#rask_retired_in_this_run') IS NULL CREATE TABLE #rask_retired_in_this_run (retired nvarchar(400) NOT NULL); "
            + "INSERT INTO #rask_retired_in_this_run (retired) VALUES (N'crates.Note');",
            mark.Sql);
    }

    [Fact]
    public void A_column_left_with_no_default_is_said_to_fail_the_release_before()
    {
        var (operations, _) = Differences(
            b => Box(b, "crates"),
            b => Box(b, "crates", e => Plain(e, () => RetiredShadow(e, nameof(RetiringBox.Note), "Note"))));

        Assert.True(Assert.Single(operations.OfType<AlterColumnOperation>()).IsNullable);
        Assert.StartsWith(
            "/* Rask: WARNING, no default is safe for Note, of type nvarchar(max): a row this release adds holds NULL there, and the release before, "
            + "which reads it as never NULL, fails on every query that finds one.",
            Assert.Single(operations.OfType<SqlOperation>()).Sql, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_columns_retired_by_one_migration_are_marked_in_a_table_made_once()
    {
        var (operations, _) = Differences(
            b => Box(b, "crates"),
            b => Box(b, "crates", e => Plain(e, () =>
            {
                RetiredShadow(e, nameof(RetiringBox.Note), "Note");
                RetiredShadow(e, nameof(RetiringBox.Label), "Label");
            })));

        var marks = operations.OfType<SqlOperation>().Select(static o => o.Sql).ToList();

        Assert.Equal(2, marks.Count);
        Assert.Single(marks, static m => m.Contains("CREATE TABLE #rask_retired_in_this_run", StringComparison.Ordinal));
        Assert.All(marks, static m => Assert.Contains("INSERT INTO #rask_retired_in_this_run (retired) VALUES (N'crates.", m, StringComparison.Ordinal));
    }

    [Fact]
    public void The_contract_step_guards_the_drop_against_the_same_run_and_is_no_pending_change()
    {
        var (operations, pending) = Differences(
            b => Box(b, "crates", e => Plain(e, () => RetiredShadow(e, nameof(RetiringBox.Note), "Note"))),
            b => Box(b, "crates", e => Plain(e, () => e.Ignore(c => c.Note))));

        Assert.Equal(2, operations.Count);
        Assert.Equal(
            "IF OBJECT_ID('tempdb..#rask_retired_in_this_run') IS NOT NULL BEGIN IF EXISTS (SELECT 1 FROM #rask_retired_in_this_run "
            + "WHERE retired = N'crates.Note') THROW 50000, N'This migration drops crates.Note, and the migration that retired it ran in "
            + "this same run. Deploy the migration that retired it first, on its own, so the release before it can stop writing it; the "
            + "next deploy drops it.', 1; END;",
            Assert.IsType<SqlOperation>(operations[0]).Sql);
        Assert.Equal("Note", Assert.IsType<DropColumnOperation>(operations[1]).Name);
        Assert.False(pending);
    }

    [Fact]
    public void A_property_moved_to_a_new_column_is_copied_into_it_and_its_old_column_retired()
    {
        var (operations, _) = Differences(
            b => Box(b, "crates", e => e.Property(c => c.Label).HasColumnName("label")),
            b => Box(b, "crates", e =>
            {
                e.Property(c => c.Label).HasColumnName("title");
                RetiredShadow(e, "__Retired_label", "label", was: nameof(RetiringBox.Label));
            }));

        Assert.Contains(operations, static o => o is AddColumnOperation { Name: "title" });
        Assert.Contains(operations, static o => o is SqlOperation { Sql: "EXEC(N'UPDATE [crates] SET [title] = [label];');" });
        Assert.DoesNotContain(operations, static o => o is RenameColumnOperation or DropColumnOperation);
    }

    [Fact]
    public void A_table_retired_by_the_snapshot_is_dropped_behind_its_guard()
    {
        var (operations, pending) = Differences(
            b =>
            {
                Box(b, "crates");
                b.Entity<RetiringLabel>(e => e.ToTable("labels").HasAnnotation(Retired, "Shop.Label"));
            },
            b => Box(b, "crates"));

        var drop = operations.ToList().FindIndex(static o => o is DropTableOperation { Name: "labels" });
        Assert.True(drop > 0);
        Assert.Contains("N'labels'", Assert.IsType<SqlOperation>(operations[drop - 1]).Sql, StringComparison.Ordinal);
        Assert.False(pending);
    }

    [Fact]
    public void Rask_auth_s_soft_deleted_sessions_are_deleted_as_the_stamp_retires()
    {
        var (operations, _) = Differences(
            b => Box(b, "auth_sessions", e => e.Ignore(c => c.ArchivedAt)),
            b => Box(b, "auth_sessions", e =>
            {
                e.Ignore(c => c.ArchivedAt);
                RetiredShadow(e, nameof(RetiringBox.DeletedAt), "DeletedAt", type: typeof(DateTime?));
            }));

        Assert.Contains(operations, static o => o is SqlOperation { Sql: "EXEC(N'DELETE FROM [auth_sessions] WHERE [DeletedAt] IS NOT NULL;');" });
        Assert.Contains(operations, static o => o is SqlOperation { Sql: var sql } && sql.Contains("N'auth_sessions.DeletedAt'", StringComparison.Ordinal));
    }

    [Fact]
    public void An_app_s_retired_stamp_dropped_with_no_archive_is_refused_while_rows_it_hid_are_left()
    {
        var (operations, _) = Differences(
            b => Box(b, "crates", e =>
            {
                e.Ignore(c => c.ArchivedAt);
                RetiredShadow(e, nameof(RetiringBox.DeletedAt), "DeletedAt", type: typeof(DateTime?));
            }),
            b => Box(b, "crates"));

        var refusal = Assert.Single(operations.OfType<SqlOperation>(), static o => o.Sql.StartsWith("EXEC(N'IF EXISTS (SELECT 1 FROM [crates]", StringComparison.Ordinal));
        Assert.Contains("still holds rows its soft delete hid (DeletedAt set)", refusal.Sql, StringComparison.Ordinal);
        Assert.True(operations.ToList().IndexOf(refusal) < operations.ToList().FindIndex(static o => o is DropColumnOperation { Name: "DeletedAt" }));
    }

    [Fact]
    public void A_retired_stamp_beside_an_archive_is_archived_as_it_retires_and_again_before_it_goes()
    {
        var (expand, _) = Differences(
            b => Box(b, "crates", e => e.Ignore(c => c.ArchivedAt)),
            b => Box(b, "crates", e => RetiredShadow(e, nameof(RetiringBox.DeletedAt), "DeletedAt", type: typeof(DateTime?))));
        var (contract, _) = Differences(
            b => Box(b, "crates", e => RetiredShadow(e, nameof(RetiringBox.DeletedAt), "DeletedAt", type: typeof(DateTime?))),
            b => Box(b, "crates", e => e.Ignore(c => c.DeletedAt)));

        Assert.Contains(expand, static o => o is AddColumnOperation { Name: "ArchivedAt" });
        Assert.Contains(expand, static o => o is SqlOperation { Sql: "EXEC(N'UPDATE [crates] SET [ArchivedAt] = [DeletedAt] WHERE [DeletedAt] IS NOT NULL;');" });
        Assert.Contains(contract, static o => o is SqlOperation { Sql: "EXEC(N'UPDATE [crates] SET [ArchivedAt] = [DeletedAt] WHERE [DeletedAt] IS NOT NULL AND [ArchivedAt] IS NULL;');" });
        Assert.Contains(contract, static o => o is DropColumnOperation { Name: "DeletedAt" });
    }

    // The box on its table, with what a test leaves out or adds; DeletedAt and ArchivedAt are the test's to keep.
    private static void Box(ModelBuilder builder, string table, Action<EntityTypeBuilder<RetiringBox>>? shape = null) =>
        builder.Entity<RetiringBox>(e =>
        {
            e.ToTable(table);
            if (shape is null)
            {
                e.Ignore(c => c.DeletedAt);
                e.Ignore(c => c.ArchivedAt);
                return;
            }

            shape(e);
        });

    // The box with no stamps, and what the test does to it.
    private static void Plain(EntityTypeBuilder<RetiringBox> entity, Action shape)
    {
        entity.Ignore(c => c.DeletedAt);
        entity.Ignore(c => c.ArchivedAt);
        shape();
    }

    // A member the model stopped mapping, put back as the convention puts one no value is safe in: a nullable shadow column, marked retired.
    private static PropertyBuilder RetiredShadow(EntityTypeBuilder<RetiringBox> entity, string member, string column, string? was = null, Type? type = null)
    {
        if (string.Equals(member, column, StringComparison.Ordinal))
        {
            entity.Ignore(member);
        }

        return entity.Property(type ?? typeof(string), member.StartsWith("__", StringComparison.Ordinal) ? member : "__Retired_" + column)
            .HasColumnName(column)
            .IsRequired(false)
            .HasAnnotation(Retired, was ?? member);
    }

    private static (IReadOnlyList<MigrationOperation> Operations, bool Pending) Differences(Action<ModelBuilder> before, Action<ModelBuilder> after)
    {
        using var from = new BoxContext(Options(), before);
        using var to = new BoxContext(Options(), after);
        var differ = to.GetService<IMigrationsModelDiffer>();
        return (differ.GetDifferences(Model(from), Model(to)), differ.HasDifferences(Model(from), Model(to)));
    }

    private static IRelationalModel Model(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private static DbContextOptions<BoxContext> Options() =>
        new DbContextOptionsBuilder<BoxContext>().UseRaskSqlServer(Services).ReplaceService<IModelCacheKeyFactory, PerInstanceModels>().Options;

    // Each context its own model: the two sides of a test, and each test, map the box differently.
    private sealed class PerInstanceModels : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) => (context, designTime);
    }

    private sealed class BoxContext(DbContextOptions<BoxContext> options, Action<ModelBuilder> map) : DbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder) => map(modelBuilder);
    }
}
