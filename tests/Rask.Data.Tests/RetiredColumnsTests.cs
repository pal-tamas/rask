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

/// <summary>What a gauge cost, in columns of its own.</summary>
public sealed class RetireCost
{
    public decimal Amount { get; set; }
}

/// <summary>What covers a gauge, in a JSON document.</summary>
public sealed class RetireCover
{
    public string Kind { get; set; } = "";
}

/// <summary>A gauge as the release before maps it: columns the database fills, a key, and one no value stands in for.</summary>
public class RetireGauge
{
    public int Id { get; set; }

    public int Reading { get; set; }

    public int Doubled { get; set; }

    public byte[] Stamp { get; set; } = [];

    public string Serial { get; set; } = "";

    public DateTimeOffset TakenAt { get; set; }

    public string? Remark { get; set; }

    public RetireCost Cost { get; set; } = new();

    public RetireCover Cover { get; set; } = new();
}

/// <summary>A gauge with a hand, in the gauges' one table.</summary>
public sealed class RetireDial : RetireGauge
{
    public int Hands { get; set; }
}

/// <summary>The gauge now: its remark and its cost under other columns.</summary>
public sealed class RetireMeter
{
    public int Id { get; set; }

    public string? Remark { get; set; }

    public RetireCost Cost { get; set; } = new();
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
        Assert.Contains(expanding, static o => o is SqlOperation { Sql: var sql } && sql.StartsWith("/* Rask: the release before reads '' in note of a row this one adds. */ ", StringComparison.Ordinal));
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

    [Fact]
    public void A_column_the_database_fills_stays_as_it_was_and_one_no_value_stands_in_for_takes_null()
    {
        RetiredColumns.SnapshotInFlow.Value = DesignModel(Gauges);

        var kept = DesignModel(Meters).FindEntityType(typeof(RetireMeter))!.GetProperties()
            .Where(static p => p.FindAnnotation("Rask:Retired") is not null).ToDictionary(static p => p.GetColumnName(), StringComparer.Ordinal);

        Assert.Equal(("reading * 2", false, null), (kept["doubled"].GetComputedColumnSql(), kept["doubled"].IsNullable, kept["doubled"].GetDefaultValueSql()));
        Assert.Equal((true, ValueGenerated.OnAddOrUpdate, null), (kept["stamp"].IsConcurrencyToken, kept["stamp"].ValueGenerated, kept["stamp"].GetDefaultValueSql()));
        Assert.Equal((false, "strftime('%Y-%m-%d %H:%M:%f', 'now') || '+00:00'"), (kept["taken_at"].IsNullable, kept["taken_at"].GetDefaultValueSql()));
        Assert.All(["serial", "kind", "hands", "cover", "remark"], column => Assert.Equal((true, null), (kept[column].IsNullable, kept[column].GetDefaultValueSql())));
    }

    [Fact]
    public void A_moved_member_is_copied_by_its_path_what_cannot_be_read_is_said_and_a_computed_column_is_dropped_first()
    {
        var before = DesignModel(Gauges);
        RetiredColumns.SnapshotInFlow.Value = before;
        var expand = DesignModel(Meters);
        RetiredColumns.SnapshotInFlow.Value = expand;
        var contract = DesignModel(Meters);

        var expanding = Differences(before, expand).Operations.OfType<SqlOperation>().Select(static o => o.Sql).ToList();
        var dropped = Differences(expand, contract).Operations.OfType<DropColumnOperation>().Select(static d => d.Name).ToList();

        Assert.Contains("UPDATE \"gauges\" SET \"comment\" = \"remark\";", expanding);
        Assert.Contains("UPDATE \"gauges\" SET \"price\" = \"cost_amount\";", expanding);
        Assert.Contains(expanding, static s => s.StartsWith("/* Rask: the release before reads NULL in remark of a row this one adds. Its value is in comment now", StringComparison.Ordinal));
        Assert.Contains(expanding, static s => s.Contains("no default is safe for serial, part of a unique key", StringComparison.Ordinal));
        Assert.Contains(expanding, static s => s.Contains("no default is safe for kind, the discriminator of its table", StringComparison.Ordinal));
        Assert.Contains(expanding, static s => s.Contains("no default is safe for cover, of type TEXT", StringComparison.Ordinal));
        Assert.DoesNotContain(expanding, static s => s.Contains("*/", StringComparison.Ordinal) && s.Contains("in hands", StringComparison.Ordinal));
        Assert.Equal("doubled", dropped[0]);
        Assert.Contains("reading", dropped);
    }

    [Fact]
    public void A_table_kept_for_the_release_before_keeps_its_keys_and_its_indexes_but_one_whose_name_is_taken()
    {
        RetiredColumns.SnapshotInFlow.Value = DesignModel(static b => b.Entity<RetireLabel>(e =>
        {
            e.ToTable("labels");
            e.HasAlternateKey(l => l.Name).HasName("ak_labels");
            e.HasIndex(l => new { l.Name, l.Id }).IsUnique().IsDescending(true, false).HasFilter("id > 0").HasDatabaseName("ix_kept");
            e.HasIndex(l => l.Id).HasDatabaseName("ix_taken");
        }));

        var after = DesignModel(static b => b.Entity<RetireMeter>(e =>
        {
            e.ToTable("meters");
            e.Ignore(m => m.Cost);
            e.HasIndex(m => m.Remark).HasDatabaseName("ix_taken");
        }));

        var table = after.GetEntityTypes().Single(static e => e.Name == "Rask:Retired:labels");
        var index = Assert.Single(table.GetIndexes());
        Assert.Equal(("ix_kept", true, "id > 0"), (index.GetDatabaseName(), index.IsUnique, index.GetFilter()));
        Assert.Equal([true, false], index.IsDescending!);
        Assert.Contains(table.GetKeys(), static k => k.GetName() == "ak_labels" && !k.IsPrimaryKey());
    }

    [Fact]
    public void A_seeded_row_is_updated_in_what_the_model_still_seeds_alone_and_a_retired_table_s_seeds_are_left()
    {
        var before = DesignModel(static b =>
        {
            Before(b);
            b.Entity<RetireBox>().HasData(new RetireBox { Id = 1, Label = "one", Note = "noted", Kind = "old" });
            b.Entity<RetireLabel>().HasData(new RetireLabel { Id = 1, Name = "fragile" });
        });
        RetiredColumns.SnapshotInFlow.Value = before;
        var expand = DesignModel(static b =>
        {
            After(b);
            b.Entity<RetireBox>().HasData(new { Id = 1, Label = "one", Kind = "new" });
        });

        var up = Differences(before, expand).Operations;
        var down = Differences(expand, before).Operations;

        Assert.DoesNotContain("note", Assert.Single(up.OfType<UpdateDataOperation>()).Columns);
        Assert.Contains("type", up.OfType<UpdateDataOperation>().Single().Columns);
        Assert.DoesNotContain(up, static o => o is DeleteDataOperation);
        Assert.DoesNotContain("note", Assert.Single(down.OfType<UpdateDataOperation>()).Columns);
        Assert.DoesNotContain(down, static o => o is InsertDataOperation);
    }

    private static void Gauges(ModelBuilder builder)
    {
        builder.Entity<RetireGauge>(e =>
        {
            e.ToTable("gauges");
            e.HasDiscriminator<string>("Kind").HasValue<RetireGauge>("gauge").HasValue<RetireDial>("dial");
            e.Property(g => g.Doubled).HasComputedColumnSql("reading * 2", stored: true);
            e.Property(g => g.Stamp).IsRowVersion();
            e.HasAlternateKey(g => g.Serial);
            e.ComplexProperty(g => g.Cost);
            e.ComplexProperty(g => g.Cover, static c => c.ToJson("cover"));
        });
        builder.Entity<RetireDial>();
    }

    private static void Meters(ModelBuilder builder) =>
        builder.Entity<RetireMeter>(e =>
        {
            e.ToTable("gauges");
            e.Property(m => m.Remark).HasColumnName("comment");
            e.ComplexProperty(m => m.Cost, static c => c.Property(p => p.Amount).HasColumnName("price"));
        });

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
