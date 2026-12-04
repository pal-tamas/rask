namespace Rask.Values;

/// <summary>
///     The base of a value object that is a stretch of time, each end a moment of its own type:
///     <c>public sealed partial record ReportPeriod : MomentRange&lt;ReportPeriodMoment&gt;;</c>
/// </summary>
/// <remarks>
///     <para>
///         Half-open, <c>[From, To)</c>: the range holds <see cref="From" /> and every instant up to — not including —
///         <see cref="To" />, so a hold that ends at 10:00 and one that starts at 10:00 are neighbours, not an overlap. Both
///         ends are UTC instants, so a range across the night summer time ends holds the repeated hour twice, as it
///         happened. A null <see cref="To" /> is open; a <see cref="To" /> before <see cref="From" /> is refused under
///         <c>To</c>.
///     </para>
///     <para>
///         The generated half writes the constructor, <c>Create(from, to)</c> over the UTC <see cref="DateTime" /> and over
///         the moment type itself, <c>TryCreate</c> and <c>CreateOptional</c>. Stored as two columns, <c>PeriodFrom</c> and
///         <c>PeriodTo</c> for a property <c>Period</c>; a query reads <c>Contains</c> and <c>Overlaps</c> as SQL.
///     </para>
/// </remarks>
/// <typeparam name="TMoment">The type of each end, a <see cref="Moment" /> of the app's own.</typeparam>
public abstract record MomentRange<TMoment> : Value
    where TMoment : Moment
{
    /// <summary>Keeps the two ends, once <paramref name="To" /> is not before <paramref name="From" />.</summary>
    /// <param name="From">The first instant of the range.</param>
    /// <param name="To">The instant the range ends at, not included; null for a range open at its end.</param>
    /// <exception cref="Rask.Cqrs.RaskValidationException">An end is missing, or the end is before the start.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the parameters are the record's members, From and To
    protected MomentRange(TMoment From, TMoment? To)
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        this.From = From;
        this.To = To;
        Check(RangeEnds.Problems(From?.Utc, To?.Utc, From is null ? null : WallClock.ToWall(From.Utc.UtcDateTime, Clock.Zone)));
    }

    /// <summary>The instant the range starts at, included.</summary>
    public TMoment From { get; }

    /// <summary>The instant the range ends at, not included; null when the range is open at its end.</summary>
    public TMoment? To { get; }

    /// <summary>How long the range lasts; null for a range open at its end.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public TimeSpan? Length => To is null ? null : To.Utc - From.Utc;

    /// <summary>Whether <paramref name="instant" /> is in the range: from <see cref="From" />, up to but not at <see cref="To" />.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>True inside the range.</returns>
    public bool Contains(DateTimeOffset instant) => From.Utc <= instant && (To is null || instant < To.Utc);

    /// <summary>Whether <paramref name="moment" /> is in the range: <c>report.Period.Contains(fueling.At)</c>.</summary>
    /// <param name="moment">The moment.</param>
    /// <returns>True inside the range.</returns>
    public bool Contains(Moment moment)
    {
        ArgumentNullException.ThrowIfNull(moment);
        return Contains(moment.Utc);
    }

    /// <summary>
    ///     Whether the two ranges share an instant; ranges that only touch (one ends where the other starts) do not, and an
    ///     open end reaches every later instant.
    /// </summary>
    /// <typeparam name="TOther">The other range's moment type.</typeparam>
    /// <param name="other">The other range.</param>
    /// <returns>True when an instant is in both.</returns>
    public bool Overlaps<TOther>(MomentRange<TOther> other)
        where TOther : Moment
    {
        ArgumentNullException.ThrowIfNull(other);
        return (other.To is null || From.Utc < other.To.Utc) && (To is null || other.From.Utc < To.Utc);
    }

    /// <summary>The range as ISO 8601 UTC instants: <c>2026-01-01T00:00:00Z..2026-02-01T00:00:00Z</c>, open as <c>…Z..</c>.</summary>
    /// <returns>The range as text.</returns>
    public sealed override string ToString() => From + ".." + To;
}
