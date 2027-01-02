using System.Globalization;

namespace Rask.Values;

/// <summary>
///     One calendar day. Hold one as it is — <c>public Day DueOn { get; }</c>, <c>new Day(date)</c> — or name it after what
///     it is, with the rules your domain says:
///     <c>public sealed partial record InvoiceDay(DateOnly Value) : Day(Value, NotAfterToday: true);</c>
/// </summary>
/// <remarks>
///     The constructor checks the bounds and throws a <see cref="UnprocessableContent" /> when one refuses
///     the day; the generated half is <see cref="Text" />'s, for a <see cref="DateOnly" />. "Today" is
///     <see cref="Clock.Today" />, the day on the app's wall clock, so a test that sets the clock moves it. Two values
///     are equal when they are of the same type and hold the same day.
/// </remarks>
public partial record Day : Value
{
    /// <summary>Keeps <paramref name="Value" />: a day with no rules of its own.</summary>
    /// <param name="Value">The day.</param>
#pragma warning disable IDE1006 // PascalCase on purpose: the parameter is the positional Value of every day
    public Day(DateOnly Value)
#pragma warning restore IDE1006
        : this(Value, null, null, false, null)
    {
    }

    /// <summary>Keeps <paramref name="Value" /> once the bounds the other arguments declare accept it.</summary>
    /// <param name="Value">The day as given; the derived record's own positional parameter.</param>
    /// <param name="NotBefore">The earliest day it may be, or null.</param>
    /// <param name="NotAfter">The latest day it may be, or null.</param>
    /// <param name="NotAfterToday">Whether a day after today is refused.</param>
    /// <param name="Message">
    ///     What a day that breaks a rule declared here is told, said once however many it breaks; or null for the
    ///     framework's words for each.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="NotBefore" /> is after <paramref name="NotAfter" />.</exception>
    /// <exception cref="UnprocessableContent">A bound refuses the day.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `Day(Value, NotAfterToday: true)`
#pragma warning disable S3427 // both are needed: `new Day(v)` for a plain one, and named bounds for a derived record — `Day(Value, NotAfterToday: true)`
    protected Day(DateOnly Value, DateOnly? NotBefore = null, DateOnly? NotAfter = null, bool NotAfterToday = false, string? Message = null)
#pragma warning restore S3427
#pragma warning restore IDE1006
        : base(checkNow: false)
    {
        if (NotBefore > NotAfter)
        {
            throw new ArgumentOutOfRangeException(nameof(NotBefore), NotBefore, "The earliest day is after the latest.");
        }

        if (DeclaredRules.IsReading)
        {
            DeclaredRules.Note(new DayRules(NotBefore, NotAfter, NotAfterToday));
        }

        this.Value = Value;
        if (!RowLoading.IsOn)
        {
            Check(Problems(Value, NotBefore, NotAfter, NotAfterToday, Message));
        }
    }

    /// <summary>The day it holds.</summary>
    public DateOnly Value { get; }

    /// <inheritdoc />
    private protected sealed override IConvertible Held => Value.ToDateTime(TimeOnly.MinValue);

    /// <summary>The day it holds, written as ISO 8601, culture-invariant: a value's text, not its display (that is the UI's).</summary>
    /// <returns>The day as text.</returns>
    public sealed override string ToString() => Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static List<Problem>? Problems(DateOnly day, DateOnly? notBefore, DateOnly? notAfter, bool notAfterToday, string? message)
    {
        if (day < notBefore)
        {
            return [Say(ValueProblemKind.BeforeEarliest, notBefore, message)];
        }

        var latest = notAfter;
        if (notAfterToday && Clock.Today is var today && (latest is not { } declared || today < declared))
        {
            latest = today;
        }

        return day > latest ? [Say(ValueProblemKind.AfterLatest, latest, message)] : null;
    }

    private static Problem Say(ValueProblemKind kind, object? limit, string? message) =>
        Problem.Whole(ValueWords.Say(new ValueProblem(kind, limit, message)));
}
