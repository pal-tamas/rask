using System.Text.Json;
using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed partial record ClosingMoment(DateTime Value) : Moment(Value, NotAfterNow: true);

public sealed partial record ClosingDay(DateOnly Value) : Day(Value, NotAfterToday: true);

public sealed record Signed(Moment At, Moment? Closed, Day Due);

// Moment and Day held as they are — `public Moment CreatedAt { get; }`, `new Day(date)` — made, read from text, ordered,
// bound by a form and sent as JSON the way an app's own moments and days are; and a record declared from either still
// makes its own type, with its own rules.
public sealed class HeldMomentAndDayTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static readonly DateTime FirstOfAutumnHour = new(2026, 10, 25, 0, 30, 0, DateTimeKind.Utc);

    private static readonly DateTime SecondOfAutumnHour = new(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void A_moment_is_made_as_it_is_and_holds_the_utc_instant()
    {
        var made = new Moment(FirstOfAutumnHour);
        var unspecified = new Moment(DateTime.SpecifyKind(FirstOfAutumnHour, DateTimeKind.Unspecified));
        var local = new Moment(FirstOfAutumnHour.ToLocalTime());

        Assert.Equal(new DateTimeOffset(FirstOfAutumnHour), made.Utc);
        Assert.Equal(made, unspecified);
        Assert.Equal(made, local);
        Assert.Equal(made, Moment.Create(FirstOfAutumnHour));
        Assert.Equal(made, Moment.At(new DateTimeOffset(2026, 10, 25, 2, 30, 0, TimeSpan.FromHours(2))));
        Assert.Equal("2026-10-25T00:30:00Z", made.ToString());
    }

    [Fact]
    public void Moment_now_reads_the_clock()
    {
        var now = new DateTimeOffset(2026, 3, 29, 1, 15, 0, TimeSpan.Zero);
        using var clock = AmbientClock.Use(new ManualClock(now));

        Assert.Equal(now, Moment.Now.Utc);
    }

    [Fact]
    public void A_moment_is_read_from_text_and_from_a_local_time_by_the_one_rule()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        Assert.Equal(new Moment(SecondOfAutumnHour), Moment.Parse("2026-10-25T01:30:00Z"));
        Assert.Equal(new Moment(FirstOfAutumnHour), Moment.Parse("2026-10-25T02:30:00"));
        Assert.Equal(new Moment(FirstOfAutumnHour), Moment.FromLocal(new DateTime(2026, 10, 25, 2, 30, 0)));
        Assert.Equal(new Moment(FirstOfAutumnHour), Moment.Parse("25.10.2026 02:30", "dd.MM.yyyy HH:mm"));
        Assert.True(Moment.TryParse("2026-10-25T02:30:00+01:00", out var offset));
        Assert.Equal(new Moment(SecondOfAutumnHour), offset);
        Assert.False(Moment.TryParse("not a moment", out var none));
        Assert.Null(none);
        Assert.False(Moment.TryParse(null, out _));
        Assert.Throws<FormatException>(() => Moment.Parse("not a moment"));
    }

    [Fact]
    public void A_moment_left_empty_is_nothing_and_its_field_says_it_is_required()
    {
        Assert.Null(Moment.CreateOptional(null));
        Assert.Equal(new Moment(FirstOfAutumnHour), Moment.CreateOptional(FirstOfAutumnHour));
        Assert.True(Moment.TryCreate(FirstOfAutumnHour, out var made, out var problems));
        Assert.Equal(new Moment(FirstOfAutumnHour), made);
        Assert.Empty(problems);
        Assert.Empty(Moment.Check(FirstOfAutumnHour));
        Assert.Single(Moment.Check((DateTime?)null));
    }

    [Fact]
    public void Moments_order_by_their_instant_the_two_autumn_half_past_twos_apart()
    {
        var first = new Moment(FirstOfAutumnHour);
        var second = new Moment(SecondOfAutumnHour);

        Assert.True(first < second);
        Assert.True(second >= first);
        Assert.False(first > second);
        Assert.True(null < first);
        Assert.Equal(new[] { first, second }, new[] { second, first }.Order());
        Assert.Equal(-1, first.CompareTo(second));
        Assert.Equal(1, first.CompareTo(null));
    }

    [Fact]
    public void A_moment_and_an_app_s_own_moment_of_the_same_instant_are_two_values()
    {
        using var clock = AmbientClock.Use(new ManualClock(new DateTimeOffset(SecondOfAutumnHour)));

        var held = new Moment(FirstOfAutumnHour);
        var closing = ClosingMoment.Create(FirstOfAutumnHour);

        Assert.NotEqual<Moment>(held, closing);
        Assert.Equal(held.Utc, closing.Utc);
        Assert.IsType<ClosingMoment>(ClosingMoment.Parse("2026-10-25T00:30:00Z"));
        Assert.IsType<ClosingMoment>(ClosingMoment.FromLocal(FirstOfAutumnHour));
        Assert.True(ClosingMoment.Create(FirstOfAutumnHour) < ClosingMoment.Create(SecondOfAutumnHour));
    }

    [Fact]
    public void An_app_s_own_moment_keeps_its_rules_where_a_moment_held_as_it_is_has_none()
    {
        using var clock = AmbientClock.Use(new ManualClock(new DateTimeOffset(FirstOfAutumnHour)));

        Assert.ThrowsAny<UnprocessableContent>(() => ClosingMoment.Create(SecondOfAutumnHour));
        Assert.False(ClosingMoment.TryCreate(SecondOfAutumnHour, out _, out var problems));
        Assert.NotEmpty(problems);
        Assert.NotEmpty(ClosingMoment.Check(SecondOfAutumnHour));
        Assert.Equal(new DateTimeOffset(SecondOfAutumnHour), Moment.Create(SecondOfAutumnHour).Utc);
    }

    [Fact]
    public void A_moment_and_a_day_held_as_they_are_travel_as_json_as_their_value()
    {
        var signed = new Signed(new Moment(SecondOfAutumnHour), null, new Day(new DateOnly(2026, 10, 31)));

        var json = JsonSerializer.Serialize(signed, Web);
        var back = JsonSerializer.Deserialize<Signed>(json, Web)!;

        Assert.Equal("""{"at":"2026-10-25T01:30:00Z","closed":null,"due":"2026-10-31"}""", json);
        Assert.Equal(signed, back);
        Assert.IsType<Moment>(back.At);
        Assert.IsType<Day>(back.Due);
    }

    [Fact]
    public void An_app_s_own_moment_still_travels_as_its_own_type()
    {
        using var clock = AmbientClock.Use(new ManualClock(new DateTimeOffset(SecondOfAutumnHour)));

        var json = JsonSerializer.Serialize(ClosingMoment.Create(FirstOfAutumnHour), Web);
        var back = JsonSerializer.Deserialize<ClosingMoment>(json, Web)!;

        Assert.Equal("\"2026-10-25T00:30:00Z\"", json);
        Assert.Equal(ClosingMoment.Create(FirstOfAutumnHour), back);
    }

    [Fact]
    public void A_day_is_made_as_it_is_read_from_text_and_ordered()
    {
        var day = new Day(new DateOnly(2026, 2, 28));

        Assert.Equal(day, Day.Create(new DateOnly(2026, 2, 28)));
        Assert.Equal(day, Day.Parse("2026-02-28"));
        Assert.Equal(day, Day.Parse("28.02.2026", "dd.MM.yyyy"));
        Assert.False(Day.TryParse("2026-02-30", out _));
        Assert.Null(Day.CreateOptional(null));
        Assert.True(day < new Day(new DateOnly(2026, 3, 1)));
        Assert.Equal("2026-02-28", day.ToString());
        Assert.Single(Day.Check((DateOnly?)null));
        Assert.NotEqual<Day>(day, ClosingDay.Create(new DateOnly(2026, 2, 28)));
    }

    [Fact]
    public void A_form_binds_a_moment_and_a_day_held_as_they_are()
    {
        var moment = ValueFields.Of(typeof(Moment));
        var day = ValueFields.Of(typeof(Day));

        Assert.NotNull(moment);
        Assert.NotNull(day);
        Assert.Equal(typeof(DateTime), moment.Held);
        Assert.Equal(typeof(DateOnly), day.Held);
        Assert.Equal(FieldKind.Moment, moment.Shape!.Kind);
        Assert.Equal(FieldKind.Day, day.Shape!.Kind);
        Assert.Equal(new Moment(FirstOfAutumnHour), moment.Make(FirstOfAutumnHour, out var none));
        Assert.Empty(none);
        Assert.Equal(FirstOfAutumnHour, moment.Read(new Moment(FirstOfAutumnHour)));
        Assert.Equal(new Day(new DateOnly(2026, 1, 2)), day.Make(new DateOnly(2026, 1, 2), out _));
    }
}
