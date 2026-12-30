using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>When a parcel happened.</summary>
public sealed partial record ParcelAt(DateTime Value) : Moment(Value);

public sealed class RangeVehicle
{
    public int Id { get; set; }

    public string Plate { get; set; } = "";

    public DateRange? Rental { get; set; }
}

public sealed class RangeParcel
{
    public int Id { get; set; }

    public int VehicleId { get; set; }

    public string Code { get; set; } = "";

    public required ParcelAt At { get; set; }
}

/// <summary>Date ranges mapped as a Rask context's generated model maps them: two date columns, named after the property.</summary>
public sealed class RangeDbContext(DbContextOptions<RangeDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_ranges";

    public DbSet<RangeVehicle> Vehicles => Set<RangeVehicle>();

    public DbSet<RangeParcel> Parcels => Set<RangeParcel>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<RangeVehicle>().ComplexProperty(v => v.Rental, rental =>
        {
            ValueObjectColumn.Held(rental.Property(r => r.From), "RentalFrom");
            ValueObjectColumn.Held(rental.Property(r => r.To), "RentalTo");
        });
        ValueObjectColumn.Map(modelBuilder.Entity<RangeParcel>().Property(f => f.At), (ParcelAt m) => m.Utc.UtcDateTime);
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

        var columns = db.Model.FindEntityType(typeof(RangeVehicle))!.FindComplexProperty(nameof(RangeVehicle.Rental))!.ComplexType
            .GetProperties().Select(p => p.GetColumnName()).Order(StringComparer.Ordinal);
        var october = await db.Vehicles.Where(v => v.Plate == "OCT-001").Select(v => v.Rental).SingleAsync(Ct);
        var none = await db.Vehicles.Where(v => v.Plate == "NONE-01").Select(v => v.Rental).SingleAsync(Ct);

        Assert.Equal(["RentalFrom", "RentalTo"], columns);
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

        var rentaled = await db.Parcels
            .Where(f => db.Vehicles.Any(v => v.Id == f.VehicleId && v.Rental!.Contains(f.At)))
            .OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);

        Assert.Equal(["first-0230", "last-evening", "november", "second-0230"], rentaled);
    }

    [Fact]
    public async Task A_range_the_query_is_handed_compares_its_ends_as_parameters()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();
        var lastDay = DateRange.Of(new DateOnly(2026, 10, 25));

        var onTheDay = await db.Parcels.Where(f => lastDay.Contains(f.At)).OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);
        var rentaledThatDay = await db.Vehicles.Where(v => v.Rental!.Contains(new DateOnly(2026, 10, 25))).Select(v => v.Plate).ToListAsync(Ct);

        Assert.Equal(["first-0230", "last-evening", "second-0230"], onTheDay);
        Assert.Equal(["OCT-001"], rentaledThatDay);
    }

    [Fact]
    public async Task Overlaps_reads_both_ends_of_both_ranges_and_meeting_on_one_day_overlaps()
    {
        RequireServer();
        await Seed();
        await using var db = Open();
        var december = DateRange.Month(2026, 12);
        var lastDayOfOctober = DateRange.Create(new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 31));

        var inDecember = await db.Vehicles.Where(v => v.Rental!.Overlaps(december)).Select(v => v.Plate).ToListAsync(Ct);
        var touching = await db.Vehicles.Where(v => v.Rental!.Overlaps(lastDayOfOctober)).Select(v => v.Plate).ToListAsync(Ct);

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
        var workDay = DateRange.Of(new DateOnly(2026, 10, 24)).StartingAt(new TimeOnly(6, 0)); // 25 hours: summer time ends

        var held = await db.Parcels.Where(f => workDay.Contains(f.At)).OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);

        Assert.Equal(["first-0230", "second-0230"], held);
    }

    private protected override RangeDbContext Open() => Leg.Open<RangeDbContext>(static o => new RangeDbContext(o));

    private async Task Seed()
    {
        await using var db = Open();
        var october = new RangeVehicle { Plate = "OCT-001", Rental = DateRange.Create(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 25)) };
        var november = new RangeVehicle { Plate = "NOV-001", Rental = DateRange.Create(new DateOnly(2026, 10, 26), new DateOnly(2026, 11, 30)) };
        var none = new RangeVehicle { Plate = "NONE-01" };
        db.Vehicles.AddRange(october, november, none);
        await db.SaveChangesAsync(Ct);

        db.Parcels.AddRange(
            Packed(october, "before", new DateTime(2026, 9, 30, 21, 59, 0, DateTimeKind.Utc)),        // 23:59 on Sep 30 in Budapest
            Packed(october, "first-0230", new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc)),   // 02:30, the first time
            Packed(october, "second-0230", new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc)),  // 02:30, the second time
            Packed(october, "last-evening", new DateTime(2026, 10, 25, 22, 59, 0, DateTimeKind.Utc)), // 23:59 on the last day
            Packed(october, "after", new DateTime(2026, 10, 25, 23, 0, 0, DateTimeKind.Utc)),        // 00:00 the day after
            Packed(november, "november", new DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc)),
            Packed(none, "no-rental", new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc)));
        await db.SaveChangesAsync(Ct);
    }

    private static RangeParcel Packed(RangeVehicle vehicle, string code, DateTime utc) =>
        new() { VehicleId = vehicle.Id, Code = code, At = ParcelAt.Create(utc) };
}

public sealed class SqliteDateRangeParityTests() : DateRangeParityTests(ProviderLeg.Sqlite("ranges"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerDateRangeParityTests() : DateRangeParityTests(ProviderLeg.SqlServer("rask_e2e_ranges"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresDateRangeParityTests() : DateRangeParityTests(ProviderLeg.Postgres(RangeDbContext.Schema));
