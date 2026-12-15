using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Rask.Data;

namespace Rask.Postgres.Tests;

/// <summary>The days a desk is booked: a value object of its own two columns, half-open.</summary>
public sealed record Stay(DateOnly From, DateOnly? To);

/// <summary>A desk booked for days; a booking without a desk is no desk's.</summary>
public sealed class DeskBooking
{
    public int Id { get; set; }

    public int? DeskId { get; set; }

    public string Floor { get; set; } = "";

    public required Stay Stay { get; set; }

    public bool Cancelled { get; set; }
}

public sealed class DeskBookingContext(DbContextOptions<DeskBookingContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        // What the generated model does for `Stay : Exclusive, ExclusiveWhen<DeskBooking>`.
        var booking = modelBuilder.Entity<DeskBooking>();
        booking.ComplexProperty(b => b.Stay);
        Expression<Func<DeskBooking, bool>> live = b => !b.Cancelled;
        ExclusiveRanges.Declare(
            booking, nameof(DeskBooking.Stay), tenant: false, by: [], values: [nameof(DeskBooking.Floor), nameof(DeskBooking.DeskId)], rows: live, condition: "Stay.When");
    }
}

/// <summary>A room let by whole days: a <c>DateRange</c>, its last day its own.</summary>
public sealed class RoomLet
{
    public int Id { get; set; }

    public int RoomNo { get; set; }

    public required Rask.Values.DateRange Days { get; set; }
}

public sealed class RoomLetContext(DbContextOptions<RoomLetContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var let = modelBuilder.Entity<RoomLet>();
        let.ComplexProperty(l => l.Days, days =>
        {
            ValueObjectColumn.Held(days.Property(d => d.From), "DaysFrom");
            ValueObjectColumn.Held(days.Property(d => d.To), "DaysTo");
        });
        ExclusiveRanges.Declare(let, nameof(RoomLet.Days), tenant: false, by: [], values: [nameof(RoomLet.RoomNo)], rows: null, condition: null);
    }
}

/// <summary>An exclusive range on PostgreSQL, as the schema script writes it: an exclusion constraint.</summary>
public sealed class ExclusiveScriptTests
{
    private static readonly IServiceProvider Services = new ConfigurationServices(new ConfigurationBuilder()
        .AddInMemoryCollection([new KeyValuePair<string, string?>("Rask:ConnectionStrings:App", "Host=localhost;Database=rask")])
        .Build());

    [Fact]
    public void The_schema_holds_the_rule_by_an_exclusion_over_btree_gist()
    {
        using var context = new DeskBookingContext(new DbContextOptionsBuilder<DeskBookingContext>().UseRaskPostgres(Services).Options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("CREATE EXTENSION IF NOT EXISTS btree_gist;", script, StringComparison.Ordinal);
        Assert.Equal(
            "ALTER TABLE \"desk_bookings\" ADD CONSTRAINT \"xc_desk_bookings_floor_desk_id_stay_from\" EXCLUDE USING gist "
            + "(\"floor\" WITH =, \"desk_id\" WITH =, daterange(\"stay_from\", \"stay_to\", '[)') WITH &&) WHERE (cancelled = FALSE);",
            script.Split('\n').Single(static l => l.Contains("EXCLUDE USING gist", StringComparison.Ordinal)).Trim());
        Assert.True(
            script.IndexOf("CREATE TABLE desk_bookings", StringComparison.Ordinal) < script.IndexOf("EXCLUDE USING gist", StringComparison.Ordinal));
    }

    [Fact]
    public void A_date_range_is_held_as_the_closed_range_of_its_days()
    {
        using var context = new RoomLetContext(new DbContextOptionsBuilder<RoomLetContext>().UseRaskPostgres(Services).Options);

        var script = context.Database.GenerateCreateScript();

        Assert.Contains("daterange(\"days_from\", \"days_to\", '[]') WITH &&", script, StringComparison.Ordinal);
    }

    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
