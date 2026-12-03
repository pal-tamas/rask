using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>A reading as an app that keeps moments as the wall clock maps it, and when it was filed, always as UTC.</summary>
public sealed class WallReading
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public ReadingAt? At { get; set; }

    public ReadingAt? FiledAt { get; set; }
}

/// <summary>The readings of an app that keeps moments as the wall clock (<see cref="StoredTimes.Local" />).</summary>
public sealed class WallMomentDbContext(DbContextOptions<WallMomentDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_wall_moments";

    public DbSet<WallReading> Readings => Set<WallReading>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        var reading = modelBuilder.Entity<WallReading>();
        ValueObjectColumn.Map<ReadingAt, DateTime>(reading.Property(r => r.At), v => v.Utc.UtcDateTime);
        ValueObjectColumn.Map<ReadingAt, DateTime>(reading.Property(r => r.FiledAt), v => v.Utc.UtcDateTime);
        reading.Property(r => r.FiledAt).StoredInUtc();
    }
}

/// <summary>
///     An app that keeps moments as the wall clock (<see cref="StoredTimes.Local" />) on every provider — SQL Server's
///     <c>datetime2</c>, SQLite's text, PostgreSQL's <c>timestamp without time zone</c>: the column holds Budapest's clock, a query's moment is compared with it on that clock,
///     the day is the column's own date, the hour shown twice reads back as its first occurrence, and a column marked
///     StoredInUtc keeps the instant beside it.
/// </summary>
public abstract class MomentLocalParityTests(ProviderLeg leg) : ParityTests<WallMomentDbContext>(leg)
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public async Task A_moment_is_stored_as_the_wall_clock_and_read_back_as_its_instant()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();

        var stored = await Stored(db, nameof(WallReading.At), "summer-noon");
        var filed = await Stored(db, nameof(WallReading.FiledAt), "summer-noon");
        var read = await db.Readings.SingleAsync(r => r.Code == "summer-noon", Ct);

        Assert.Equal(new DateTime(2026, 7, 8, 12, 0, 0), stored);
        Assert.Equal(new DateTime(2026, 7, 8, 10, 0, 0), filed);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 10, 0, 0, TimeSpan.Zero), read.At!.Utc);
        Assert.Equal(read.At.Utc, read.FiledAt!.Utc);
    }

    [Fact]
    public async Task The_second_occurrence_of_the_repeated_hour_reads_back_as_the_first()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();

        var stored = await Stored(db, nameof(WallReading.At), "second-0230");
        var read = await db.Readings.SingleAsync(r => r.Code == "second-0230", Ct);

        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), stored);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), read.At!.Utc);
    }

    [Fact]
    public async Task A_query_s_moment_is_compared_with_the_column_on_the_same_wall_clock()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();
        var since = ReadingAt.Create(new DateTime(2026, 10, 24, 23, 0, 0, DateTimeKind.Utc)); // 01:00 in Budapest
        var filedSince = ReadingAt.Create(new DateTime(2026, 10, 24, 23, 0, 0, DateTimeKind.Utc));

        var after = await db.Readings.Where(r => r.At > since).OrderBy(r => r.Code).Select(r => r.Code).ToListAsync(Ct);
        var filedAfter = await db.Readings.Where(r => r.FiledAt > filedSince).OrderBy(r => r.Code).Select(r => r.Code).ToListAsync(Ct);
        var earliest = await db.Readings.MinAsync(r => r.At, Ct);

        Assert.Equal(["first-0230", "second-0230"], after);
        Assert.Equal(["first-0230", "second-0230"], filedAfter);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 10, 0, 0, TimeSpan.Zero), earliest!.Utc);
    }

    [Fact]
    public async Task The_instant_read_in_a_query_compares_orders_and_projects_as_under_UTC()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();
        var since = new DateTimeOffset(2026, 10, 24, 23, 0, 0, TimeSpan.Zero); // 01:00 in Budapest

        var after = await db.Readings.Where(r => r.At!.Utc > since).OrderBy(r => r.Code).Select(r => r.Code).ToListAsync(Ct);
        var ordered = await db.Readings.OrderByDescending(r => r.At!.Utc).ThenBy(r => r.Code).Select(r => r.Code).ToListAsync(Ct);
        var earliest = await db.Readings.MinAsync(r => r.At!.Utc, Ct);
        var latest = await db.Readings.MaxAsync(r => r.At!.Utc, Ct);
        var projected = await db.Readings.Where(r => r.Code == "summer-noon").Select(r => r.At!.Utc.UtcDateTime).SingleAsync(Ct);

        Assert.Equal(["first-0230", "second-0230"], after);
        Assert.Equal(["first-0230", "second-0230", "late-evening", "summer-noon"], ordered);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 10, 0, 0, TimeSpan.Zero), earliest);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), latest);
        Assert.Equal(new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc), projected);
    }

    [Fact]
    public async Task Moments_group_by_the_wall_clock_s_own_day()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();

        var days = await db.Readings.GroupBy(r => r.At!.Day).Select(g => new { Day = g.Key, Count = g.Count() })
            .OrderBy(g => g.Day).ToListAsync(Ct);
        var filedOnTheDay = await db.Readings.CountAsync(r => r.FiledAt!.Day == new DateOnly(2026, 10, 25), Ct);

        Assert.Equal([(new DateOnly(2026, 7, 8), 1), (new DateOnly(2026, 10, 25), 3)], days.Select(d => (d.Day, d.Count)));
        Assert.Equal(3, filedOnTheDay);
    }

    [Fact]
    public async Task FilterBetween_two_and_two_fifty_nine_on_the_night_the_clocks_go_back_holds_both_passes_kept_on_the_wall_clock()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        var sunday = new DateOnly(2031, 10, 26);
        await using (var seeding = Open())
        {
            seeding.Readings.AddRange(
                Read("before", new DateTime(2031, 10, 25, 23, 59, 0, DateTimeKind.Utc)),
                Read("first-0230", new DateTime(2031, 10, 26, 0, 30, 0, DateTimeKind.Utc)),
                Read("second-0230", new DateTime(2031, 10, 26, 1, 30, 0, DateTimeKind.Utc)),
                Read("three", new DateTime(2031, 10, 26, 2, 0, 0, DateTimeKind.Utc)));
            await seeding.SaveChangesAsync(Ct);
        }

        await using var db = Open();

        var inside = await db.Readings.FilterBetween(r => r.At, sunday, new TimeOnly(2, 0), sunday, new TimeOnly(2, 59))
            .OrderBy(r => r.Code).Select(r => r.Code).ToListAsync(Ct);
        var spring = await db.Readings.FilterBetween(r => r.At, new DateOnly(2031, 3, 30), new TimeOnly(2, 15), new DateOnly(2031, 3, 30), new TimeOnly(2, 45)).CountAsync(Ct);

        Assert.Equal(["first-0230", "second-0230"], inside);
        Assert.Equal(0, spring);
    }

    private protected override WallMomentDbContext Open()
    {
        // EF Core keeps one model per context type, built as it is first asked for: built here, while the app keeps the wall clock.
        using var local = AmbientClock.UseStoredTimes(StoredTimes.Local);
        var db = Leg.Open<WallMomentDbContext>(static o => new WallMomentDbContext(o));
        _ = db.Model;
        _ = db.GetService<IDesignTimeModel>().Model;
        return db;
    }

    // What the column holds, read as the DateTime it is: the names as the model gives them.
    private static async Task<DateTime> Stored(WallMomentDbContext db, string property, string code)
    {
        var entity = db.Model.FindEntityType(typeof(WallReading))!;
        var quote = db.Database.IsSqlServer() ? ("[", "]") : ("\"", "\"");
        string Quoted(string name) => quote.Item1 + name + quote.Item2;
        var table = entity.GetSchema() is { } schema ? Quoted(schema) + "." + Quoted(entity.GetTableName()!) : Quoted(entity.GetTableName()!);
        var sql = $"SELECT {Quoted(entity.FindProperty(property)!.GetColumnName())} AS {Quoted("Value")} FROM {table} "
                  + $"WHERE {Quoted(entity.FindProperty(nameof(WallReading.Code))!.GetColumnName())} = '{code}'";
#pragma warning disable EF1002 // the names are the model's, the code the test's own constant
        return await db.Database.SqlQueryRaw<DateTime>(sql).SingleAsync(Ct);
#pragma warning restore EF1002
    }

    private async Task Seed()
    {
        await using var db = Open();
        db.Readings.AddRange(
            Read("first-0230", new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc)),
            Read("second-0230", new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc)),
            Read("late-evening", new DateTime(2026, 10, 24, 22, 30, 0, DateTimeKind.Utc)),
            Read("summer-noon", new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc)));
        await db.SaveChangesAsync(Ct);
    }

    private static WallReading Read(string code, DateTime utc) =>
        new() { Code = code, At = ReadingAt.Create(utc), FiledAt = ReadingAt.Create(utc) };
}

public sealed class SqliteMomentLocalParityTests() : MomentLocalParityTests(ProviderLeg.Sqlite("wall-moments"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerMomentLocalParityTests() : MomentLocalParityTests(ProviderLeg.SqlServer("rask_e2e_wall_moments"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresMomentLocalParityTests() : MomentLocalParityTests(ProviderLeg.Postgres(WallMomentDbContext.Schema));
