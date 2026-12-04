using Rask.Testing;
using Rask.Values;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     <c>Ui.DayAndTime</c> holds a moment in UTC and shows and takes it on the clocks of <c>Clock.Zone</c>: over a
///     <c>DateTime</c>, and over an app's <see cref="Moment" /> record made through its generated <c>TryCreate</c>.
/// </summary>
public sealed partial class UiDayAndTimeZoneTests
{
    private const string Day = "#at [data-rask-segments] input[type=\"hidden\"]";
    private const string Time = "[data-ui-time-picker] [data-rask-segments] input[type=\"hidden\"]";

    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_UTC_DateTime_is_shown_in_the_app_s_zone_and_a_time_typed_there_is_held_in_UTC()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var visit = new Visit { At = new DateTime(2026, 11, 6, 13, 35, 0, DateTimeKind.Utc) };
        var page = Acting.Render(() => Form.Model(visit)[Ui.DayAndTime.Bind(() => visit.At).Locale("en-US").Id("at")]);
        var shown = page.Find(Time).Attribute("value");

        await page.On(Time).Change("16:00");
        await Acting.Act(page);

        Assert.Equal("14:35", shown);
        Assert.Equal(new DateTime(2026, 11, 6, 15, 0, 0, DateTimeKind.Utc), visit.At);
        Assert.Equal(DateTimeKind.Utc, visit.At!.Value.Kind);
    }

    [Fact]
    public async Task A_moment_record_is_shown_in_the_app_s_zone_and_made_again_from_the_local_time_typed()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var shop = new Shop { Opening = OpeningMoment.Create(new DateTime(2026, 7, 8, 6, 30, 0, DateTimeKind.Utc)) };
        var page = Acting.Render(() => Form.Model(shop)[Ui.DayAndTime.Bind(() => shop.Opening).Locale("en-US").Id("at")]);
        var day = page.Find(Day).Attribute("value");
        var time = page.Find(Time).Attribute("value");

        await page.On(Time).Change("09:15");
        await Acting.Act(page);

        Assert.Equal(("2026-07-08", "08:30"), (day, time));
        Assert.Equal(OpeningMoment.FromLocal(new DateTime(2026, 7, 8, 9, 15, 0)), shop.Opening);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 7, 15, 0, TimeSpan.Zero), shop.Opening!.Utc);
    }

    [Fact]
    public async Task A_local_time_the_clocks_show_twice_is_taken_as_its_first_occurrence()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var shop = new Shop { Opening = OpeningMoment.Create(new DateTime(2026, 10, 24, 22, 0, 0, DateTimeKind.Utc)) };
        var page = Acting.Render(() => Form.Model(shop)[Ui.DayAndTime.Bind(() => shop.Opening).Locale("en-US").Id("at")]);

        await page.On(Day).Change("2026-10-25");
        await Acting.Act(page);
        await page.On(Time).Change("02:30");
        await Acting.Act(page);

        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), shop.Opening!.Utc);
    }

    [Fact]
    public async Task A_moment_its_record_refuses_is_said_under_the_pair_and_never_written()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var kept = PastMoment.Create(new DateTime(2026, 11, 19, 8, 0, 0, DateTimeKind.Utc));
        var log = new Log { At = kept };
        var page = Acting.Render(() => Form.Model(log)[Ui.DayAndTime.Bind(() => log.At).Locale("en-US").Label("At").Id("at")]);

        await page.On(Day).Change("2026-11-25");
        await Acting.Act(page);

        Assert.Equal(kept, log.At);
        Assert.NotEqual("", page.TextOf("#at-error"));
    }

    [Fact]
    public async Task A_moment_record_that_may_hold_none_empties_to_null()
    {
        using var clock = Clock.Fake(Now, zone: Budapest);
        var shop = new Shop { Opening = OpeningMoment.Create(new DateTime(2026, 7, 8, 6, 30, 0, DateTimeKind.Utc)) };
        var page = Acting.Render(() => Form.Model(shop)[Ui.DayAndTime.Bind(() => shop.Opening).Locale("en-US").Id("at")]);

        await page.On(Day).Change(string.Empty);
        await Acting.Act(page);

        Assert.Null(shop.Opening);
    }

    private sealed class Visit
    {
        public DateTime? At { get; set; }
    }

    private sealed class Shop
    {
        public OpeningMoment? Opening { get; set; }
    }

    private sealed class Log
    {
        public PastMoment? At { get; set; }
    }
}

/// <summary>An app's moment, for <see cref="UiDayAndTimeZoneTests" />.</summary>
public sealed partial record OpeningMoment(DateTime Value) : Moment(Value);

/// <summary>A moment no later than now, for <see cref="UiDayAndTimeZoneTests" />.</summary>
public sealed partial record PastMoment(DateTime Value) : Moment(Value, NotAfterNow: true);
