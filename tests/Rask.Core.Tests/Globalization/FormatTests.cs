using System.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Globalization;

/// <summary>A shift's hours: a range of moments, open while it runs.</summary>
public sealed partial record FormatShift(DateTime From, DateTime? To) : Rask.Values.Range(From, To);

/// <summary>A stretch of road in kilometres: a range of whole numbers.</summary>
public sealed partial record FormatKm(int Start, int End) : Rask.Values.Range(Start, End);

[Collection(CultureCollection.Name)]
public sealed class FormatTests : IDisposable
{
    private static readonly CultureInfo Hungarian = CultureInfo.GetCultureInfo("hu-HU");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    [Fact]
    public void A_day_a_moment_and_a_number_are_written_as_Hungarian_writes_them()
    {
        CultureInfo.CurrentCulture = Hungarian;
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc); // a moment is UTC: shown as it is in UTC
        var space = Hungarian.NumberFormat.NumberGroupSeparator;

        var day = Format.Day(new DateOnly(2026, 10, 9));
        var moment = Format.Moment(new DateTime(2026, 10, 9, 14, 35, 0));
        var whole = Format.Number(24000);
        var litres = Format.Number(1764.600000000m);
        var amount = Format.Number(1764.6m, 2);

        Assert.Equal("2026. 10. 09.", day);
        Assert.Equal("2026. 10. 09. 14:35", moment);
        Assert.Equal($"24{space}000", whole);
        Assert.Equal($"1{space}764,6", litres);
        Assert.Equal($"1{space}764,60", amount);
    }

    [Fact]
    public void A_Hungarian_moment_before_ten_writes_its_hour_in_two_digits_so_a_column_lines_up()
    {
        CultureInfo.CurrentCulture = Hungarian;
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc); // a moment is UTC: shown as it is in UTC

        var morning = Format.Moment(new DateTime(2026, 1, 2, 9, 5, 0));
        var offset = Format.Moment(new DateTimeOffset(2026, 1, 2, 9, 5, 0, TimeSpan.Zero).ToOffset(TimeSpan.Zero));

        Assert.Equal("2026. 01. 02. 09:05", morning);
        Assert.EndsWith(":05", offset, StringComparison.Ordinal);
    }

    [Fact]
    public void An_English_moment_keeps_its_twelve_hour_clock_unpadded()
    {
        CultureInfo.CurrentCulture = English;
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc); // a moment is UTC: shown as it is in UTC

        var morning = Format.Moment(new DateTime(2026, 1, 2, 9, 5, 0));

        Assert.StartsWith("1/2/2026 9:05", morning, StringComparison.Ordinal);
        Assert.EndsWith("AM", morning, StringComparison.Ordinal);
    }

    [Fact]
    public void A_day_a_moment_and_a_number_are_written_as_English_writes_them()
    {
        CultureInfo.CurrentCulture = English;
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc); // a moment is UTC: shown as it is in UTC

        var day = Format.Day(new DateOnly(2026, 10, 9));
        var moment = Format.Moment(new DateTime(2026, 10, 9, 14, 35, 0));
        var whole = Format.Number(24000);
        var litres = Format.Number(1764.6);
        var amount = Format.Number(1764.6, 2);

        Assert.Equal("10/9/2026", day);
        Assert.StartsWith("10/9/2026 2:35", moment, StringComparison.Ordinal);
        Assert.EndsWith("PM", moment, StringComparison.Ordinal);
        Assert.Equal("24,000", whole);
        Assert.Equal("1,764.6", litres);
        Assert.Equal("1,764.60", amount);
    }

    [Fact]
    public void A_number_to_at_most_two_places_drops_the_padding_zeros_and_rounds_half_away_from_zero()
    {
        CultureInfo.CurrentCulture = Hungarian;
        var space = Hungarian.NumberFormat.NumberGroupSeparator;

        var whole = Format.Number(1200m, atMost: 2);
        var one = Format.Number(1764.604m, atMost: 2);
        var half = Format.Number(0.125m, atMost: 2);
        var real = Format.Number(2.675, atMost: 2);
        var every = Format.Number(1.23456m, atMost: null);

        Assert.Equal($"1{space}200", whole);
        Assert.Equal($"1{space}764,6", one);
        Assert.Equal("0,13", half);
        Assert.Equal("2,68", real);
        Assert.Equal("1,23456", every);
    }

    [Fact]
    public void Hungarian_money_is_written_in_forints_as_Ft_to_at_most_two_places()
    {
        CultureInfo.CurrentCulture = Hungarian;
        var space = Hungarian.NumberFormat.CurrencyGroupSeparator;

        var whole = Format.Money(1200m);
        var half = Format.Money(1200.5m);
        var rounded = Format.Money(1764.604m);
        var owed = Format.Money(-1200.5m);

        Assert.Equal($"1{space}200 Ft", whole);
        Assert.Equal($"1{space}200,5 Ft", half);
        Assert.Equal($"1{space}764,6 Ft", rounded);
        Assert.Equal($"-1{space}200,5 Ft", owed);
    }

    [Fact]
    public void Money_is_written_in_its_currency_s_sign_to_the_places_CLDR_writes_it_in()
    {
        CultureInfo.CurrentCulture = Hungarian;
        var space = Hungarian.NumberFormat.CurrencyGroupSeparator;

        var euros = Format.Money(new Money(1764.6m, Currency.EUR));
        var forints = Format.Money(new Money(44514.4m, Currency.HUF));
        CultureInfo.CurrentCulture = English;
        var english = Format.Money(new Money(1764.6m, Currency.EUR));
        var englishForints = Format.Money(new Money(44514m, Currency.HUF));
        var owed = Format.Money(new Money(-5m, Currency.EUR));

        Assert.Equal($"1{space}764,60 €", euros);
        Assert.Equal($"44{space}514 Ft", forints);
        Assert.Equal("€1,764.60", english);
        Assert.Equal("Ft 44,514", englishForints);
        Assert.Equal("-€5.00", owed);
    }

    [Fact]
    public void A_range_is_written_as_its_two_ends_each_as_its_own_kind_is_written()
    {
        CultureInfo.CurrentCulture = Hungarian;
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc); // a moment is UTC: shown as it is in UTC

        var shift = Format.Value(new FormatShift(new DateTime(2026, 3, 1, 8, 0, 0), new DateTime(2026, 3, 10, 17, 0, 0)));
        var road = Format.Value(new FormatKm(100, 250));
        var days = Format.Value(new DateRange(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 10)));

        Assert.Equal("2026. 03. 01. 08:00 – 2026. 03. 10. 17:00", shift);
        Assert.Equal("100 – 250", road);
        Assert.Equal("2026. 03. 01. – 2026. 03. 10.", days);
    }

    [Fact]
    public void A_range_with_no_end_is_written_open_ended()
    {
        CultureInfo.CurrentCulture = English;
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc); // a moment is UTC: shown as it is in UTC
        var start = new DateTime(2026, 3, 1, 9, 5, 0);

        var running = Format.Value(new FormatShift(start, null));

        Assert.Equal(Format.Moment(start) + " – open-ended", running);
    }

    [Fact]
    public void English_money_is_written_in_dollars_to_at_most_two_places()
    {
        CultureInfo.CurrentCulture = English;

        var whole = Format.Money(1200m);
        var cents = Format.Money(19.99m);

        Assert.Equal("$1,200", whole);
        Assert.Equal("$19.99", cents);
    }

    [Theory]
    [InlineData("hu", "Ft")]
    [InlineData("en", "$")]
    public void A_language_alone_writes_its_main_countrys_currency_and_never_the_unknown_sign(string language, string sign)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);

        var money = Format.Money(19.99m);

        Assert.Contains(sign, money, StringComparison.Ordinal);
        Assert.DoesNotContain("¤", money, StringComparison.Ordinal);
    }

    [Fact]
    public void A_moment_is_written_in_the_app_s_zone_and_an_unspecified_DateTime_is_UTC_too()
    {
        CultureInfo.CurrentCulture = Hungarian;
        using var zone = AmbientClock.UseZone(Budapest);
        var lateUtc = new DateTimeOffset(2026, 10, 9, 22, 35, 0, TimeSpan.Zero);

        var moment = Format.Moment(lateUtc);
        var day = Format.Day(lateUtc);
        var utcDateTime = Format.Moment(lateUtc.UtcDateTime);
        var unspecified = Format.Moment(new DateTime(2026, 10, 9, 22, 35, 0, DateTimeKind.Unspecified));

        Assert.Equal("2026. 10. 10. 00:35", moment);
        Assert.Equal("2026. 10. 10.", day);
        Assert.Equal("2026. 10. 10. 00:35", utcDateTime);
        Assert.Equal("2026. 10. 10. 00:35", unspecified);
    }
}
