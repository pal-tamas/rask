using System.Globalization;

namespace Rask.Values;

/// <summary>
///     The base of a value object that holds one moment, an instant in UTC:
///     <c>public sealed partial record FuelingMoment(DateTime Value) : Moment(Value, NotAfterNow: true);</c>
/// </summary>
/// <remarks>
///     <para>
///         A moment is ALWAYS UTC, in storage and in code: <see cref="Utc" /> is the one value it holds, what every
///         database keeps, what two moments are compared, ordered and subtracted by. The positional <see cref="DateTime" />
///         it is made from is read as UTC — of <see cref="DateTimeKind.Utc" />, or <see cref="DateTimeKind.Unspecified" />
///         as a column hands one back; one of <see cref="DateTimeKind.Local" /> is converted from the machine's zone — so
///         <c>Create(Clock.Now.UtcDateTime)</c> is now. A LOCAL time — Rask's word for a clock reading in the app's time zone,
///         <see cref="Clock.Zone" />, never the server's — is made one only at the edge, explicitly: the
///         generated <c>FromLocal(local[, zone])</c> (a form's picker, a device that reports its own local time) and
///         <c>Parse</c> of a text without an offset read it on the clocks of <see cref="Clock.Zone" />.
///     </para>
///     <para>
///         Local time is for people and protocols only: <c>Format.Moment(m)</c> and the <c>Ui</c> components show a moment
///         in <see cref="Clock.Zone" />, <see cref="Day" /> is its calendar day there (what a report groups by), and
///         <see cref="LocalIn" /> is the one explicit way to a local <see cref="DateTime" />, for a device that keeps a
///         zone's time.
///     </para>
///     <para>
///         A local time names its instant by one rule, the one SQL Server's <c>AT TIME ZONE</c> follows: one the clock shows
///         twice when summer time ends is its FIRST occurrence (still in summer time), and one the clock skips when it
///         begins is moved forward by the jump — <c>02:30</c> is held as <c>03:30</c>.
///     </para>
///     <para>
///         The constructor checks the bounds and throws a <see cref="Rask.Cqrs.RaskValidationException" /> when one
///         refuses the moment; "now" is <see cref="Clock.Now" />, so a test that sets the clock moves it. Two values
///         are equal when they are of the same type and hold the same instant.
///     </para>
/// </remarks>
public abstract record Moment : Value
{
    /// <summary>Keeps <paramref name="Value" />, in UTC, once the bounds the other arguments declare accept it.</summary>
    /// <param name="Value">
    ///     The moment in UTC — the derived record's own positional parameter; one of <see cref="DateTimeKind.Local" /> is
    ///     converted from the machine's zone.
    /// </param>
    /// <param name="NotBefore">The earliest moment it may be, in UTC, or null.</param>
    /// <param name="NotAfter">The latest moment it may be, in UTC, or null.</param>
    /// <param name="NotAfterNow">Whether a moment after now is refused.</param>
    /// <param name="Message">
    ///     What a moment that breaks a rule declared here is told, said once however many it breaks; or null for the
    ///     framework's words for each.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="NotBefore" /> is after <paramref name="NotAfter" />.</exception>
    /// <exception cref="Rask.Cqrs.RaskValidationException">A bound refuses the moment.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `Moment(Value, NotAfterNow: true)`
    protected Moment(DateTime Value, DateTime? NotBefore = null, DateTime? NotAfter = null, bool NotAfterNow = false, string? Message = null)
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        if (NotBefore > NotAfter)
        {
            throw new ArgumentOutOfRangeException(nameof(NotBefore), NotBefore, "The earliest moment is after the latest.");
        }

        if (DeclaredRules.IsReading)
        {
            DeclaredRules.Note(new MomentRules(InUtc(NotBefore), InUtc(NotAfter), NotAfterNow));
        }

        this.Value = InUtc(Value);
        Utc = new DateTimeOffset(this.Value);
        if (!RowLoading.IsOn)
        {
            Check(Problems(this.Value, InUtc(NotBefore), InUtc(NotAfter), NotAfterNow, Message));
        }
    }

    /// <summary>
    ///     The instant it holds, in UTC (offset zero): THE value — what a database keeps, what two moments are equal,
    ///     ordered and subtracted by, and what code computes with: <c>fueling.At.Utc - started.Utc</c>.
    /// </summary>
    public DateTimeOffset Utc { get; }

    /// <summary>
    ///     The instant it holds as a <see cref="DateTime" /> of <see cref="DateTimeKind.Utc" />: the positional parameter's
    ///     storage, for the record's own members; read <see cref="Utc" /> outside it.
    /// </summary>
    protected DateTime Value { get; }

    /// <summary>What it converts as: its UTC instant, a <see cref="DateTime" /> of <see cref="DateTimeKind.Utc" />.</summary>
    private protected sealed override IConvertible Held => Value;

    /// <summary>The day of the moment on the calendar of <see cref="Clock.Zone" />: what a report groups moments by.</summary>
    public DateOnly Day => DateOnly.FromDateTime(WallClock.ToWall(Value, Clock.Zone));

    /// <summary>
    ///     The moment as the clocks of <paramref name="zone" /> show it, its local time there: what a device that keeps that zone's local time is
    ///     told, <c>moment.LocalIn(pumpZone)</c>.
    /// </summary>
    /// <param name="zone">The zone whose clocks show it.</param>
    /// <returns>The local time, of <see cref="DateTimeKind.Unspecified" />.</returns>
    public DateTime LocalIn(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return WallClock.ToWall(Value, zone);
    }

    /// <summary>
    ///     The instant it holds, written as ISO 8601 in UTC with its Z, culture-invariant — <c>2026-11-23T07:35:00Z</c>: a
    ///     value's text, which <c>Parse</c> reads back, not its display (that is <c>Format.Moment</c>'s).
    /// </summary>
    /// <returns>The moment as text.</returns>
    public sealed override string ToString() => Value.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture);

    // A DateTime as the instant it names: UTC as it is, an unspecified one (a column's) read as UTC, a local one converted.
    private static DateTime InUtc(DateTime moment) =>
        moment.Kind == DateTimeKind.Local ? moment.ToUniversalTime() : DateTime.SpecifyKind(moment, DateTimeKind.Utc);

    private static DateTime? InUtc(DateTime? moment) => moment is { } given ? InUtc(given) : null;

    private static List<Problem>? Problems(DateTime moment, DateTime? notBefore, DateTime? notAfter, bool notAfterNow, string? message)
    {
        if (moment < notBefore)
        {
            return [Say(ValueProblemKind.BeforeEarliest, notBefore, message)];
        }

        var latest = notAfter;
        if (notAfterNow && Clock.Now.UtcDateTime is var now && (latest is not { } declared || now < declared))
        {
            latest = now;
        }

        return moment > latest ? [Say(ValueProblemKind.AfterLatest, latest, message)] : null;
    }

    // The limit is said as a person reads it: on the wall clock of Clock.Zone.
    private static Problem Say(ValueProblemKind kind, DateTime? limit, string? message) =>
        Problem.Whole(ValueWords.Say(new ValueProblem(kind, limit is { } utc ? WallClock.ToWall(utc, Clock.Zone) : null, message)));
}
