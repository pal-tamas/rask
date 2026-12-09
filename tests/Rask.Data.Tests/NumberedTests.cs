using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data.Tests;

/// <summary>
///     A fueling numbered at its pistol by moment, then pump number, then id: a merged one is not counted, nor one a
///     share was distributed from, and an IBC part takes its fill's number.
/// </summary>
public sealed class PumpFueling : Aggregate<Guid>
{
    private PumpFueling() { } // EF materialization

    public string Pistol { get; private set; } = "";

    public DateTime Moment { get; private set; }

    public int Pump { get; private set; }

    public bool Merged { get; private set; }

    public Guid? FillId { get; private set; }

    public int? Sequence { get; private set; }

    public static PumpFueling At(string pistol, int hour, int pump = 1) =>
        new() { Pistol = pistol, Moment = new DateTime(2026, 11, 24, hour, 0, 0, DateTimeKind.Utc), Pump = pump };

    public static PumpFueling PartOf(PumpFueling fill, int hour) =>
        new() { Pistol = fill.Pistol, Moment = new DateTime(2026, 11, 24, hour, 0, 0, DateTimeKind.Utc), FillId = fill.Id };

    public void Merge() => Merged = true;

    public void MoveTo(string pistol) => Pistol = pistol;

    public void Reschedule(int hour) => Moment = new DateTime(2026, 11, 24, hour, 0, 0, DateTimeKind.Utc);

    public static void Configure(EntityTypeBuilder<PumpFueling> builder) =>
        builder.Numbered(f => f.Sequence, within: f => f.Pistol, by: f => new { f.Moment, f.Pump, f.Id }, skip: f => f.Merged)
            .Same(f => f.FillId)
            .SkipWhen<PumpShare, Guid>((f, shares) => shares.Any(s => s.FromId == f.Id), s => s.FromId);
}

/// <summary>A share distributed from a fueling, which leaves that fueling out of its pistol's count.</summary>
public sealed class PumpShare : Aggregate<Guid>
{
    private PumpShare() { } // EF materialization

    public Guid FromId { get; private set; }

    public static PumpShare From(PumpFueling fueling) => new() { FromId = fueling.Id };
}

/// <summary>
///     A fueling counted at the pistol it was corrected to, else the one it was read at: a computed column, the group of
///     its numbering — as data-writes.md declares it.
/// </summary>
public sealed class CorrectedFueling : Aggregate<Guid>
{
    private CorrectedFueling() { } // EF materialization

    public string Pistol { get; private set; } = "";

    public string? ModifiedPistol { get; private set; }

    public string? CountedAt { get; private set; }

    public DateTime Moment { get; private set; }

    public int? Sequence { get; private set; }

    public static CorrectedFueling At(string pistol, int hour) =>
        new() { Pistol = pistol, Moment = new DateTime(2026, 11, 24, hour, 0, 0, DateTimeKind.Utc) };

    public void CorrectTo(string pistol) => ModifiedPistol = pistol;

    public static void Configure(EntityTypeBuilder<CorrectedFueling> builder)
    {
        builder.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol);
        builder.Numbered(f => f.Sequence, within: f => f.CountedAt, by: f => new { f.Moment, f.Id });
    }
}

/// <summary>A reading numbered within a lane the database computes, which C# cannot compute for a reading of no width.</summary>
public sealed class LaneReading : Aggregate<Guid>
{
    private LaneReading() { } // EF materialization

    public int? Offset { get; private set; }

    public int? Width { get; private set; }

    public int? Lane { get; private set; }

    public int Hour { get; private set; }

    public int? Sequence { get; private set; }

    public static LaneReading At(int offset, int width, int hour) => new() { Offset = offset, Width = width, Hour = hour };

    public static void Configure(EntityTypeBuilder<LaneReading> builder)
    {
        builder.Computed(r => r.Lane, r => r.Offset / r.Width);
        builder.Numbered(r => r.Sequence, within: r => r.Lane, by: r => new { r.Hour, r.Id });
    }
}

/// <summary>A fueling as a plain context maps it, for the migrations that bring its numbering.</summary>
public sealed class MigratedTally
{
    public Guid Id { get; set; }

    public string? Pistol { get; set; }

    public int Hour { get; set; }

    public int Pump { get; set; }

    public bool Merged { get; set; }

    public Guid? FillId { get; set; }

    public int? Sequence { get; set; }

    public static MigratedTally At(string? pistol, int hour, int pump, int? sequence, bool merged = false) =>
        new() { Id = Guid.NewGuid(), Pistol = pistol, Hour = hour, Pump = pump, Sequence = sequence, Merged = merged };

    public static MigratedTally PartOf(MigratedTally fill, int hour) =>
        new() { Id = Guid.NewGuid(), Pistol = fill.Pistol, Hour = hour, Pump = fill.Pump, FillId = fill.Id };
}

/// <summary>A share distributed from a tally fueling, which leaves that fueling out of its pistol's count.</summary>
public sealed class MigratedTallyShare
{
    public Guid Id { get; set; }

    public Guid FromId { get; set; }
}

/// <summary>Which numbering the tally context declares: none, by hour, the same under other names, or by pump.</summary>
public enum MigratedTallyRules
{
    None,
    ByHour,
    ByHourRenamed,
    ByPump,
}

/// <summary>The tallies, their numbering as <paramref name="rules" /> says, a model of each context's own.</summary>
public sealed class MigratedTallyContext(DbContextOptions<MigratedTallyContext> options, MigratedTallyRules rules) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MigratedTallyShare>(b => b.ToTable("tally_shares"));
        modelBuilder.Entity<MigratedTally>(b =>
        {
            b.ToTable("tally_fuelings");
            b.Property(f => f.Id).ValueGeneratedNever();
            var numbering = rules switch
            {
                MigratedTallyRules.ByHour => b.Numbered(f => f.Sequence, within: f => f.Pistol, by: f => new { f.Hour, f.Id }, skip: f => f.Merged),
                MigratedTallyRules.ByHourRenamed => b.Numbered(t => t.Sequence, within: t => t.Pistol, by: t => new { t.Hour, t.Id }, skip: t => t.Merged),
                MigratedTallyRules.ByPump => b.Numbered(f => f.Sequence, within: f => f.Pistol, by: f => new { f.Pump, f.Id }, skip: f => f.Merged),
                _ => null,
            };
            numbering?.Same(f => f.FillId).SkipWhen<MigratedTallyShare, Guid>((f, shares) => shares.Any(s => s.FromId == f.Id), s => s.FromId);
        });
    }
}

/// <summary><c>b.Numbered(…)</c>: the running number Rask keeps in every save, with no SQL in the app.</summary>
public sealed class NumberedTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Rows_are_numbered_in_order_within_each_group()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 9), PumpFueling.At("a", 8), PumpFueling.At("a", 8, pump: 2), PumpFueling.At("b", 10)];

        await SaveAsync(database, fuelings);

        Assert.Equal([3, 1, 2, 1], await SequencesAsync(fuelings));
    }

    [Fact]
    public async Task An_earlier_row_saved_later_moves_the_ones_after_it_on()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 10)];
        await SaveAsync(database, fuelings);
        var earlier = PumpFueling.At("a", 9);

        await SaveAsync(database, earlier);

        Assert.Equal([1, 3, 2], await SequencesAsync([.. fuelings, earlier]));
    }

    [Fact]
    public async Task A_skipped_row_has_none_and_the_ones_after_it_close_up_and_the_tracked_row_is_told()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 9), PumpFueling.At("a", 10)];
        await SaveAsync(database, fuelings);

        fuelings[1].Merge();
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([1, null, 2], await SequencesAsync(fuelings));
        Assert.Equal(2, fuelings[2].Sequence);
        Assert.Equal(EntityState.Unchanged, database.Context.Entry(fuelings[2]).State);
    }

    [Fact]
    public async Task A_row_moved_to_another_group_takes_its_place_there_and_leaves_none_behind()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 9), PumpFueling.At("b", 10)];
        await SaveAsync(database, fuelings);

        fuelings[0].MoveTo("b");
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([1, 1, 2], await SequencesAsync(fuelings));
    }

    [Fact]
    public async Task A_row_moved_earlier_in_its_group_takes_its_new_place_and_another_group_is_untouched()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 10), PumpFueling.At("a", 12), PumpFueling.At("b", 11)];
        await SaveAsync(database, fuelings);

        fuelings[2].Reschedule(9);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([1, 3, 2, 1], await SequencesAsync(fuelings));
    }

    [Fact]
    public async Task A_deleted_row_s_followers_close_up()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 9), PumpFueling.At("a", 10)];
        await SaveAsync(database, fuelings);

        database.Context.Remove(fuelings[0]);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([1, 2], await SequencesAsync(fuelings[1..]));
    }

    [Fact]
    public async Task A_part_takes_its_fill_s_number_and_follows_it()
    {
        await using var database = await StartDatabaseAsync();
        var fill = PumpFueling.At("a", 9);
        await SaveAsync(database, PumpFueling.At("a", 8), fill);
        var part = PumpFueling.PartOf(fill, hour: 11);
        await SaveAsync(database, part);
        var earliest = PumpFueling.At("a", 7);

        await SaveAsync(database, earliest);

        Assert.Equal([3, 3, 1], await SequencesAsync([fill, part, earliest]));
    }

    [Fact]
    public async Task A_row_another_table_leaves_out_has_none_until_that_row_goes()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 9), PumpFueling.At("a", 10)];
        await SaveAsync(database, fuelings);
        var share = PumpShare.From(fuelings[0]);

        database.Context.Add(share);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var distributed = await SequencesAsync(fuelings);
        database.Context.Remove(share);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([null, 1, 2], distributed);
        Assert.Equal([1, 2, 3], await SequencesAsync(fuelings));
    }

    [Fact]
    public async Task A_save_inside_a_transaction_that_rolls_back_leaves_the_numbers_as_they_were()
    {
        await using var database = await StartDatabaseAsync();
        PumpFueling[] fuelings = [PumpFueling.At("a", 8), PumpFueling.At("a", 10)];
        await SaveAsync(database, fuelings);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.Transaction(async () =>
        {
            await using var db = Db.CreateOwnContext();
            db.Add(PumpFueling.At("a", 7));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
            throw new InvalidOperationException("rolled back");
        }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([1, 2], await SequencesAsync(fuelings));
    }

    [Fact]
    public async Task A_row_grouped_by_a_computed_column_is_numbered_where_the_database_computes_it()
    {
        await using var database = await StartDatabaseAsync();
        CorrectedFueling[] fuelings = [CorrectedFueling.At("a", 8), CorrectedFueling.At("a", 10)];
        await SaveCorrectedAsync(database, fuelings);
        var between = CorrectedFueling.At("a", 9);

        await SaveCorrectedAsync(database, between);

        Assert.Equal([1, 3, 2], await CorrectedSequencesAsync([.. fuelings, between]));
    }

    [Fact]
    public async Task A_row_corrected_to_another_pistol_numbers_both_pistols_anew()
    {
        await using var database = await StartDatabaseAsync();
        CorrectedFueling[] fuelings = [CorrectedFueling.At("a", 8), CorrectedFueling.At("a", 9), CorrectedFueling.At("a", 10), CorrectedFueling.At("b", 11)];
        await SaveCorrectedAsync(database, fuelings);

        fuelings[1].CorrectTo("b");
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal([1, 1, 2, 2], await CorrectedSequencesAsync(fuelings));
        Assert.Equal(2, fuelings[2].Sequence);
    }

    [Fact]
    public async Task A_computed_group_C_sharp_cannot_compute_is_read_back_from_the_database_before_numbering()
    {
        await using var database = await StartDatabaseAsync();
        LaneReading[] readings = [LaneReading.At(4, 2, hour: 9), LaneReading.At(5, 2, hour: 8), LaneReading.At(4, 0, hour: 7)];

        database.Context.AddRange(readings);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<LaneReading>().ToDictionaryAsync(r => r.Id, r => r.Sequence, TestContext.Current.CancellationToken);
        Assert.Equal([2, 1, null], readings.Select(r => stored[r.Id]));
    }

    [Fact]
    public async Task A_numbering_declared_on_a_table_with_rows_numbers_every_row_once_by_its_migration()
    {
        await using var before = Tallies(MigratedTallyRules.None);
        await before.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        var rows = await SeedTalliesAsync(before);

        await using var after = Tallies(MigratedTallyRules.ByHour);
        var operations = await MigrateAsync(before, after);

        var step = Assert.Single(operations);
        Assert.Equal(("tally_fuelings", (string?)null, "Sequence"), NumberedMigration.Of(step));
        Assert.StartsWith(ExclusiveMigrations.Prefix, Assert.IsType<SqlOperation>(step).Sql, StringComparison.Ordinal);
        Assert.Equal([1, null, 2, 2, null, null, 1], await TallySequencesAsync(after, rows));
    }

    [Fact]
    public async Task A_numbering_whose_order_changes_is_numbered_anew_by_its_new_rules()
    {
        await using var before = Tallies(MigratedTallyRules.None);
        await before.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        var rows = await SeedTalliesAsync(before);
        await using var byHour = Tallies(MigratedTallyRules.ByHour);
        await MigrateAsync(before, byHour);

        await using var byPump = Tallies(MigratedTallyRules.ByPump);
        var operations = await MigrateAsync(byHour, byPump);

        Assert.Single(operations);
        Assert.Equal([2, null, 1, 1, null, null, 1], await TallySequencesAsync(byPump, rows));
    }

    [Fact]
    public void The_same_rules_under_other_parameter_names_owe_no_migration()
    {
        using var byHour = Tallies(MigratedTallyRules.ByHour);
        using var renamed = Tallies(MigratedTallyRules.ByHourRenamed);

        var operations = renamed.GetService<IMigrationsModelDiffer>().GetDifferences(RelationalModel(byHour), RelationalModel(renamed));
        var differs = renamed.GetService<IMigrationsModelDiffer>().HasDifferences(RelationalModel(byHour), RelationalModel(renamed));

        Assert.Empty(operations);
        Assert.False(differs);
    }

    [Fact]
    public async Task A_migration_that_numbered_the_table_leaves_nothing_owed_and_writes_nothing_again()
    {
        await using var before = Tallies(MigratedTallyRules.None);
        await before.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        var rows = await SeedTalliesAsync(before);
        await using var after = Tallies(MigratedTallyRules.ByHour);
        await MigrateAsync(before, after);

        var again = after.GetService<IMigrationsModelDiffer>().GetDifferences(RelationalModel(after), RelationalModel(after));
        var written = await after.Database.ExecuteSqlRawAsync(
            Assert.IsType<SqlOperation>(Assert.Single(NumberedMigration.Written([NumberedMigration.Numbering("tally_fuelings", null, "Sequence")], after))).Sql,
            TestContext.Current.CancellationToken);

        Assert.Empty(again);
        Assert.Equal(0, written);
        Assert.Equal([1, null, 2, 2, null, null, 1], await TallySequencesAsync(after, rows));
    }

    // Rows an older version wrote with no numbering, their numbers wrong: a number where none belongs (merged, left out by
    // a share, in no group), none where one does (a part stored NULL instead of its fill's), and a number out of place.
    private static async Task<MigratedTally[]> SeedTalliesAsync(MigratedTallyContext before)
    {
        var first = MigratedTally.At("a", hour: 8, pump: 2, sequence: 5);
        var merged = MigratedTally.At("a", hour: 9, pump: 3, sequence: 2, merged: true);
        var fill = MigratedTally.At("a", hour: 10, pump: 1, sequence: null);
        var part = MigratedTally.PartOf(fill, hour: 11);
        var shared = MigratedTally.At("a", hour: 7, pump: 4, sequence: 1);
        var nowhere = MigratedTally.At(null, hour: 6, pump: 1, sequence: 3);
        var other = MigratedTally.At("b", hour: 12, pump: 1, sequence: 9);
        MigratedTally[] rows = [first, merged, fill, part, shared, nowhere, other];
        before.AddRange(rows);
        before.Add(new MigratedTallyShare { Id = Guid.NewGuid(), FromId = shared.Id });
        await before.SaveChangesAsync(TestContext.Current.CancellationToken);
        return rows;
    }

    // The path a migration takes: Rask's differ, then — as each Rask provider's generator does first — the numbering step
    // written out, then the provider's SQL, run against the database.
    private static async Task<IReadOnlyList<MigrationOperation>> MigrateAsync(MigratedTallyContext from, MigratedTallyContext to)
    {
        var operations = to.GetService<IMigrationsModelDiffer>().GetDifferences(RelationalModel(from), RelationalModel(to));
        var commands = to.GetService<IMigrationsSqlGenerator>().Generate(NumberedMigration.Written(operations, to), to.GetService<IDesignTimeModel>().Model);
        await to.GetService<IMigrationCommandExecutor>().ExecuteNonQueryAsync(commands, to.GetService<IRelationalConnection>(), TestContext.Current.CancellationToken);
        return operations;
    }

    private static async Task<int?[]> TallySequencesAsync(MigratedTallyContext context, IEnumerable<MigratedTally> rows)
    {
        var stored = await context.Set<MigratedTally>().AsNoTracking().ToDictionaryAsync(f => f.Id, f => f.Sequence, TestContext.Current.CancellationToken);
        return [.. rows.Select(f => stored[f.Id])];
    }

    private static IRelationalModel RelationalModel(DbContext context) => context.GetService<IDesignTimeModel>().Model.GetRelationalModel();

    private MigratedTallyContext Tallies(MigratedTallyRules rules) =>
        new(OptionsLayout.LikeAddDbContext<MigratedTallyContext>().UseSqlite(_sqlite.ConnectionString).WithRaskDiffer().Options, rules);

    private static async Task SaveAsync(TestDatabase database, params PumpShare[] shares)
    {
        database.Context.AddRange(shares);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task SaveAsync(TestDatabase database, params PumpFueling[] fuelings)
    {
        database.Context.AddRange(fuelings);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int?[]> SequencesAsync(IEnumerable<PumpFueling> fuelings)
    {
        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<PumpFueling>().ToDictionaryAsync(f => f.Id, f => f.Sequence, TestContext.Current.CancellationToken);
        return [.. fuelings.Select(f => stored[f.Id])];
    }

    private static async Task SaveCorrectedAsync(TestDatabase database, params CorrectedFueling[] fuelings)
    {
        database.Context.AddRange(fuelings);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<int?[]> CorrectedSequencesAsync(IEnumerable<CorrectedFueling> fuelings)
    {
        await using var db = Db.CreateOwnContext();
        var stored = await db.Set<CorrectedFueling>().ToDictionaryAsync(f => f.Id, f => f.Sequence, TestContext.Current.CancellationToken);
        return [.. fuelings.Select(f => stored[f.Id])];
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
}
