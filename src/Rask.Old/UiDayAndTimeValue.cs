using System.Linq.Expressions;

namespace Rask.Old;

/// <summary>
///     What a <see cref="UiDayAndTime{T}" /> is bound to — one <c>DateTime</c> or <c>DateTime?</c>, in UTC — shown on the
///     clocks of <see cref="Clock.Zone" />, taken apart into its day and its time there, and put together again from
///     either and held in UTC (<see cref="UiZone" />).
/// </summary>
internal static class UiDayAndTimeValue
{
    /// <summary>
    ///     Throws for a bound type that is no moment: the control binds a <c>DateTime</c>, a <c>DateTime?</c> or a
    ///     <see cref="Values.Moment" /> value object (<c>OpeningMoment</c>), made through its generated <c>TryCreate</c>.
    /// </summary>
    internal static void Check<T>()
    {
        if (typeof(T) != typeof(DateTime) && typeof(T) != typeof(DateTime?) && !IsMoment<T>())
        {
            throw new InvalidOperationException(
                $"Ui.DayAndTime binds a DateTime, a DateTime? or a Moment value object, not a {typeof(T).Name}. A day alone is "
                + "Ui.DatePicker, a time alone Ui.TimePicker.");
        }
    }

    /// <summary>Whether the control is bound to a <see cref="Values.Moment" /> value object.</summary>
    internal static bool IsMoment<T>() => typeof(Values.Moment).IsAssignableFrom(typeof(T));

    /// <summary>
    ///     The moment value object a time shown on the clocks of <see cref="Clock.Zone" /> names — made through its
    ///     generated <c>TryCreate</c>, so every rule it declares is asked — or what its rules say against it.
    /// </summary>
    internal static (T? Made, string? Refused) Made<T>(DateTime shown)
    {
        var field = Values.ValueFields.Of(typeof(T)) ?? throw new InvalidOperationException(
            $"Ui.DayAndTime.Bind(() => …) over a {typeof(T).Name} makes it with the TryCreate the Rask generator writes: declare "
            + $"{typeof(T).Name} as a public `partial record` of one value in a project the generator runs on.");
        return field.Make(UiZone.Held(shown), out var problems) is T made
            ? (made, null)
            : (default, string.Join(" ", Values.GeneratedValueRules.Messages(problems)));
    }

    /// <summary>
    ///     Whether nothing chosen is an answer, as for a select's choices: a <c>DateTime?</c> the model does not require. A
    ///     <c>DateTime</c> always holds a moment, and a required member must be given one.
    /// </summary>
    /// <param name="bound">The control's bind expression, or null for a control bound to nothing.</param>
    internal static bool MayBeEmpty<T>(LambdaExpression? bound) => UiChoices.MayBeEmpty(bound, typeof(T));

    /// <summary>
    ///     The moment <paramref name="value" /> holds, as the clocks of <see cref="Clock.Zone" /> show it; nothing for no
    ///     value, or for a <c>DateTime</c> never set.
    /// </summary>
    internal static DateTime? Read<T>(T? value) => value switch
    {
        DateTime moment when moment != default => UiZone.Shown(moment),
        Values.Moment moment => UiZone.Shown(moment.Utc.UtcDateTime),
        _ => null,
    };

    /// <summary>
    ///     A moment shown on the clocks of <see cref="Clock.Zone" /> as <typeparamref name="T" />, held in UTC: nothing
    ///     becomes <see langword="null" />, or the unset <c>DateTime</c>.
    /// </summary>
    internal static T As<T>(DateTime? moment) => moment is { } chosen ? (T)(object)UiZone.Held(chosen) : default!;

    /// <summary>A bound (UTC) limit as the clocks of <see cref="Clock.Zone" /> show it.</summary>
    internal static DateTime? Shown(DateTime? utc) => UiZone.Shown(utc);

    /// <summary>The day of <paramref name="moment" />.</summary>
    internal static DateOnly? Day(DateTime? moment) => moment is { } whole ? DateOnly.FromDateTime(whole) : null;

    /// <summary>The time of day of <paramref name="moment" />, to the tick.</summary>
    internal static TimeOnly? Time(DateTime? moment) => moment is { } whole ? TimeOnly.FromDateTime(whole) : null;

    /// <summary>
    ///     The moment on another day, at the time it had — seconds and all; a first day is its first minute. No day is
    ///     no moment: a day taken away takes its time with it.
    /// </summary>
    internal static DateTime? OnDay(DateTime? moment, DateOnly? day) =>
        day is { } chosen ? chosen.ToDateTime(Time(moment) ?? TimeOnly.MinValue) : null;

    /// <summary>
    ///     The moment at another time of its day. A time showing the hour and the minute the moment already has
    ///     leaves it as it is: the field writes no seconds, and seconds the value held are not lost by a save. A time
    ///     taken away is the day's first minute; with no day there is no time to give.
    /// </summary>
    internal static DateTime? AtTime(DateTime? moment, TimeOnly? time)
    {
        if (moment is not { } whole)
        {
            return null;
        }

        if (time is { } then && then.Hour == whole.Hour && then.Minute == whole.Minute)
        {
            return whole;
        }

        return DateOnly.FromDateTime(whole).ToDateTime(time ?? TimeOnly.MinValue);
    }

    /// <summary>
    ///     The time of <paramref name="bound" /> when <paramref name="day" /> is its day — what the time picker may not go
    ///     past on the first or the last day — and nothing on any other day.
    /// </summary>
    internal static TimeOnly? TimeOnBoundDay(DateOnly? day, DateTime? bound) =>
        day is { } shown && Day(bound) == shown ? Time(bound) : null;

    /// <summary>
    ///     The moment kept between <paramref name="min" /> and <paramref name="max" />: a day picked onto the first day
    ///     with an earlier time takes the earliest moment, and so for the last — the pickers refuse the rest themselves.
    ///     The moment is shown on the clocks of <see cref="Clock.Zone" />; the limits are UTC, as the control's are.
    /// </summary>
    internal static DateTime Within(DateTime moment, DateTime? min, DateTime? max)
    {
        if (Shown(min) is { } earliest && moment < earliest)
        {
            return earliest;
        }

        return Shown(max) is { } latest && moment > latest ? latest : moment;
    }
}
