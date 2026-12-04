using System.Text.Json;
using Rask.Cqrs;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Tests.Values;

public sealed partial record PeriodMoment(DateTime Value) : Moment(Value);

public sealed partial record ReportPeriod : MomentRange<PeriodMoment>;

// A stretch of time, half-open [From, To), each end a UTC instant: neighbours do not overlap, the hour the clocks repeat
// in autumn is held twice, an open end reaches every later instant, a backwards end is refused under To.
public sealed class MomentRangeTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static DateTime Utc(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0, DateTimeKind.Utc);

    [Fact]
    public void A_range_holds_its_start_and_stops_short_of_its_end()
    {
        var morning = ReportPeriod.Create(Utc(7, 8, 6), Utc(7, 8, 10));

        var start = morning.Contains(PeriodMoment.Create(Utc(7, 8, 6)));
        var end = morning.Contains(PeriodMoment.Create(Utc(7, 8, 10)));
        var justBefore = morning.Contains(new DateTimeOffset(Utc(7, 8, 10)).AddTicks(-1));

        Assert.True(start);
        Assert.False(end);
        Assert.True(justBefore);
        Assert.Equal(TimeSpan.FromHours(4), morning.Length);
    }

    [Fact]
    public void The_night_summer_time_ends_holds_both_passes_of_the_repeated_hour()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var night = ReportPeriod.Create(
            PeriodMoment.FromLocal(new DateTime(2026, 10, 25, 0, 0, 0)).Utc.UtcDateTime,
            PeriodMoment.FromLocal(new DateTime(2026, 10, 25, 4, 0, 0)).Utc.UtcDateTime);

        var firstPass = night.Contains(PeriodMoment.Create(Utc(10, 25, 0, 30)));
        var secondPass = night.Contains(PeriodMoment.Create(Utc(10, 25, 1, 30)));

        Assert.True(firstPass);
        Assert.True(secondPass);
        Assert.Equal(TimeSpan.FromHours(5), night.Length);
    }

    [Fact]
    public void The_night_summer_time_begins_is_an_hour_shorter()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var night = ReportPeriod.Create(
            PeriodMoment.FromLocal(new DateTime(2026, 3, 29, 0, 0, 0)).Utc.UtcDateTime,
            PeriodMoment.FromLocal(new DateTime(2026, 3, 29, 4, 0, 0)).Utc.UtcDateTime);

        Assert.Equal(TimeSpan.FromHours(3), night.Length);
    }

    [Fact]
    public void Neighbours_do_not_overlap_and_an_open_end_reaches_every_later_instant()
    {
        var first = ReportPeriod.Create(Utc(7, 8, 6), Utc(7, 8, 10));
        var next = ReportPeriod.Create(Utc(7, 8, 10), Utc(7, 8, 12));
        var across = ReportPeriod.Create(Utc(7, 8, 9), Utc(7, 8, 11));
        var open = ReportPeriod.Create(Utc(7, 8, 11), null);

        var neighbours = (first.Overlaps(next), next.Overlaps(first));
        var crossing = (first.Overlaps(across), across.Overlaps(next));
        var reaching = (open.Overlaps(next), open.Overlaps(first), open.Contains(new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        Assert.Equal((false, false), neighbours);
        Assert.Equal((true, true), crossing);
        Assert.Equal((true, false, true), reaching);
        Assert.Null(open.Length);
    }

    [Fact]
    public void An_end_before_the_start_is_refused_under_To_and_an_empty_range_holds_nothing()
    {
        var refused = Assert.Throws<RaskValidationException>(() => ReportPeriod.Create(Utc(7, 8, 10), Utc(7, 8, 6), "Period"));
        var empty = ReportPeriod.Create(Utc(7, 8, 10), Utc(7, 8, 10));

        var holds = empty.Contains(PeriodMoment.Create(Utc(7, 8, 10)));

        Assert.Equal(["Period.To"], refused.Errors.Keys);
        Assert.False(holds);
        Assert.Equal(TimeSpan.Zero, empty.Length);
    }

    [Fact]
    public void A_range_travels_as_JSON_as_its_two_instants_and_comes_back_equal()
    {
        var morning = ReportPeriod.Create(Utc(7, 8, 6), Utc(7, 8, 10));

        var written = JsonSerializer.Serialize(morning, Web);
        var back = JsonSerializer.Deserialize<ReportPeriod>(written, Web);

        Assert.Equal("""{"from":"2026-07-08T06:00:00Z","to":"2026-07-08T10:00:00Z"}""", written);
        Assert.Equal(morning, back);
        Assert.Equal("2026-07-08T06:00:00Z..2026-07-08T10:00:00Z", morning.ToString());
    }
}
