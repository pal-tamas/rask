using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests;

/// <summary><c>Computed(…)</c> on SQLite: a stored generated column, computing what the C# says.</summary>
public sealed class ComputedColumnTests
{
    [Fact]
    public void A_computed_column_is_a_stored_generated_column_in_the_schema()
    {
        using var context = new NeutralContext(Options());

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("\"counted_at\" AS (COALESCE(\"modified_shelf\", \"shelf\")) STORED", script, StringComparison.Ordinal);
        Assert.Contains("AS ((CAST(\"year\" AS TEXT) || '.' || CAST(\"month\" AS TEXT))) STORED", script, StringComparison.Ordinal);
    }

    [Fact]
    public void The_model_keeps_the_SQL_and_forgets_the_declaration()
    {
        using var context = new NeutralContext(Options());

        var property = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(StandReading))!.FindProperty(nameof(StandReading.CountedAt))!;

        Assert.Equal("COALESCE(\"modified_shelf\", \"shelf\")", property.GetComputedColumnSql());
        Assert.True(property.GetIsStored());
        Assert.DoesNotContain(property.GetAnnotations(), a => a.Name.StartsWith("Rask:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Every_computed_column_reads_back_what_the_same_lambda_computes_in_C_sharp()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var context = new NeutralContext(Options(connection));
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        StandReading[] rows =
        [
            new() { Shelf = 3, ModifiedShelf = null, Year = 2026, Month = 1, Note = null, Litres = 10, Kind = StandKind.Stand },
            new() { Shelf = 3, ModifiedShelf = 3, Year = 2025, Month = 12, Note = "same", Litres = 60, Kind = StandKind.Manual },
            new() { Shelf = 2, ModifiedShelf = 19, Year = 1999, Month = 7, Note = "", Litres = 49.5, Kind = StandKind.Manual },
            new() { Shelf = -4, ModifiedShelf = 0, Year = 0, Month = -1, Note = "x", Litres = 0, Kind = StandKind.Stand },
        ];

        context.AddRange(rows);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        var read = await context.Set<StandReading>().AsNoTracking().ToDictionaryAsync(r => r.Id, TestContext.Current.CancellationToken);
        foreach (var row in rows)
        {
            var stored = read[row.Id];
            Assert.Equal(StandReading.CountedAtIs.Compile()(row), stored.CountedAt);
            Assert.Equal(StandReading.NameIs.Compile()(row), stored.Name);
            Assert.Equal(StandReading.LabelIs.Compile()(row), stored.Label);
            Assert.Equal(StandReading.MovedIs.Compile()(row), stored.Moved);
            Assert.Equal(StandReading.SameShelfIs.Compile()(row), stored.SameShelf);
            Assert.Equal(StandReading.SpreadIs.Compile()(row), stored.Spread);
            Assert.Equal(StandReading.SizeIs.Compile()(row), stored.Size);
        }
    }

    [Fact]
    public async Task A_save_reads_the_computed_value_back_into_the_entity()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var context = new NeutralContext(Options(connection));
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        var reading = new StandReading { Shelf = 5, Year = 2026, Month = 11 };

        context.Add(reading);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(5, reading.CountedAt);
        Assert.Equal("2026.11", reading.Name);
    }

    [Fact]
    public void A_method_the_subset_does_not_take_fails_the_model_naming_it()
    {
        using var context = RefusedContext.Declaring(m => m.Entity<StandReading>().Computed(r => r.Name, r => r.Note!.ToUpperInvariant()));

        var refused = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains("Computed(r => r.Name, r => r.Note.ToUpperInvariant()) on StandReading", refused.Message, StringComparison.Ordinal);
        Assert.Contains("r.Note.ToUpperInvariant() is not one Rask writes as SQL", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reading_Value_off_a_nullable_fails_the_model_pointing_at_GetValueOrDefault()
    {
        using var context = RefusedContext.Declaring(m => m.Entity<StandReading>().Computed(r => r.CountedAt, r => r.ModifiedShelf!.Value));

        var refused = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains("write ?? or GetValueOrDefault()", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Joining_a_double_into_text_fails_the_model_since_each_database_writes_it_its_own_way()
    {
        using var context = RefusedContext.Declaring(m => m.Entity<StandReading>().Computed(r => r.Name, r => "L" + r.Litres));

        var refused = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains("joins a Double into text", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_property_outside_the_row_fails_the_model_instead_of_being_frozen_at_build_time()
    {
        using var context = RefusedContext.Declaring(m => m.Entity<StorageYard>().Computed(t => t.Size, t => t.Size + DateTime.Now.Year));

        var refused = Assert.Throws<InvalidOperationException>(() => context.Model);

        Assert.Contains("reads a property outside the row", refused.Message, StringComparison.Ordinal);
    }

    private static DbContextOptions<NeutralContext> Options() =>
        OptionsLayout.LikeAddDbContext<NeutralContext>().UseSqlite("Data Source=:memory:").Options;

    private static DbContextOptions<NeutralContext> Options(SqliteConnection connection) =>
        OptionsLayout.LikeAddDbContext<NeutralContext>().UseSqlite(connection).Options;
}
