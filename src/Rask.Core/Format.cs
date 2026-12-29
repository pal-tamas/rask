using System.Globalization;
using Rask.Core.Globalization;

namespace Rask;

/// <summary>
///     A day, a moment, a number or an amount as the visitor writes it. The value stays what it is; only this line knows that
///     1764.6 is "1 764,6" in Hungary.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>In Hungarian, in English</description></listheader>
///         <item><term><c>Format.Day(order.PlacedOn)</c></term><description><c>2026. 10. 09.</c>, <c>10/9/2026</c></description></item>
///         <item><term><c>Format.Moment(order.PaidAt)</c></term><description><c>2026. 10. 09. 09:05</c>, <c>10/9/2026 9:05 AM</c></description></item>
///         <item><term><c>Format.Number(weight)</c></term><description><c>1 764,6</c>, <c>1,764.6</c></description></item>
///         <item><term><c>Format.Number(weight, 2)</c></term><description><c>1 764,60</c>, <c>1,764.60</c></description></item>
///         <item><term><c>Format.Money(total)</c></term><description><c>1 200 Ft</c>, <c>$1,200</c></description></item>
///     </list>
///     <para>
///         A moment is shown on the app's clock. For readers in many countries take a <see cref="Rask.Core.Reader" /> in the constructor: its
///         <c>TimeZone</c>, <c>Now</c> and <c>Today</c> are the reader's own. An amount in a named currency is a
///         <see href="https://rask.sh/docs/guides/money/">Money</see>.
///     </para>
///     <code source="CultureFormatsDemo.cs">https://rask.sh/docs/guides/formatting/</code>
///     <para><b>The order of names</b></para>
///     <para>
///         A plain <c>OrderBy</c> sorts in the app's language, in the database and in memory alike: <c>Á</c> stands beside <c>A</c>, whatever
///         the case. <c>TextOrder.In("de")</c> sorts in another.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>StringComparer.Ordinal</c> on names people read. It puts every accented letter after <c>Z</c>.
///     </para>
/// </remarks>
/// <page address="formatting" title="Dates, numbers and order" group="Languages" order="4" steps="none" members="Format" search="Format dates, numbers and money for the visitor" />
public static partial class Format
{
    /// <summary>A day, in the culture's short date: <c>2026. 10. 09.</c> in Hungarian, <c>10/9/2026</c> in English.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The day as the visitor writes one.</returns>
    public static string Day(DateOnly day) => day.ToString("d", Culture);

    /// <summary>The day a moment falls on in <see cref="Clock.Zone" />, in the culture's short date: <c>2026. 10. 09.</c>.</summary>
    /// <param name="moment">The moment, in UTC.</param>
    /// <returns>The day as the visitor writes one.</returns>
    public static string Day(DateTime moment) => Day(DateOnly.FromDateTime(AmbientClock.OnTheWall(moment)));

    /// <inheritdoc cref="Day(DateTime)" />
    public static string Day(DateTimeOffset moment) => Day(DateOnly.FromDateTime(AmbientClock.OnTheWall(moment)));

    /// <inheritdoc cref="Day(DateTime)" />
    public static string Day(Values.Moment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        return Day(moment.Day);
    }

    /// <summary>
    ///     A day and a time to the minute, in the culture's short date and time with a 24-hour clock's hour always in two
    ///     digits, so moments line up in a column: <c>2026. 10. 09. 09:05</c> in Hungarian, <c>10/9/2026 9:05 AM</c> in
    ///     English (a 12-hour clock is written as the culture writes it).
    /// </summary>
    /// <param name="moment">The moment, in UTC; it is written as the clocks of <see cref="Clock.Zone" /> show it.</param>
    /// <returns>The moment as the visitor writes one.</returns>
    public static string Moment(DateTime moment) => AmbientClock.OnTheWall(moment).ToString(MomentPattern(Culture), Culture);

    /// <inheritdoc cref="Moment(DateTime)" />
    public static string Moment(DateTimeOffset moment) => AmbientClock.OnTheWall(moment).ToString(MomentPattern(Culture), Culture);

    /// <summary>A whole number with its thousands apart: <c>24 000</c> in Hungarian, <c>24,000</c> in English.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The number as the visitor writes one.</returns>
    public static string Number(long value) => value.ToString("N0", Culture);

    /// <summary>
    ///     A number with its thousands apart and as many decimals as it has — none of a column's padding zeros:
    ///     <c>1 764,6</c> in Hungarian, <c>1,764.6</c> in English.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <returns>The number as the visitor writes one.</returns>
    public static string Number(decimal value) => value.ToString("#,0.############################", Culture);

    /// <inheritdoc cref="Number(decimal)" />
    public static string Number(double value) => value.ToString("#,0.###############", Culture);

    /// <summary>A number to <paramref name="decimals" /> places, thousands apart: <c>Format.Number(1764.6m, 2)</c> is <c>1 764,60</c>.</summary>
    /// <param name="value">The number.</param>
    /// <param name="decimals">How many places after the decimal separator.</param>
    /// <returns>The number as the visitor writes one.</returns>
    public static string Number(decimal value, int decimals) => value.ToString(Places(decimals), Culture);

    /// <inheritdoc cref="Number(decimal, int)" />
    public static string Number(double value, int decimals) => value.ToString(Places(decimals), Culture);

    /// <summary>
    ///     A number to at most <paramref name="atMost" /> places, rounded half away from zero, thousands apart and with
    ///     none of a column's padding zeros: <c>Format.Number(1764.604m, atMost: 2)</c> is <c>1 764,6</c>, and 1200 is
    ///     <c>1 200</c>. Null writes every decimal the number has, as <see cref="Number(decimal)" /> does.
    /// </summary>
    /// <param name="value">The number.</param>
    /// <param name="atMost">The most places after the decimal separator, at most 15.</param>
    /// <returns>The number as the visitor writes one.</returns>
    public static string Number(decimal value, int? atMost) =>
        atMost is { } places
            ? Math.Round(value, Rounding(places), MidpointRounding.AwayFromZero).ToString(AtMost(places), Culture)
            : Number(value);

    /// <inheritdoc cref="Number(decimal, int?)" />
    /// <remarks>
    ///     Rounded as the number READS, not as the binary double holds it: 2.675 is stored as 2.67499999…, which .NET
    ///     11's exact double-to-decimal conversion no longer hides, so the decimal path rounds the shortest decimal that
    ///     reads back as <paramref name="value" /> (<see cref="ShortestDecimal" />). A double beyond any decimal keeps
    ///     the double's own rounding.
    /// </remarks>
    public static string Number(double value, int? atMost)
    {
        if (atMost is not { } places)
        {
            return Number(value);
        }

        return Math.Abs(value) < 1e28
            ? Number(ShortestDecimal.Of(value), places)
            : Math.Round(value, Rounding(places), MidpointRounding.AwayFromZero).ToString(AtMost(places), Culture);
    }

    private static CultureInfo Culture => RaskCulture.Current;

    /// <summary>
    ///     The culture's short date and short time (what <c>"g"</c> writes), with a 24-hour hour padded to two digits:
    ///     Hungarian's <c>H:mm</c> becomes <c>HH:mm</c>, so 9:05 and 14:35 stand in one column. A 12-hour pattern is kept.
    /// </summary>
    private static string MomentPattern(CultureInfo culture)
    {
        var format = culture.DateTimeFormat;
        var time = format.ShortTimePattern;
        if (time.Contains('H', StringComparison.Ordinal) && !time.Contains("HH", StringComparison.Ordinal))
        {
            time = time.Replace("H", "HH", StringComparison.Ordinal);
        }

        return format.ShortDatePattern + " " + time;
    }

    private static string Places(int decimals)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(decimals);
        return "N" + decimals.ToString(CultureInfo.InvariantCulture);
    }

    // "#,0.##" for two: as many of the places as the number has, and no more.
    private static string AtMost(int places) => places == 0 ? "#,0" : "#,0." + new string('#', places);

    // What Math.Round takes, for a decimal and a double alike.
    private static int Rounding(int places)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(places);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(places, 15);
        return places;
    }
}
