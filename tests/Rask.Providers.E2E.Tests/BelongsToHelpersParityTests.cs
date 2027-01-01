using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Providers.E2E.Tests;

/// <summary>A tapline's typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct TaplineId(Guid Value);

/// <summary>A draw's typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct DrawId(Guid Value);

/// <summary>A tapline draws are poured from: an aggregate others refer to.</summary>
public sealed class Tapline : Aggregate<TaplineId>
{
    private Tapline() { } // EF materialization

    public string Name { get; private set; } = "";

    public static Tapline Named(string name) => new() { Name = name };
}

/// <summary>
///     A draw, every rule of its model over a <see cref="BelongsTo{TAggregate}" />: numbered at its tapline, a merged one not
///     counted, a top-up taking its fill's number; an index over the tapline carrying the fill and leaving the merged out.
/// </summary>
public sealed class Draw : Aggregate<DrawId>
{
    private Draw() { } // EF materialization

    public BelongsTo<Tapline>? Tapline { get; private set; }

    public BelongsTo<Draw>? Fill { get; private set; }

    public BelongsTo<Draw>? MergedInto { get; private set; }

    public DateTime Moment { get; private set; }

    public int? Sequence { get; private set; }

    public static Draw At(Tapline tapline, int minute, Draw? fill = null) =>
        new()
        {
            Tapline = tapline,
            Fill = fill,
            Moment = new DateTime(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc).AddMinutes(minute),
        };

    public void MoveTo(Tapline tapline) => Tapline = tapline;

    public void MergeInto(Draw other) => MergedInto = other;

    // A bare DateTime only so the ORDER BY is a plain column on every provider, stored as the UTC instant it is.
    private static readonly ValueConverter<DateTime, DateTime> AsUtc = new(v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    internal static void Map(EntityTypeBuilder<Draw> builder)
    {
        builder.Property(d => d.Moment).HasConversion(AsUtc);
        builder.HasIndex(d => d.Tapline).Covering(d => d.Fill).Where(d => d.MergedInto == null);
        builder.Numbered(d => d.Sequence, within: d => d.Tapline, by: d => new { d.Moment, d.Id }, skip: d => d.MergedInto != null)
            .Same(d => d.Fill);
    }

    public new void Delete() => base.Delete();
}

public sealed class BelongsToHelpersDbContext(DbContextOptions<BelongsToHelpersDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_belongs_helpers";

    // A reference read as its column on every leg, as a RaskDbContext reads it (Rask.SqlServer does not reference Rask.Data).
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<Tapline>();
        modelBuilder.Entity<Draw>(Draw.Map);
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     Rask's model helpers handed a <see cref="BelongsTo{TAggregate}" /> on every provider: a covering index carries its
///     column, a filtered index compares it, and a numbering is counted within it, skips by it and numbers a part by it.
/// </summary>
public abstract class BelongsToHelpersParityTests(ProviderLeg leg) : ParityTests<BelongsToHelpersDbContext>(leg)
{
    [Fact]
    public async Task The_index_over_a_reference_covers_another_reference_s_column_and_filters_by_a_third()
    {
        RequireServer();
        await using var db = Open();
        var draw = db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Draw))!;
        var merged = draw.FindProperty("MergedIntoId")!.GetColumnName();

        var index = Assert.Single(draw.GetIndexes(), static i => i.GetFilter() is not null);

        Assert.Equal(["TaplineId"], index.Properties.Select(static p => p.Name));
        var filter = index.GetFilter()!.Replace("[", "", StringComparison.Ordinal).Replace("]", "", StringComparison.Ordinal).Replace("\"", "", StringComparison.Ordinal);
        Assert.Contains($"{merged} IS NULL", filter, StringComparison.Ordinal);
        var include = (string[]?)(index.FindAnnotation("SqlServer:Include") ?? index.FindAnnotation("Npgsql:IndexInclude"))?.Value;
        string[]? carried = db.Database.IsSqlite() ? null : ["FillId"];
        Assert.Equal(carried, include);
    }

    [Fact]
    public async Task Saves_number_draws_within_their_tapline_a_merged_one_none_and_a_top_up_its_fill_s()
    {
        RequireServer();
        var (a, b) = (Tapline.Named("a"), Tapline.Named("b"));
        var fill = Draw.At(a, 20);
        Draw[] first = [Draw.At(a, 30), fill, Draw.At(a, 10), Draw.At(b, 5)];
        await SaveAsync([a, b], first);
        var topUp = Draw.At(a, 40, fill: fill);

        await SaveAsync([], topUp);

        Assert.Equal([3, 2, 1, 1, 2], await SequencesAsync([.. first, topUp]));
    }

    [Fact]
    public async Task Moving_or_merging_a_draw_numbers_both_taplines_anew()
    {
        RequireServer();
        var (a, b) = (Tapline.Named("a"), Tapline.Named("b"));
        Draw[] draws = [Draw.At(a, 10), Draw.At(a, 20), Draw.At(a, 30), Draw.At(b, 15)];
        await SaveAsync([a, b], draws);
        await using var db = Open();
        var moved = await db.Set<Draw>().SingleAsync(d => d.Id == draws[1].Id, Ct);
        var merged = await db.Set<Draw>().SingleAsync(d => d.Id == draws[0].Id, Ct);

        moved.MoveTo(b);
        merged.MergeInto(draws[2]);
        await db.SaveChangesAsync(Ct);

        Assert.Equal([null, 2, 1, 1], await SequencesAsync(draws));
    }

    [Fact]
    public async Task The_migration_s_numbering_step_counts_and_numbers_parts_by_the_references_columns()
    {
        RequireServer();
        var (a, b) = (Tapline.Named("a"), Tapline.Named("b"));
        var fill = Draw.At(a, 20);
        Draw[] draws = [Draw.At(a, 10), fill, Draw.At(a, 30, fill: fill), Draw.At(b, 5)];
        await SaveAsync([a, b], draws);
        await using var db = Open();
        await db.Set<Draw>().ExecuteUpdateAsync(s => s.SetProperty(d => d.Sequence, 7), Ct);
        var model = db.GetService<IDesignTimeModel>().Model;
        var draw = model.FindEntityType(typeof(Draw))!;
        var step = NumberedMigration.Numbering(draw.GetTableName()!, draw.GetSchema(), draw.FindProperty(nameof(Draw.Sequence))!.GetColumnName());

        var commands = db.GetService<IMigrationsSqlGenerator>().Generate([step], model);
        var numbering = Assert.Single(commands, static c => c.CommandText.Contains("rask_counted", StringComparison.Ordinal));
        await db.Database.ExecuteSqlRawAsync(numbering.CommandText, Ct);

        Assert.Equal([1, 2, 2, 1], await SequencesAsync(draws));
    }

    [Fact]
    public async Task A_reference_s_id_and_two_rows_references_are_read_as_their_columns()
    {
        RequireServer();
        var (a, b) = (Tapline.Named("a"), Tapline.Named("b"));
        var fill = Draw.At(a, 20);
        await SaveAsync([a, b], Draw.At(a, 10), fill, Draw.At(b, 30, fill: fill));
        await using var db = Open();
        List<TaplineId?> wanted = [b.Id];

        var onB = await db.Set<Draw>().Where(d => wanted.Contains((TaplineId?)d.Tapline)).Select(d => (TaplineId?)d.Tapline).ToListAsync(Ct);
        var sharing = await db.Set<Draw>().CountAsync(d => db.Set<Draw>().Any(o => o.Id != d.Id && o.Tapline == d.Tapline), Ct);

        Assert.Equal([(TaplineId?)b.Id], onB);
        Assert.Equal(2, sharing);
    }

    [Fact]
    public async Task ExecuteUpdate_and_ExecuteDelete_take_a_reference_in_their_predicate_and_setters()
    {
        RequireServer();
        var (a, b) = (Tapline.Named("a"), Tapline.Named("b"));
        var fill = Draw.At(a, 20);
        Draw[] draws = [Draw.At(a, 10), fill, Draw.At(b, 30, fill: fill)];
        await SaveAsync([a, b], draws);

        var (moved, deleted) = await OnTheSurface(async () => (
            await Draw.Where(d => d.Tapline == a.Id && d.Fill == null).ExecuteUpdate(s => s.SetProperty(d => d.Tapline, b.Id), Ct),
            await Draw.Where(d => d.Fill != null && d.MergedInto == null).ExecuteDelete(Ct)));

        Assert.Equal((2, 1), (moved, deleted));
        await using var db = Open();
        Assert.Equal(2, await db.Set<Draw>().CountAsync(d => d.Tapline == b.Id, Ct));
    }

    private protected override BelongsToHelpersDbContext Open() => Leg.Open<BelongsToHelpersDbContext>(o => new BelongsToHelpersDbContext(o));

    private async Task SaveAsync(Tapline[] taplines, params Draw[] draws)
    {
        await using var db = Open();
        db.AddRange(taplines);
        db.AddRange(draws);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<int?[]> SequencesAsync(IEnumerable<Draw> draws)
    {
        await using var db = Open();
        var stored = await db.Set<Draw>().ToDictionaryAsync(d => d.Id, d => d.Sequence, Ct);
        return [.. draws.Select(d => stored[d.Id])];
    }
}

// Db.Configure is process-wide (ExecuteUpdate), so the SQLite leg runs in a collection that runs alone, as the servers' do.
[Collection(SqlServerCollection.Name)]
public sealed class SqliteBelongsToHelpersParityTests() : BelongsToHelpersParityTests(ProviderLeg.Sqlite("belongs-helpers"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerBelongsToHelpersParityTests() : BelongsToHelpersParityTests(ProviderLeg.SqlServer("rask_e2e_belongs_helpers"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresBelongsToHelpersParityTests() : BelongsToHelpersParityTests(ProviderLeg.Postgres(BelongsToHelpersDbContext.Schema));
