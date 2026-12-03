using System.Text.Json;
using Rask.Cqrs;
using Rask.Values;
using Rask.Wire;

namespace Rask.Core.Tests.Values;

public sealed partial record RegisteredOn(DateOnly Value) : Day(Value, NotBefore: new DateOnly(2000, 1, 1));

public sealed partial record RefundWindow : DayRange<RegisteredOn>;

public sealed partial record FueledAt(DateTime Value) : Moment(Value);

// A stretch of days, each end a day of its own type: both ends included, the whole last day too, an open end reaching
// every later day, a backwards end refused under To.
public sealed class DayRangeTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public void A_range_holds_its_first_and_its_last_day_and_none_outside()
    {
        var january = RefundWindow.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        var inside = (january.Contains(new DateOnly(2026, 1, 1)), january.Contains(new DateOnly(2026, 1, 31)), january.Contains(RegisteredOn.Create(new DateOnly(2026, 1, 15))));
        var outside = (january.Contains(new DateOnly(2025, 12, 31)), january.Contains(new DateOnly(2026, 2, 1)));

        Assert.Equal((true, true, true), inside);
        Assert.Equal((false, false), outside);
        Assert.Equal(31, january.Days);
        Assert.Equal("2026-01-01..2026-01-31", january.ToString());
    }

    [Fact]
    public void Any_moment_of_the_last_day_on_the_app_s_calendar_is_in_the_range()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var january = RefundWindow.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        var lateOnTheLastDay = january.Contains(FueledAt.Create(new DateTime(2026, 1, 31, 22, 59, 0, DateTimeKind.Utc)));
        var pastMidnightThere = january.Contains(FueledAt.Create(new DateTime(2026, 1, 31, 23, 0, 0, DateTimeKind.Utc)));
        var firstMinuteThere = january.Contains(FueledAt.Create(new DateTime(2025, 12, 31, 23, 0, 0, DateTimeKind.Utc)));

        Assert.True(lateOnTheLastDay);
        Assert.False(pastMidnightThere);
        Assert.True(firstMinuteThere);
    }

    [Fact]
    public void An_open_range_holds_every_day_from_its_first_and_counts_none()
    {
        var open = RefundWindow.Create(new DateOnly(2026, 1, 1), null);

        var later = open.Contains(new DateOnly(2099, 12, 31));
        var before = open.Contains(new DateOnly(2025, 12, 31));

        Assert.True(later);
        Assert.False(before);
        Assert.Null(open.To);
        Assert.Null(open.Days);
        Assert.Equal("2026-01-01..", open.ToString());
    }

    [Fact]
    public void Ranges_overlap_when_they_share_a_day_and_an_open_end_reaches_every_later_one()
    {
        var january = RefundWindow.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var fromTheLast = RefundWindow.Create(new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 5));
        var february = RefundWindow.Create(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28));
        var openFromMarch = RefundWindow.Create(new DateOnly(2026, 3, 1), null);
        var openFromDecember = RefundWindow.Create(new DateOnly(2025, 12, 1), null);

        var shared = (january.Overlaps(fromTheLast), fromTheLast.Overlaps(january));
        var apart = (january.Overlaps(february), february.Overlaps(openFromMarch));
        var open = (openFromDecember.Overlaps(february), openFromMarch.Overlaps(openFromDecember));

        Assert.Equal((true, true), shared);
        Assert.Equal((false, false), apart);
        Assert.Equal((true, true), open);
    }

    [Fact]
    public void A_last_day_before_the_first_is_refused_under_To_and_one_day_is_a_range()
    {
        var refused = Assert.Throws<RaskValidationException>(() => RefundWindow.Create(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 31), "Refund"));
        var tried = RefundWindow.TryCreate(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 31), out var none, out var problems);
        var oneDay = RefundWindow.Create(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 1));

        Assert.Equal(["Refund.To"], refused.Errors.Keys);
        Assert.False(tried);
        Assert.Null(none);
        Assert.Equal("To", Assert.Single(problems).Field);
        Assert.Equal(1, oneDay.Days);
    }

    [Fact]
    public void A_day_an_end_s_own_type_refuses_is_refused_under_that_end()
    {
        var refused = Assert.Throws<RaskValidationException>(() => RefundWindow.Create(new DateOnly(1999, 12, 31), new DateOnly(1999, 1, 1), "Refund"));

        Assert.Equal(["Refund.From", "Refund.To"], refused.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Made_from_its_own_day_types_it_is_the_same_value_and_an_end_alone_is_missing_its_start()
    {
        var fromDays = RefundWindow.Create(RegisteredOn.Create(new DateOnly(2026, 1, 1)), RegisteredOn.Create(new DateOnly(2026, 1, 31)));
        var fromValues = RefundWindow.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        DateOnly? nothing = null;

        var none = RefundWindow.CreateOptional(nothing, nothing);
        var missing = Assert.Throws<RaskValidationException>(() => RefundWindow.CreateOptional(nothing, new DateOnly(2026, 1, 31), "Refund"));

        Assert.Equal(fromValues, fromDays);
        Assert.Null(none);
        Assert.Equal(["Refund.From"], missing.Errors.Keys);
    }

    [Fact]
    public void A_range_travels_as_JSON_as_its_two_days_and_comes_back_equal()
    {
        var january = RefundWindow.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));
        var open = RefundWindow.Create(new DateOnly(2026, 1, 1), null);

        var written = JsonSerializer.Serialize(january, Web);
        var back = JsonSerializer.Deserialize<RefundWindow>(written, Web);
        var openBack = JsonSerializer.Deserialize<RefundWindow>(JsonSerializer.Serialize(open, Web), Web);

        Assert.Equal("""{"from":"2026-01-01","to":"2026-01-31"}""", written);
        Assert.Equal(january, back);
        Assert.Equal(open, openBack);
    }
}
