using Rask.Values;

namespace Rask;

public static partial class Format
{
    /// <summary>
    ///     The day a <see cref="Rask.Values.Day" /> holds, in the culture's short date: <c>Format.Day(order.Placed)</c>.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The day as the visitor writes one.</returns>
    public static string Day(Rask.Values.Day day)
    {
        ArgumentNullException.ThrowIfNull(day);
        return Day(day.Value);
    }

    /// <summary>
    ///     A <see cref="Rask.Values.Moment" /> (always UTC) as the clocks of <see cref="Clock.Zone" /> show it, to the minute:
    ///     <c>Format.Moment(fueling.Moment)</c>.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The moment as the visitor writes one.</returns>
    public static string Moment(Rask.Values.Moment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        return Moment(moment.Utc);
    }

    /// <summary>The number a <see cref="Rask.Values.Number" /> holds, thousands apart: <c>Format.Number(fueling.Litres)</c>.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The number as the visitor writes one.</returns>
    public static string Number(Rask.Values.Number number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return Number(number.Value);
    }

    /// <summary>The whole number an <see cref="Integer" /> holds, thousands apart: <c>Format.Number(vehicle.Odometer)</c>.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The number as the visitor writes one.</returns>
    public static string Number(Integer number)
    {
        ArgumentNullException.ThrowIfNull(number);
        return Number(number.Whole);
    }

    /// <summary>
    ///     Any value object, written for the reader: a <see cref="Rask.Values.Moment" />, a <see cref="Rask.Values.Day" />, a
    ///     <see cref="Rask.Values.Number" /> or an <see cref="Integer" /> as the overloads above write it, a
    ///     <see cref="Rask.Values.Text" /> as its text, a <see cref="DateRange" /> or a <see cref="Rask.Values.Range" /> as
    ///     its two ends — "3/1/2026 – 3/10/2026", "3/1/2026 – open-ended" (the catalog's <c>RangeOpenEnded</c>) — and one of
    ///     several values as its own <see cref="object.ToString" />.
    /// </summary>
    /// <param name="value">The value object, or null.</param>
    /// <returns>The value as the visitor reads it; empty for none.</returns>
    public static string Value(Value? value) => value switch
    {
        null => "",
        Rask.Values.Moment moment => Moment(moment),
        Rask.Values.Day day => Day(day),
        Rask.Values.Number number => Number(number),
        Integer whole => Number(whole),
        DateRange days => Span(days.From, days.To),
        Rask.Values.Range range when range.Ends() is { } ends => Span(ends.Start, ends.End),
        _ => value.ToString(),
    };

    // A range's two ends, each as its own kind is written; an open end in the catalog's words.
    private static string Span(object start, object? end) =>
        end is null
            ? Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.RangeOpenEnded, "{0} – open-ended", End(start))
            : End(start) + " – " + End(end);

    private static string End(object end) => end switch
    {
        Value value => Value(value),
        DateOnly day => Day(day),
        DateTime moment => Moment(moment),
        DateTimeOffset moment => Moment(moment),
        IFormattable formattable => formattable.ToString(null, Culture),
        _ => end.ToString() ?? "",
    };
}
