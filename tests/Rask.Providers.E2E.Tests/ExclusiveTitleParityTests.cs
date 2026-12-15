using Microsoft.EntityFrameworkCore;

namespace Rask.Providers.E2E.Tests;

/// <summary>A crew that keeps watch at a berth: an aggregate a watch refers to, named by its <c>Name</c>; deleted, it stays as a marked row.</summary>
public sealed class WatchCrew : Aggregate<Guid>, ISoftDeletes
{
    private WatchCrew() { } // EF materialization

    public string Name { get; private set; } = "";

    public static WatchCrew Named(string name) => new() { Id = Guid.NewGuid(), Name = name };
}

/// <summary>The days a watch is kept: from a day, to the day it is handed over (that day no longer its), or open.</summary>
public sealed record WatchDays(DateOnly From, DateOnly? To);

/// <summary>A crew's watch at a berth — one crew per berth at a time — titled by the crew it belongs to.</summary>
public sealed class BerthWatch : Aggregate<Guid>, IDeletable
{
    private BerthWatch() { } // EF materialization

    [Title]
    public BelongsTo<WatchCrew> Crew { get; private set; }

    public string Berth { get; private set; } = "";

    public required WatchDays Days { get; set; }

    public static BerthWatch Of(WatchCrew crew, string berth, DateOnly from, DateOnly? to) =>
        new() { Id = Guid.NewGuid(), Crew = crew, Berth = berth, Days = new WatchDays(from, to) };
}

public sealed class BerthWatchDbContext(DbContextOptions<BerthWatchDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_exclusive_title";

    // A reference read as its column on every leg, as a RaskDbContext reads it.
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<WatchCrew>(b => b.Property(c => c.Name).HasMaxLength(40));
        modelBuilder.Entity<BerthWatch>(b =>
        {
            b.Property(w => w.Berth).HasMaxLength(20);
            b.ComplexProperty(w => w.Days);
            // What the generated model does for `WatchDays : Range(From, To), Exclusive<…>` keyed by the berth.
            ExclusiveRanges.Declare(b, nameof(BerthWatch.Days), tenant: false, by: [], values: [nameof(BerthWatch.Berth)], rows: null, condition: null);
        });
        modelBuilder.ApplyRaskConventions(this);
    }
}

/// <summary>
///     The row an exclusive range's refusal names, on every provider: a <c>[Title] BelongsTo&lt;X&gt;</c> names it by the
///     row it points at — "This period overlaps North Crew, …" — read once by its key; and a refusal whose title row
///     cannot be read (a deleted crew) names the row by its type instead, with no exception.
/// </summary>
public abstract class ExclusiveTitleParityTests(ProviderLeg leg) : ParityTests<BerthWatchDbContext>(leg)
{
    private static readonly DateOnly Day = new(2026, 3, 1);

    [Fact]
    public async Task An_overlap_names_the_watch_it_meets_by_the_crew_its_title_points_at()
    {
        RequireServer();
        var north = WatchCrew.Named("North Crew");
        var south = WatchCrew.Named("South Crew");
        await SaveAsync(north, south);
        await SaveAsync(BerthWatch.Of(north, "B-1", Day, Day.AddDays(5)));

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(BerthWatch.Of(south, "B-1", Day.AddDays(3), null)));

        var said = Assert.Single(refused.Errors["Days"]);
        Assert.StartsWith("This period overlaps North Crew, ", said, StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task An_overlap_whose_title_row_cannot_be_read_names_the_watch_by_its_type()
    {
        RequireServer();
        var north = WatchCrew.Named("North Crew");
        var south = WatchCrew.Named("South Crew");
        await SaveAsync(north, south);
        await SaveAsync(BerthWatch.Of(north, "B-1", Day, null));
        await using (var db = Open())
        {
            // The crew is deleted — marked, so the watch's id still points at its row — and no read sees it any more.
            db.Remove(await db.Set<WatchCrew>().SingleAsync(c => c.Id == north.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SaveAsync(BerthWatch.Of(south, "B-1", Day.AddDays(1), Day.AddDays(2))));

        var said = Assert.Single(refused.Errors["Days"]);
        Assert.StartsWith("This period overlaps Berth watch, ", said, StringComparison.Ordinal);
    }

    private protected override BerthWatchDbContext Open() => Leg.Open<BerthWatchDbContext>(o => new BerthWatchDbContext(o));

    private async Task SaveAsync(params object[] rows)
    {
        await using var db = Open();
        db.AddRange(rows);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<int> CountAsync()
    {
        await using var db = Open();
        return await db.Set<BerthWatch>().CountAsync(Ct);
    }
}

public sealed class SqliteExclusiveTitleParityTests() : ExclusiveTitleParityTests(ProviderLeg.Sqlite("exclusive-title"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerExclusiveTitleParityTests() : ExclusiveTitleParityTests(ProviderLeg.SqlServer("rask_e2e_exclusive_title"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresExclusiveTitleParityTests() : ExclusiveTitleParityTests(ProviderLeg.Postgres(BerthWatchDbContext.Schema));
