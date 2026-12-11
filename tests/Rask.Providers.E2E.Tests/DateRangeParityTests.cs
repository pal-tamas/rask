using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>When a fueling happened.</summary>
public sealed partial record FuelingAt(DateTime Value) : Moment(Value);

public sealed class RangeVehicle
{
    public int Id { get; set; }

    public string Plate { get; set; } = "";

    public DateRange? Refund { get; set; }
}

public sealed class RangeFueling
{
    public int Id { get; set; }

    public int VehicleId { get; set; }

    public string Code { get; set; } = "";

    public required FuelingAt At { get; set; }
}

/// <summary>Date ranges mapped as a Rask context's generated model maps them: two date columns, named after the property.</summary>
public sealed class RangeDbContext(DbContextOptions<RangeDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_ranges";

    public DbSet<RangeVehicle> Vehicles => Set<RangeVehicle>();

    public DbSet<RangeFueling> Fuelings => Set<RangeFueling>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<RangeVehicle>().ComplexProperty(v => v.Refund, refund =>
        {
            ValueObjectColumn.Held(refund.Property(r => r.From), "RefundFrom");
            ValueObjectColumn.Held(refund.Property(r => r.To), "RefundTo");
        });
        ValueObjectColumn.Map(modelBuilder.Entity<RangeFueling>().Property(f => f.At), (FuelingAt m) => m.Utc.UtcDateTime);
    }
}

/// <summary>
///     A <see cref="DateRange" /> in a query, on every provider: <c>Contains</c> holds the whole last day on the app's
///     calendar — across the night summer time ends —, <c>Overlaps</c> reads both ends of both, a range the query was
///     handed compares as two parameters, and the same days starting at six stop short of the next six.
/// </summary>
public abstract class DateRangeParityTests(ProviderLeg leg) : ParityTests<RangeDbContext>(leg)
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public async Task A_date_range_is_stored_in_its_two_columns_and_read_back_equal()
    {
        RequireServer();
        await Seed();
        await using var db = Open();

        var columns = db.Model.FindEntityType(typeof(RangeVehicle))!.FindComplexProperty(nameof(RangeVehicle.Refund))!.ComplexType
            .GetProperties().Select(p => p.GetColumnName()).Order(StringComparer.Ordinal);
        var october = await db.Vehicles.Where(v => v.Plate == "OCT-001").Select(v => v.Refund).SingleAsync(Ct);
        var none = await db.Vehicles.Where(v => v.Plate == "NONE-01").Select(v => v.Refund).SingleAsync(Ct);

        Assert.Equal(["RefundFrom", "RefundTo"], columns);
        Assert.Equal(DateRange.Create(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 25)), october);
        Assert.Null(none);
    }

    [Fact]
    public async Task A_date_range_holds_every_moment_of_its_last_day_on_the_app_s_calendar()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();

        var refunded = await db.Fuelings
            .Where(f => db.Vehicles.Any(v => v.Id == f.VehicleId && v.Refund!.Contains(f.At)))
            .OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);

        Assert.Equal(["first-0230", "last-evening", "november", "second-0230"], refunded);
    }

    [Fact]
    public async Task A_range_the_query_is_handed_compares_its_ends_as_parameters()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();
        var lastDay = DateRange.Of(new DateOnly(2026, 10, 25));

        var onTheDay = await db.Fuelings.Where(f => lastDay.Contains(f.At)).OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);
        var refundedThatDay = await db.Vehicles.Where(v => v.Refund!.Contains(new DateOnly(2026, 10, 25))).Select(v => v.Plate).ToListAsync(Ct);

        Assert.Equal(["first-0230", "last-evening", "second-0230"], onTheDay);
        Assert.Equal(["OCT-001"], refundedThatDay);
    }

    [Fact]
    public async Task Overlaps_reads_both_ends_of_both_ranges_and_meeting_on_one_day_overlaps()
    {
        RequireServer();
        await Seed();
        await using var db = Open();
        var december = DateRange.Month(2026, 12);
        var lastDayOfOctober = DateRange.Create(new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 31));

        var inDecember = await db.Vehicles.Where(v => v.Refund!.Overlaps(december)).Select(v => v.Plate).ToListAsync(Ct);
        var touching = await db.Vehicles.Where(v => v.Refund!.Overlaps(lastDayOfOctober)).Select(v => v.Plate).ToListAsync(Ct);

        Assert.Empty(inDecember);
        Assert.Equal(["NOV-001", "OCT-001"], touching.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Days_starting_at_six_compare_the_moment_column_with_two_instants_across_the_long_night()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();
        var fuelDay = DateRange.Of(new DateOnly(2026, 10, 24)).StartingAt(new TimeOnly(6, 0)); // 25 hours: summer time ends

        var held = await db.Fuelings.Where(f => fuelDay.Contains(f.At)).OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);

        Assert.Equal(["first-0230", "second-0230"], held);
    }

    private protected override RangeDbContext Open() => Leg.Open<RangeDbContext>(static o => new RangeDbContext(o));

    private async Task Seed()
    {
        await using var db = Open();
        var october = new RangeVehicle { Plate = "OCT-001", Refund = DateRange.Create(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 25)) };
        var november = new RangeVehicle { Plate = "NOV-001", Refund = DateRange.Create(new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 30)) };
        var none = new RangeVehicle { Plate = "NONE-01" };
        db.Vehicles.AddRange(october, november, none);
        await db.SaveChangesAsync(Ct);

        db.Fuelings.AddRange(
            Fueled(october, "before", new DateTime(2026, 9, 30, 21, 59, 0, DateTimeKind.Utc)),        // 23:59 on Sep 30 in Budapest
            Fueled(october, "first-0230", new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc)),   // 02:30, the first time
            Fueled(october, "second-0230", new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc)),  // 02:30, the second time
            Fueled(october, "last-evening", new DateTime(2026, 10, 25, 22, 59, 0, DateTimeKind.Utc)), // 23:59 on the last day
            Fueled(october, "after", new DateTime(2026, 10, 25, 23, 0, 0, DateTimeKind.Utc)),        // 00:00 the day after
            Fueled(november, "november", new DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc)),
            Fueled(none, "no-refund", new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc)));
        await db.SaveChangesAsync(Ct);
    }

    private static RangeFueling Fueled(RangeVehicle vehicle, string code, DateTime utc) =>
        new() { VehicleId = vehicle.Id, Code = code, At = FuelingAt.Create(utc) };
}

public sealed class SqliteDateRangeParityTests() : DateRangeParityTests(ProviderLeg.Sqlite("ranges"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerDateRangeParityTests() : DateRangeParityTests(ProviderLeg.SqlServer("rask_e2e_ranges"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresDateRangeParityTests() : DateRangeParityTests(ProviderLeg.Postgres(RangeDbContext.Schema));
