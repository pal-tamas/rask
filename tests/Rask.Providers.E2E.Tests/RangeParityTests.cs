using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Providers.E2E.Tests;

/// <summary>The day a vehicle's refund starts or ends on.</summary>
public sealed partial record RefundDay(DateOnly Value) : Day(Value);

/// <summary>The days a vehicle is refunded for, its last day whole.</summary>
public sealed partial record RefundDays : DayRange<RefundDay>;

/// <summary>When a fueling happened.</summary>
public sealed partial record FuelingAt(DateTime Value) : Moment(Value);

/// <summary>A stretch of time a shift covers, half-open.</summary>
public sealed partial record ShiftTime : MomentRange<FuelingAt>;

public sealed class RangeVehicle
{
    public int Id { get; set; }

    public string Plate { get; set; } = "";

    public RefundDays? Refund { get; set; }
}

public sealed class RangeFueling
{
    public int Id { get; set; }

    public int VehicleId { get; set; }

    public string Code { get; set; } = "";

    public required FuelingAt At { get; set; }
}

public sealed class RangeShift
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public required ShiftTime Time { get; set; }
}

/// <summary>Ranges mapped as a Rask context's generated model maps them: two columns, each its end's own.</summary>
public sealed class RangeDbContext(DbContextOptions<RangeDbContext> options) : DbContext(options)
{
    public const string Schema = "rask_ranges";

    public DbSet<RangeVehicle> Vehicles => Set<RangeVehicle>();

    public DbSet<RangeFueling> Fuelings => Set<RangeFueling>();

    public DbSet<RangeShift> Shifts => Set<RangeShift>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) => ValueObjectQueryOptionsExtension.Add(optionsBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Database.IsSqlite() ? null : Schema);
        modelBuilder.Entity<RangeVehicle>().ComplexProperty(v => v.Refund, refund =>
        {
            ValueObjectColumn.Held(ValueObjectColumn.Map(refund.Property(r => r.From), (RefundDay d) => d.Value), "RefundFrom");
            ValueObjectColumn.Held(ValueObjectColumn.Map(refund.Property(r => r.To), (RefundDay d) => d.Value), "RefundTo");
        });
        ValueObjectColumn.Map(modelBuilder.Entity<RangeFueling>().Property(f => f.At), (FuelingAt m) => m.Utc.UtcDateTime);
        var shift = modelBuilder.Entity<RangeShift>();
        shift.ComplexProperty(s => s.Time, time =>
        {
            ValueObjectColumn.Map(time.Property(t => t.From), (FuelingAt m) => m.Utc.UtcDateTime);
            ValueObjectColumn.Map(time.Property(t => t.To), (FuelingAt m) => m.Utc.UtcDateTime);
        });
        shift.Columns(s => s.Time, "StartDate", "EndDate");
    }
}

/// <summary>
///     A <see cref="DayRange{TDay}" /> and a <see cref="MomentRange{TMoment}" /> in a query, on every provider: a day range's
///     <c>Contains</c> holds the whole last day on the app's calendar — across the night summer time ends — an open end
///     reaches every later day, a moment range stops short of its end, and <c>Overlaps</c> reads both ends of both.
/// </summary>
public abstract class RangeParityTests(ProviderLeg leg) : ParityTests<RangeDbContext>(leg)
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public async Task A_day_range_is_stored_in_its_two_columns_and_read_back_equal()
    {
        RequireServer();
        await Seed();
        await using var db = Open();

        var columns = db.Model.FindEntityType(typeof(RangeVehicle))!.FindComplexProperty(nameof(RangeVehicle.Refund))!.ComplexType
            .GetProperties().Select(p => p.GetColumnName()).Order(StringComparer.Ordinal);
        var shiftColumns = db.Model.FindEntityType(typeof(RangeShift))!.FindComplexProperty(nameof(RangeShift.Time))!.ComplexType
            .GetProperties().Select(p => p.GetColumnName()).Order(StringComparer.Ordinal);
        var october = await db.Vehicles.Where(v => v.Plate == "OCT-001").Select(v => v.Refund).SingleAsync(Ct);
        var none = await db.Vehicles.Where(v => v.Plate == "NONE-01").Select(v => v.Refund).SingleAsync(Ct);

        Assert.Equal(["RefundFrom", "RefundTo"], columns);
        Assert.Equal(["EndDate", "StartDate"], shiftColumns);
        Assert.Equal(RefundDays.Create(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 25)), october);
        Assert.Null(none);
    }

    [Fact]
    public async Task A_day_range_holds_every_moment_of_its_last_day_on_the_app_s_calendar()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();

        var refunded = await db.Fuelings
            .Where(f => db.Vehicles.Any(v => v.Id == f.VehicleId && v.Refund!.Contains(f.At)))
            .OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);

        Assert.Equal(["first-0230", "last-evening", "open-later", "second-0230"], refunded);
    }

    [Fact]
    public async Task A_range_the_query_is_handed_compares_its_ends_as_parameters()
    {
        RequireServer();
        using var zone = AmbientClock.UseZone(Budapest);
        await Seed();
        await using var db = Open();
        var lastDay = RefundDays.Create(new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 25));
        var morning = ShiftTime.Create(new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc), new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc));

        var onTheDay = await db.Fuelings.Where(f => lastDay.Contains(f.At)).OrderBy(f => f.Code).Select(f => f.Code).ToListAsync(Ct);
        var inTheHour = await db.Fuelings.Where(f => morning.Contains(f.At)).Select(f => f.Code).ToListAsync(Ct);
        var refundedThatDay = await db.Vehicles.Where(v => v.Refund!.Contains(new DateOnly(2026, 10, 25))).Select(v => v.Plate).ToListAsync(Ct);

        Assert.Equal(["first-0230", "last-evening", "second-0230"], onTheDay);
        Assert.Equal(["first-0230"], inTheHour);
        Assert.Equal(["OCT-001"], refundedThatDay);
    }

    [Fact]
    public async Task Overlaps_reads_both_ends_of_both_ranges_and_an_open_end_reaches_on()
    {
        RequireServer();
        await Seed();
        await using var db = Open();
        var november = RefundDays.Create(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        var lastDayOfOctober = RefundDays.Create(new DateOnly(2026, 10, 25), new DateOnly(2026, 10, 31));
        var tenToNoon = ShiftTime.Create(new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc), new DateTime(2026, 7, 8, 12, 0, 0, DateTimeKind.Utc));

        var inNovember = await db.Vehicles.Where(v => v.Refund!.Overlaps(november)).Select(v => v.Plate).ToListAsync(Ct);
        var touching = await db.Vehicles.Where(v => v.Refund!.Overlaps(lastDayOfOctober)).Select(v => v.Plate).ToListAsync(Ct);
        var shifts = await db.Shifts.Where(s => s.Time.Overlaps(tenToNoon)).Select(s => s.Name).ToListAsync(Ct);

        Assert.Equal(["OPEN-01"], inNovember);
        Assert.Equal(["OCT-001", "OPEN-01"], touching.Order(StringComparer.Ordinal));
        Assert.Equal(["late"], shifts);
    }

    private protected override RangeDbContext Open() => Leg.Open<RangeDbContext>(static o => new RangeDbContext(o));

    private async Task Seed()
    {
        await using var db = Open();
        var october = new RangeVehicle { Plate = "OCT-001", Refund = RefundDays.Create(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 25)) };
        var open = new RangeVehicle { Plate = "OPEN-01", Refund = RefundDays.Create(new DateOnly(2026, 10, 26), null) };
        var none = new RangeVehicle { Plate = "NONE-01" };
        db.Vehicles.AddRange(october, open, none);
        db.Shifts.AddRange(
            new RangeShift { Name = "early", Time = ShiftTime.Create(new DateTime(2026, 7, 8, 6, 0, 0, DateTimeKind.Utc), new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc)) },
            new RangeShift { Name = "late", Time = ShiftTime.Create(new DateTime(2026, 7, 8, 11, 0, 0, DateTimeKind.Utc), null) });
        await db.SaveChangesAsync(Ct);

        db.Fuelings.AddRange(
            Fueled(october, "before", new DateTime(2026, 9, 30, 21, 59, 0, DateTimeKind.Utc)),        // 23:59 on Sep 30 in Budapest
            Fueled(october, "first-0230", new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc)),   // 02:30, the first time
            Fueled(october, "second-0230", new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc)),  // 02:30, the second time
            Fueled(october, "last-evening", new DateTime(2026, 10, 25, 22, 59, 0, DateTimeKind.Utc)), // 23:59 on the last day
            Fueled(october, "after", new DateTime(2026, 10, 25, 23, 0, 0, DateTimeKind.Utc)),        // 00:00 the day after
            Fueled(open, "open-later", new DateTime(2027, 3, 1, 8, 0, 0, DateTimeKind.Utc)),
            Fueled(none, "no-refund", new DateTime(2026, 10, 10, 8, 0, 0, DateTimeKind.Utc)));
        await db.SaveChangesAsync(Ct);
    }

    private static RangeFueling Fueled(RangeVehicle vehicle, string code, DateTime utc) =>
        new() { VehicleId = vehicle.Id, Code = code, At = FuelingAt.Create(utc) };
}

public sealed class SqliteRangeParityTests() : RangeParityTests(ProviderLeg.Sqlite("ranges"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerRangeParityTests() : RangeParityTests(ProviderLeg.SqlServer("rask_e2e_ranges"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresRangeParityTests() : RangeParityTests(ProviderLeg.Postgres(RangeDbContext.Schema));
