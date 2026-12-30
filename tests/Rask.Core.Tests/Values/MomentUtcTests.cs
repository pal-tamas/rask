using System.Globalization;
using System.Reflection;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Tests.Values;

// A moment is always UTC — in storage and in code: .Utc is the value, local time only at display (Format.Moment) and
// ingest (FromLocal), its day the day of Clock.Zone.
public sealed class MomentUtcTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public void Utc_is_the_instant_at_offset_zero_whatever_kind_of_DateTime_made_it()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var fromUtc = PrinterReading.Create(new DateTime(2026, 7, 8, 8, 0, 0, DateTimeKind.Utc));
        var fromColumn = PrinterReading.Create(new DateTime(2026, 7, 8, 8, 0, 0, DateTimeKind.Unspecified));

        Assert.Equal(new DateTimeOffset(2026, 7, 8, 8, 0, 0, TimeSpan.Zero), fromUtc.Utc);
        Assert.Equal(TimeSpan.Zero, fromUtc.Utc.Offset);
        Assert.Equal(fromUtc, fromColumn);
    }

    [Fact]
    public void Two_moments_are_equal_and_ordered_by_their_UTC_instant()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var earlier = PrinterReading.Create(new DateTime(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc));
        var later = PrinterReading.FromLocal(new DateTime(2026, 10, 25, 2, 30, 0), TimeZoneInfo.Utc);
        var same = PrinterReading.FromLocal(new DateTime(2026, 10, 25, 2, 30, 0), Budapest);

        Assert.True(earlier < later);
        Assert.Equal(earlier, same);
        Assert.Equal(TimeSpan.FromHours(2), later.Utc - earlier.Utc);
    }

    [Theory]
    [InlineData("2026-11-23T22:59:00Z", "2026-11-23")]
    [InlineData("2026-11-23T23:00:00Z", "2026-11-24")]
    [InlineData("2026-07-08T21:59:00Z", "2026-07-08")]
    [InlineData("2026-07-08T22:00:00Z", "2026-07-09")]
    public void Its_day_is_the_calendar_day_of_the_app_s_zone_not_of_UTC(string instant, string day)
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var reading = PrinterReading.Create(DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture).UtcDateTime);

        Assert.Equal(DateOnly.Parse(day, CultureInfo.InvariantCulture), reading.Day);
    }

    [Theory]
    [InlineData("2026-10-25T02:30:00", "2026-10-25T00:30:00Z")]
    [InlineData("2026-10-25T03:30:00", "2026-10-25T02:30:00Z")]
    [InlineData("2026-03-29T01:30:00", "2026-03-29T00:30:00Z")]
    [InlineData("2026-03-29T03:30:00", "2026-03-29T01:30:00Z")]
    public void A_local_time_taken_in_round_trips_through_its_UTC_instant_across_both_summer_time_changes(string local, string instant)
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var wall = DateTime.Parse(local, CultureInfo.InvariantCulture);

        var reading = PrinterReading.FromLocal(wall);
        var back = PrinterReading.Parse(reading.ToString());

        Assert.Equal(instant, reading.ToString());
        Assert.Equal(reading, back);
        Assert.Equal(wall, back.LocalIn(Budapest));
    }

    [Fact]
    public void Format_shows_a_moment_on_the_clocks_of_the_app_s_zone()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var reading = PrinterReading.Create(new DateTime(2026, 7, 8, 8, 5, 0, DateTimeKind.Utc));

        Assert.Equal(Format.Moment(new DateTime(2026, 7, 8, 8, 5, 0, DateTimeKind.Utc)), Format.Moment(reading));
        Assert.Contains("10:05", Format.Moment(reading), StringComparison.Ordinal);
        Assert.Equal(Format.Day(new DateOnly(2026, 7, 8)), Format.Day(reading));
    }

    [Fact]
    public void A_moment_that_may_not_be_after_now_is_refused_one_minute_after_Clock_Now()
    {
        using var clock = AmbientClock.Use(new ManualClock(new DateTimeOffset(2026, 7, 8, 8, 0, 0, TimeSpan.Zero)));
        using var zone = AmbientClock.UseZone(Budapest);

        var now = LoggedMoment.Create(new DateTime(2026, 7, 8, 8, 0, 0, DateTimeKind.Utc));
        var refusal = Assert.ThrowsAny<UnprocessableContent>(
            () => LoggedMoment.Create(new DateTime(2026, 7, 8, 8, 1, 0, DateTimeKind.Utc)));

        Assert.Equal(new DateTimeOffset(2026, 7, 8, 8, 0, 0, TimeSpan.Zero), now.Utc);
        Assert.NotNull(refusal);
    }

    [Fact]
    public void No_wall_clock_value_is_left_on_the_public_surface()
    {
        var momentValue = typeof(Moment).GetProperty("Value", BindingFlags.Public | BindingFlags.Instance);
        var readingValue = typeof(PrinterReading).GetProperty("Value", BindingFlags.Public | BindingFlags.Instance);
        var clock = typeof(Clock).GetMembers(BindingFlags.Public | BindingFlags.Static).Select(m => m.Name);

        Assert.Null(momentValue);
        Assert.Null(readingValue);
        Assert.DoesNotContain("Wall", clock);
        Assert.DoesNotContain("WallAt", clock);
        Assert.Null(typeof(Moment).GetProperty("Instant"));
    }
}

public sealed partial record LoggedMoment(DateTime Value) : Moment(Value, NotAfterNow: true);
