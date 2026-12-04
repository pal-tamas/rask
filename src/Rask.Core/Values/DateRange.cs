namespace Rask.Values;

/// <summary>
///     A stretch of calendar days, both ends included: <c>public DateRange Dates { get; private set; }</c>, made by
///     <c>DateRange.Create(from, to)</c>, <c>DateRange.Month(2026, 11)</c>, <c>DateRange.Quarter(2026, 4)</c>,
///     <c>DateRange.Year(2026)</c> or <c>DateRange.Of(day)</c>.
/// </summary>
/// <remarks>
///     <para>
///         A range from the 1st to the 30th holds the whole of the 30th, and a moment counts as in it when its day on the
///         calendar of <see cref="Clock.Zone" /> is. A <see cref="To" /> before <see cref="From" /> is its own rule, refused
///         under <c>To</c>, so no range exists that ends before it starts; one day is a range of one day.
///     </para>
///     <para>
///         Stored as two date columns, <c>DatesFrom</c> and <c>DatesTo</c> for a property <c>Dates</c>; a query reads
///         <c>Contains</c> and <c>Overlaps</c> as comparisons of those columns, which an index serves. A bound form field
///         is two date pickers under one label, a backwards end said under the second.
///     </para>
///     <para>
///         An app's range with rules of its own derives from it — <c>public sealed partial record RefundPeriod : DateRange</c>
///         with its own <c>Rules()</c> — and is all of the above too.
///     </para>
/// </remarks>
public partial record DateRange : Value
{
    /// <summary>Keeps the two ends, once <paramref name="To" /> is not before <paramref name="From" />.</summary>
    /// <param name="From">The first day of the range.</param>
    /// <param name="To">The last day, included.</param>
    /// <exception cref="Rask.Cqrs.RaskValidationException">The last day is before the first, or a derived range's rule refuses it.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the parameters are the record's members, From and To
    public DateRange(DateOnly From, DateOnly To)
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        this.From = From;
        this.To = To;
        Check(To < From ? [new Problem(nameof(To), ValueWords.Say(new ValueProblem(ValueProblemKind.EndBeforeStart, From)))] : null);
    }

    /// <summary>The first day of the range.</summary>
    public DateOnly From { get; }

    /// <summary>The last day of the range, included.</summary>
    public DateOnly To { get; }

    /// <summary>How many days the range holds, both ends counted: 30 for November.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>The one day <paramref name="day" />, as a range.</summary>
    /// <param name="day">The day.</param>
    /// <returns>The range from the day to the same day.</returns>
    public static DateRange Of(DateOnly day) => new(day, day);

    /// <summary>The days of a month: <c>DateRange.Month(2026, 11)</c> is 2026-11-01 to 2026-11-30.</summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <returns>The month's range.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The year or the month is out of range.</exception>
    public static DateRange Month(int year, int month)
    {
        var first = new DateOnly(year, month, 1);
        return new DateRange(first, first.AddMonths(1).AddDays(-1));
    }

    /// <summary>The days of a quarter: <c>DateRange.Quarter(2026, 4)</c> is 2026-10-01 to 2026-12-31.</summary>
    /// <param name="year">The year.</param>
    /// <param name="quarter">The quarter, 1 to 4.</param>
    /// <returns>The quarter's range.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The year is out of range, or the quarter is not 1 to 4.</exception>
    public static DateRange Quarter(int year, int quarter)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quarter, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quarter, 4);

        var first = new DateOnly(year, ((quarter - 1) * 3) + 1, 1);
        return new DateRange(first, first.AddMonths(3).AddDays(-1));
    }

    /// <summary>The days of a year: <c>DateRange.Year(2026)</c> is 2026-01-01 to 2026-12-31.</summary>
    /// <param name="year">The year.</param>
    /// <returns>The year's range.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The year is out of range.</exception>
    public static DateRange Year(int year) => new(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31));

    /// <summary>Whether <paramref name="day" /> is one of the range's days.</summary>
    /// <param name="day">The day.</param>
    /// <returns>True from the first day to the last, both included.</returns>
    public bool Contains(DateOnly day) => From <= day && day <= To;

    /// <summary>Whether <paramref name="day" /> is one of the range's days: <c>period.Dates.Contains(invoice.Issued)</c>.</summary>
    /// <param name="day">The day.</param>
    /// <returns>True from the first day to the last, both included.</returns>
    public bool Contains(Day day)
    {
        ArgumentNullException.ThrowIfNull(day);
        return Contains(day.Value);
    }

    /// <summary>
    ///     Whether <paramref name="moment" /> falls on one of the range's days, on the calendar of <see cref="Clock.Zone" />:
    ///     any time of the last day counts.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>True when its day is in the range.</returns>
    public bool Contains(Moment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        return Contains(moment.Day);
    }

    /// <summary>Whether the two ranges share at least one day: ranges that meet on one day overlap.</summary>
    /// <param name="other">The other range.</param>
    /// <returns>True when a day is in both.</returns>
    public bool Overlaps(DateRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return From <= other.To && other.From <= To;
    }

    /// <summary>
    ///     The same days, each starting at <paramref name="start" /> on the clocks of <see cref="Clock.Zone" /> and lasting
    ///     until the next day's: <c>DateRange.Of(day).StartingAt(new TimeOnly(6, 0))</c> is a fuel day, 06:00 to the next
    ///     06:00, the last 06:00 left out. A query's window, never stored.
    /// </summary>
    /// <param name="start">The time of day each day starts at.</param>
    /// <returns>The window of time the shifted days cover.</returns>
    public ShiftedDateRange StartingAt(TimeOnly start) => new(this, start);

    /// <summary>
    ///     The range as a person reads it, each day in the visitor's short date with a dash between:
    ///     <c>2026. 11. 01. – 2026. 11. 30.</c> in Hungarian. JSON, a column and an address keep each day as ISO 8601.
    /// </summary>
    /// <returns>The range as text.</returns>
    public sealed override string ToString() => Format.Day(From) + " – " + Format.Day(To);
}
