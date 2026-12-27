using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data.Tests;

/// <summary>A box whose columns come and go between two releases.</summary>
public sealed class RetireBox
{
    public int Id { get; set; }

    public string Label { get; set; } = "";

    public string Note { get; set; } = "";

    public string Kind { get; set; } = "";

    public DateTime? DeletedAt { get; set; }
}

/// <summary>A table the release before had.</summary>
public sealed class RetireLabel
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>
///     The retirement convention and the SQLite steps around it: what the last snapshot has and the model stopped mapping is
///     put back, never NULL still and with a default the release before can read, and marked retired; what the snapshot marks
///     retired is left out; and the migrations give the default, copy, mark, guard and drop it.
/// </summary>
public sealed class RetiredColumnsTests : IDisposable
{
    private readonly SqliteConnection _connection = new("Data Source=:memory:");

    public RetiredColumnsTests() => _connection.Open();

    public void Dispose()
    {
        RetiredColumns.SnapshotInFlow.Value = null;
        _connection.Dispose();
    }

    [Fact]
    public void A_column_and_a_table_the_model_stopped_mapping_are_put_back_as_they_were_and_marked_retired_and_a_case_only_rename_is_not()
    {
        var before = DesignModel(Before);
        RetiredColumns.SnapshotInFlow.Value = before;

        var after = DesignModel(After);

        var box = after.FindEntityType(typeof(RetireBox))!;
        var note = box.FindProperty("__Retired_note")!;
        var label = box.FindProperty("__Retired_label")!;
        var table = after.GetEntityTypes().Single(static e => e.Name == "Rask:Retired:labels");
        Assert.Equal(("note", false, "''", "Note"), (note.GetColumnName(), note.IsNullable, note.GetDefaultValueSql(), note.FindAnnotation("Rask:Retired")?.Value));
        Assert.Equal(("label", false, "''", "Label"), (label.GetColumnName(), label.IsNullable, label.GetDefaultValueSql(), label.FindAnnotation("Rask:Retired")?.Value));
        Assert.DoesNotContain(box.GetProperties(), static p => string.Equals(p.GetColumnName(), "Type", StringComparison.Ordinal));
        Assert.Equal("labels", table.GetTableName());
        Assert.False(table.FindProperty("name")!.IsNullable);
        Assert.Null(table.FindProperty("name")!.GetDefaultValueSql());
        Assert.False(table.FindProperty("id")!.IsNullable);
    }

    [Fact]
    public void The_expand_migration_gives_a_default_says_it_copies_and_marks_the_run_and_the_next_drops_behind_its_guard()
    {
        var before = DesignModel(Before);
        RetiredColumns.SnapshotInFlow.Value = before;
        var expand = DesignModel(After);
        RetiredColumns.SnapshotInFlow.Value = expand;
        var contract = DesignModel(After);

        var (expanding, _) = Differences(before, expand);
        var (contracting, pending) = Differences(expand, contract);

        Assert.DoesNotContain(expanding, static o => o is DropColumnOperation or DropTableOperation);
        Assert.Contains(expanding, static o => o is AlterColumnOperation { Name: "note", IsNullable: false, DefaultValueSql: "''" });
        Assert.Contains(expanding, static o => o is SqlOperation { Sql: var sql } && sql.StartsWith("/* Rask: the release before reads '' in note of a row this one adds. */ CREATE TEMP TABLE", StringComparison.Ordinal));
        Assert.Contains(expanding, static o => o is SqlOperation { Sql: var sql } && sql.Contains("Its value is in title now", StringComparison.Ordinal));
        Assert.Contains(expanding, static o => o is SqlOperation { Sql: "UPDATE \"boxes\" SET \"title\" = \"label\";" });
        Assert.Contains(expanding, static o => o is SqlOperation { Sql: var sql } && sql.EndsWith("VALUES ('boxes.note');", StringComparison.Ordinal));
        Assert.Contains(expanding, static o => o is SqlOperation { Sql: var sql } && sql.EndsWith("VALUES ('labels');", StringComparison.Ordinal));
        Assert.Contains(contracting, static o => o is DropColumnOperation { Name: "note" });
        Assert.Contains(contracting, static o => o is DropColumnOperation { Name: "label" });
        Assert.Contains(contracting, static o => o is DropTableOperation { Name: "labels" });
        Assert.Contains(contracting, static o => o is SqlOperation { Sql: var sql } && sql.Contains("CHECK (found = 0)", StringComparison.Ordinal) && sql.Contains("'boxes.note'", StringComparison.Ordinal));
        Assert.DoesNotContain(contract.GetEntityTypes(), static e => e.Name.StartsWith("Rask:Retired:", StringComparison.Ordinal));
        Assert.False(pending);
    }

    [Fact]
    public async Task An_app_s_stamp_dropped_on_SQLite_fails_the_migration_by_its_named_check_while_a_row_it_hid_is_left()
    {
        await using (var old = Context(b => b.Entity<RetireBox>(e => e.ToTable("stamped_boxes"))))
        {
            await old.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
            await old.Database.ExecuteSqlRawAsync(
                "INSERT INTO \"stamped_boxes\" (\"label\", \"note\", \"kind\", \"deleted_at\") VALUES ('a', 'b', 'c', '2026-12-27')",
                TestContext.Current.CancellationToken);
        }
        await using var now = Context(b => b.Entity<RetireBox>(e => { e.ToTable("stamped_boxes"); e.Ignore(c => c.DeletedAt); }));
        await using var was = Context(b => b.Entity<RetireBox>(e => e.ToTable("stamped_boxes")));
        var model = now.GetService<IDesignTimeModel>().Model;
        var operations = now.GetService<IMigrationsModelDiffer>().GetDifferences(
            was.GetService<IDesignTimeModel>().Model.GetRelationalModel(), model.GetRelationalModel());

        var refused = await Record.ExceptionAsync(() => now.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(
            now.GetService<IMigrationsSqlGenerator>().Generate(operations, model), now.GetService<IRelationalConnection>(), TestContext.Current.CancellationToken));

        Assert.Contains("CHECK constraint failed: stamped_boxes still holds rows its soft delete hid", Assert.IsType<SqliteException>(refused).Message, StringComparison.Ordinal);
    }

    private static void Before(ModelBuilder builder)
    {
        builder.Entity<RetireBox>(e =>
        {
            e.ToTable("boxes");
            e.Property(b => b.Label).HasColumnName("label");
            e.Property(b => b.Note).HasColumnName("note");
            e.Property(b => b.Kind).HasColumnName("Type");
            e.Ignore(b => b.DeletedAt);
        });
        builder.Entity<RetireLabel>().ToTable("labels");
    }

    private static void After(ModelBuilder builder) =>
        builder.Entity<RetireBox>(e =>
        {
            e.ToTable("boxes");
            e.Property(b => b.Label).HasColumnName("title");
            e.Ignore(b => b.Note);
            e.Property(b => b.Kind).HasColumnName("type");
            e.Ignore(b => b.DeletedAt);
        });

    private IModel DesignModel(Action<ModelBuilder> map)
    {
        using var context = Context(map);
        return context.GetService<IDesignTimeModel>().Model;
    }

    private (IReadOnlyList<MigrationOperation> Operations, bool Pending) Differences(IModel source, IModel target)
    {
        using var context = Context(After);
        var differ = context.GetService<IMigrationsModelDiffer>();
        return (differ.GetDifferences(source.GetRelationalModel(), target.GetRelationalModel()),
            differ.HasDifferences(source.GetRelationalModel(), target.GetRelationalModel()));
    }

    private RetireContext Context(Action<ModelBuilder> map) =>
        new(OptionsLayout.LikeAddDbContext<RetireContext>().UseSqlite(_connection).WithRaskDiffer().Options, map);

    /// <summary>A context of the box, on Rask's conventions, whose model the test says.</summary>
    public sealed class RetireContext(DbContextOptions<RetireContext> options, Action<ModelBuilder> map) : DbContext(options)
    {
        protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) => ModelRegistry.ApplyConventions(configurationBuilder);

        protected override void OnModelCreating(ModelBuilder modelBuilder) => map(modelBuilder);
    }
}
