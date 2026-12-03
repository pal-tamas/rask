namespace Rask.Values;

/// <summary>
///     The base of a value object that is a stretch of calendar days, each end a day of its own type:
///     <c>public sealed partial record RefundWindow : DayRange&lt;RegistrationDay&gt;;</c>
/// </summary>
/// <remarks>
///     <para>
///         Both ends are included: a range from the 1st to the 31st holds the whole of the 31st, and a moment counts as in
///         it when its day on the calendar of <see cref="Clock.Zone" /> is. A null <see cref="To" /> is open: the range holds
///         every day from <see cref="From" /> on. A <see cref="To" /> before <see cref="From" /> is refused under <c>To</c>.
///     </para>
///     <para>
///         The generated half writes the constructor, <c>Create(from, to)</c> over the days' <see cref="DateOnly" /> and over
///         the day type itself, <c>TryCreate</c> and <c>CreateOptional</c>; a day an end's own type refuses is refused under
///         that end (<c>Refund.From</c>). Stored as two columns, <c>RefundFrom</c> and <c>RefundTo</c> for a property
///         <c>Refund</c>; a query reads <c>Contains</c> and <c>Overlaps</c> as SQL.
///     </para>
/// </remarks>
/// <typeparam name="TDay">The type of each end, a <see cref="Day" /> of the app's own.</typeparam>
public abstract record DayRange<TDay> : Value
    where TDay : Day
{
    /// <summary>Keeps the two ends, once <paramref name="To" /> is not before <paramref name="From" />.</summary>
    /// <param name="From">The first day of the range.</param>
    /// <param name="To">The last day, included; null for a range open at its end.</param>
    /// <exception cref="Rask.Cqrs.RaskValidationException">An end is missing, or the last day is before the first.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the parameters are the record's members, From and To
    protected DayRange(TDay From, TDay? To)
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        this.From = From;
        this.To = To;
        Check(RangeEnds.Problems(From?.Value, To?.Value, From?.Value));
    }

    /// <summary>The first day of the range.</summary>
    public TDay From { get; }

    /// <summary>The last day of the range, included; null when the range is open at its end.</summary>
    public TDay? To { get; }

    /// <summary>How many days the range holds, both ends counted; null for a range open at its end.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int? Days => To is null ? null : To.Value.DayNumber - From.Value.DayNumber + 1;

    /// <summary>Whether <paramref name="day" /> is one of the range's days.</summary>
    /// <param name="day">The day.</param>
    /// <returns>True from the first day to the last, both included.</returns>
    public bool Contains(DateOnly day) => From.Value <= day && (To is null || day <= To.Value);

    /// <summary>Whether <paramref name="day" /> is one of the range's days: <c>vehicle.Refund.Contains(fueling.Day)</c>.</summary>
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

    /// <summary>Whether the two ranges share at least one day; an open end reaches every later day.</summary>
    /// <typeparam name="TOther">The other range's day type.</typeparam>
    /// <param name="other">The other range.</param>
    /// <returns>True when a day is in both.</returns>
    public bool Overlaps<TOther>(DayRange<TOther> other)
        where TOther : Day
    {
        ArgumentNullException.ThrowIfNull(other);
        return (other.To is null || From.Value <= other.To.Value) && (To is null || other.From.Value <= To.Value);
    }

    /// <summary>The range as ISO 8601 days, culture-invariant: <c>2026-01-01..2026-01-31</c>, open as <c>2026-01-01..</c>.</summary>
    /// <returns>The range as text.</returns>
    public sealed override string ToString() => From + ".." + To;
}
