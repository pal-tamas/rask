using System.Globalization;
using System.Text.Json;
using Rask.Core.Tests.Globalization;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed partial record FueledAt(DateTime Value) : Moment(Value);

public sealed partial record IssuedOn(DateOnly Value) : Day(Value);

/// <summary>A return's months: a whole year, a quarter or a month, from 2017 on — a date range with rules of its own.</summary>
public sealed partial record ReturnPeriod : DateRange
{
    protected override IEnumerable<Problem> Rules()
    {
        if (From.Year < 2017)
        {
            yield return Problem.At(From, "Az év nem lehet korábbi 2017-nél.");
        }

        var quarter = DateRange.Quarter(From.Year, ((From.Month - 1) / 3) + 1);
        if ((From, To) != (DateRange.Year(From.Year).From, DateRange.Year(From.Year).To) &&
            (From, To) != (quarter.From, quarter.To) &&
            (From, To) != (DateRange.Month(From.Year, From.Month).From, DateRange.Month(From.Year, From.Month).To))
        {
            yield return Problem.Whole("Az időszak egy egész év, egy negyedév vagy egy hónap lehet.");
        }
    }
}

// A stretch of calendar days, both ends included: the whole last day, a backwards end refused under To, a range an app
// derives with rules of its own, and the same days starting at six for a fuel day.
[Collection(CultureCollection.Name)]
public sealed class DateRangeTests : IDisposable
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    [Fact]
    public void A_month_a_quarter_a_year_and_one_day_are_ranges_of_their_days()
    {
        var november = DateRange.Month(2026, 11);
        var fourth = DateRange.Quarter(2026, 4);
        var year = DateRange.Year(2026);
        var day = DateRange.Of(new DateOnly(2026, 2, 28));

        var days = (november.Days, fourth.Days, year.Days, day.Days);
        var february = DateRange.Month(2028, 2);

        Assert.Equal((30, 92, 365, 1), days);
        Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), (november.From, november.To));
        Assert.Equal((new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31)), (fourth.From, fourth.To));
        Assert.Equal(new DateOnly(2028, 2, 29), february.To);
        Assert.Throws<ArgumentOutOfRangeException>(() => DateRange.Quarter(2026, 5));
    }

    [Fact]
    public void A_range_holds_its_first_and_its_last_day_and_none_outside()
    {
        var january = DateRange.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        var inside = (january.Contains(new DateOnly(2026, 1, 1)), january.Contains(new DateOnly(2026, 1, 31)), january.Contains(IssuedOn.Create(new DateOnly(2026, 1, 15))));
        var outside = (january.Contains(new DateOnly(2025, 12, 31)), january.Contains(new DateOnly(2026, 2, 1)));

        Assert.Equal((true, true, true), inside);
        Assert.Equal((false, false), outside);
        Assert.Equal(DateRange.Month(2026, 1), january);
    }

    [Fact]
    public void Any_moment_of_the_last_day_on_the_app_s_calendar_is_in_the_range()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var january = DateRange.Month(2026, 1);

        var lateOnTheLastDay = january.Contains(FueledAt.Create(new DateTime(2026, 1, 31, 22, 59, 0, DateTimeKind.Utc)));
        var pastMidnightThere = january.Contains(FueledAt.Create(new DateTime(2026, 1, 31, 23, 0, 0, DateTimeKind.Utc)));
        var firstMinuteThere = january.Contains(FueledAt.Create(new DateTime(2025, 12, 31, 23, 0, 0, DateTimeKind.Utc)));

        Assert.True(lateOnTheLastDay);
        Assert.False(pastMidnightThere);
        Assert.True(firstMinuteThere);
    }

    [Fact]
    public void Ranges_overlap_when_they_share_a_day_and_meeting_on_one_day_is_sharing_it()
    {
        var january = DateRange.Month(2026, 1);
        var fromTheLast = DateRange.Create(new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 5));
        var february = DateRange.Month(2026, 2);

        var shared = (january.Overlaps(fromTheLast), fromTheLast.Overlaps(january), fromTheLast.Overlaps(february));
        var apart = (january.Overlaps(february), february.Overlaps(january));

        Assert.Equal((true, true, true), shared);
        Assert.Equal((false, false), apart);
    }

    [Fact]
    public void A_last_day_before_the_first_is_refused_under_To_and_nothing_given_is_no_range()
    {
        DateOnly? nothing = null;

        var refused = Assert.ThrowsAny<UnprocessableContent>(() => DateRange.Create(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 31), "Dates"));
        var tried = DateRange.TryCreate(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 31), out var none, out var problems);
        var missing = Assert.ThrowsAny<UnprocessableContent>(() => DateRange.CreateOptional(nothing, new DateOnly(2026, 1, 31), "Dates"));

        Assert.Equal(["Dates.To"], refused.Errors.Keys);
        Assert.False(tried);
        Assert.Null(none);
        Assert.Equal("To", Assert.Single(problems).Field);
        Assert.Equal(["Dates.From"], missing.Errors.Keys);
        Assert.Null(DateRange.CreateOptional(nothing, nothing));
    }

    [Fact]
    public void A_derived_range_asks_its_own_rules_and_still_refuses_a_backwards_end()
    {
        var quarter = ReturnPeriod.Create(new DateOnly(2026, 4, 1), new DateOnly(2026, 6, 30));

        var tooEarly = Assert.ThrowsAny<UnprocessableContent>(() => ReturnPeriod.Create(new DateOnly(2016, 1, 1), new DateOnly(2016, 12, 31), "Period"));
        var ragged = Assert.ThrowsAny<UnprocessableContent>(() => ReturnPeriod.Create(new DateOnly(2026, 4, 2), new DateOnly(2026, 6, 30), "Period"));
        var backwards = Assert.ThrowsAny<UnprocessableContent>(() => ReturnPeriod.Create(new DateOnly(2026, 6, 1), new DateOnly(2026, 5, 31), "Period"));

        Assert.Equal(91, quarter.Days);
        Assert.True(quarter.Contains(new DateOnly(2026, 6, 30)));
        Assert.Equal(["Period.From"], tooEarly.Errors.Keys);
        Assert.Equal(["Period"], ragged.Errors.Keys);
        Assert.Contains("Period.To", backwards.Errors.Keys);
    }

    [Fact]
    public void A_derived_range_s_TryCreate_hands_back_the_derived_range_or_its_rules_problems()
    {
        var (july, september) = (new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 30));

        var made = ReturnPeriod.TryCreate(july, september, out var quarter, out var none);
        var refused = ReturnPeriod.TryCreate(july.AddDays(1), september, out var ragged, out var problems);
        ReturnPeriod? typed = quarter;

        Assert.True(made);
        Assert.Equal(92, typed?.Days);
        Assert.Empty(none);
        Assert.False(refused);
        Assert.Null(ragged);
        Assert.Single(problems);
    }

    [Fact]
    public void A_range_reads_as_the_visitor_s_short_dates_with_a_dash_between()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu-HU");

        var november = DateRange.Month(2026, 11).ToString();
        var derived = ReturnPeriod.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31)).ToString();

        Assert.Equal("2026. 11. 01. – 2026. 11. 30.", november);
        Assert.Equal("2026. 01. 01. – 2026. 03. 31.", derived);
    }

    [Fact]
    public void A_range_travels_as_JSON_as_its_two_ISO_days_and_comes_back_equal()
    {
        var january = DateRange.Month(2026, 1);
        var quarter = ReturnPeriod.Create(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31));

        var written = JsonSerializer.Serialize(january, Web);
        var back = JsonSerializer.Deserialize<DateRange>(written, Web);
        var quarterBack = JsonSerializer.Deserialize<ReturnPeriod>(JsonSerializer.Serialize(quarter, Web), Web);

        Assert.Equal("""{"from":"2026-01-01","to":"2026-01-31"}""", written);
        Assert.Equal(january, back);
        Assert.Equal(quarter, quarterBack);
    }

    [Fact]
    public void Days_starting_at_six_hold_six_on_the_first_day_and_stop_short_of_six_after_the_last()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        var fuelDay = DateRange.Of(new DateOnly(2026, 11, 2)).StartingAt(new TimeOnly(6, 0));

        var atSix = fuelDay.Contains(FueledAt.Create(new DateTime(2026, 11, 2, 5, 0, 0, DateTimeKind.Utc)));           // 06:00 there
        var beforeSix = fuelDay.Contains(FueledAt.Create(new DateTime(2026, 11, 2, 4, 59, 0, DateTimeKind.Utc)));      // 05:59
        var nightAfter = fuelDay.Contains(FueledAt.Create(new DateTime(2026, 11, 3, 4, 59, 0, DateTimeKind.Utc)));     // 05:59 next day
        var nextSix = fuelDay.Contains(FueledAt.Create(new DateTime(2026, 11, 3, 5, 0, 0, DateTimeKind.Utc)));         // the next 06:00

        Assert.Equal((true, false, true, false), (atSix, beforeSix, nightAfter, nextSix));
        Assert.Equal(new DateTimeOffset(2026, 11, 2, 5, 0, 0, TimeSpan.Zero), fuelDay.Start);
        Assert.Equal(new DateTimeOffset(2026, 11, 3, 5, 0, 0, TimeSpan.Zero), fuelDay.End);
    }

    [Fact]
    public void A_fuel_day_across_the_night_summer_time_ends_lasts_twenty_five_hours()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var fuelDay = DateRange.Of(new DateOnly(2026, 10, 24)).StartingAt(new TimeOnly(6, 0));

        Assert.Equal(TimeSpan.FromHours(25), fuelDay.End - fuelDay.Start);
        Assert.Equal(DateRange.Of(new DateOnly(2026, 10, 24)), fuelDay.Days);
    }
}
