namespace Rask.Values;

/// <summary>
///     The days of a <see cref="DateRange" />, each starting at a time of day other than midnight:
///     <c>DateRange.Of(day).StartingAt(new TimeOnly(6, 0))</c>, a working day from 06:00 to the next day's 06:00.
/// </summary>
/// <remarks>
///     Half-open, <c>[Start, End)</c>: the first day's start on the clocks of <see cref="Clock.Zone" /> is in it, the start
///     of the day after the last is not — so a moment at 06:00 on the dot is in one working day, never two, and windows of
///     days one after the other share no moment. A query reads <c>Contains</c> as two comparisons of the moment's
///     column, <c>at &gt;= @start AND at &lt; @end</c>. A query's window: it is never stored.
/// </remarks>
public sealed class ShiftedDateRange
{
    internal ShiftedDateRange(DateRange days, TimeOnly start)
    {
        Days = days;
        DayStart = start;
        Start = StartOf(days.From, start);
        End = StartOf(days.To.AddDays(1), start);
    }

    /// <summary>The days it shifts.</summary>
    public DateRange Days { get; }

    /// <summary>The time of day each day starts at.</summary>
    public TimeOnly DayStart { get; }

    /// <summary>The instant the window starts at, included: the first day at <see cref="DayStart" /> in <see cref="Clock.Zone" />.</summary>
    public DateTimeOffset Start { get; }

    /// <summary>The instant the window ends at, not included: the day after the last at <see cref="DayStart" />.</summary>
    public DateTimeOffset End { get; }

    /// <summary>Whether <paramref name="instant" /> is in the window: from <see cref="Start" />, up to but not at <see cref="End" />.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>True inside the window.</returns>
    public bool Contains(DateTimeOffset instant) => Start <= instant && instant < End;

    /// <summary>Whether <paramref name="moment" /> is in the window: <c>workDays.Contains(parcel.Moment)</c>.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>True inside the window.</returns>
    public bool Contains(Moment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        return Contains(moment.Utc);
    }

    /// <summary>The window as a person reads it: <c>2026. 11. 01. 06:00 – 2026. 11. 02. 06:00</c> in Hungarian.</summary>
    /// <returns>The window as text.</returns>
    public override string ToString() => Format.Moment(Start) + " – " + Format.Moment(End);

    private static DateTimeOffset StartOf(DateOnly day, TimeOnly start) =>
        new(WallClock.ToUtc(day.ToDateTime(start), Clock.Zone), TimeSpan.Zero);
}
