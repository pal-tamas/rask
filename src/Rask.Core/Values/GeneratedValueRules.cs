using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Core.Forms;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Values;

/// <summary>
///     What the generated half of a value object declared from <see cref="Value" /> or one of its bases is built
///     from: <c>Create</c>, <c>TryCreate</c>, <c>CreateOptional</c> and the <c>__Problems</c> a form asks all make
///     the value through its constructor, and read the answer here. Called by generated code; not an API to write
///     against.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedValueRules
{
    /// <summary>Opens an attempt: a value refused while it is open is recorded instead of thrown.</summary>
    /// <returns>The attempt, to dispose once the value is made.</returns>
    public static ValueAttempt Attempt() => ValueAttempt.Begin();

    /// <summary>
    ///     Opens a loading scope: a value made while it is open is kept as given, its rules not asked — what a generated
    ///     wire codec rebuilds a value it read inside, as a row is loaded.
    /// </summary>
    /// <returns>The scope, to dispose on this thread once the value is made.</returns>
    public static ValueLoading Loading() => ValueLoading.Begin();

    /// <summary>
    ///     What a control bound to a value object declared from <see cref="FileValue" /> is told — the types it takes, the
    ///     most it may hold and what a file is told before it is read — read off a value of it made without a file, which
    ///     checks nothing. Its generated <c>__Field</c>.
    /// </summary>
    /// <param name="make">Makes the value object, from no file.</param>
    /// <returns>Its field.</returns>
    public static FieldShape FileField(Action make)
    {
        var rules = DeclaredRules.Read(make) as FileRules ?? FileRules.Declared(0, null, null);
        return new FieldShape(FieldKind.File)
        {
            Accept = rules.Accept,
            MaxSize = rules.MaxSize > 0 ? rules.MaxSize : null,
            FileRefusal = rules.Refusal,
        };
    }

    /// <summary>
    ///     Registers a value object of one value, so a form's model may hold it as it is —
    ///     <c>public TankCapacity? Size { get; set; }</c> — and a control bound to it shows and is typed into the value it
    ///     holds, makes it through its <c>TryCreate</c>, and is told its field. Called by the generated module initializer
    ///     of the assembly that declares it.
    /// </summary>
    /// <typeparam name="TValue">The value object.</typeparam>
    /// <typeparam name="THeld">The value it holds.</typeparam>
    /// <param name="held">Reads the value it holds.</param>
    /// <param name="make">Its generated <c>TryCreate</c>.</param>
    /// <param name="shape">Its generated <c>__Field</c>; null for one that declares no field of its own.</param>
    public static void Field<TValue, THeld>(Func<TValue, THeld> held, ValueMaker<TValue, THeld> make, Func<FieldShape>? shape)
        where TValue : Value
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(make);

        ValueFields.Add(typeof(TValue), new ValueField(
            typeof(THeld),
            value => held((TValue)value),
            (object? value, out IReadOnlyList<Problem> problems) =>
                make((THeld)value!, out var made, out problems) ? made : null,
            shape));
    }

    /// <summary>
    ///     Registers a value object of several values, so a form's model may hold it as it is —
    ///     <c>public Opening? Start { get; set; }</c>, or <c>public Change&lt;Opening?&gt; Start { get; set; }</c> — and a
    ///     control is bound to each of its members (<c>() =&gt; m.Start!.Date</c>), typed into its draft and made through
    ///     its <c>TryCreate</c> as the whole. Called by the generated module initializer of the assembly that declares it.
    /// </summary>
    /// <typeparam name="TValue">The value object.</typeparam>
    /// <typeparam name="TDraft">Its generated draft: a property per member, as typed.</typeparam>
    /// <param name="draft">Makes a draft, every member empty.</param>
    /// <param name="shape">Its generated <c>__Field</c> (a range's); null for one that declares no field of its own.</param>
    public static void Group<TValue, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TDraft>(
        Func<TDraft> draft, Func<FieldShape>? shape)
        where TValue : Value
        where TDraft : ValueDraft
    {
        ArgumentNullException.ThrowIfNull(draft);

        var members = typeof(TDraft).GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(static p => p.CanRead && p.CanWrite)
            .ToDictionary(static p => p.Name, StringComparer.Ordinal);
        ValueGroups.Add(typeof(TDraft), new ValueGroup<TValue>(() => draft(), members, shape));
    }

    /// <summary>The exception <c>X.Create(…, field)</c> throws for a value its rules refused.</summary>
    /// <param name="problems">What the rules said.</param>
    /// <param name="field">The field the value came from, as a form names it, put in front of each problem's own; or null.</param>
    /// <returns>The exception: a problem about the whole value under <paramref name="field" />, one about a member under <c>field.Member</c>.</returns>
    public static RaskValidationException Refused(IReadOnlyList<Problem> problems, string? field)
    {
        ArgumentNullException.ThrowIfNull(problems);

        return new RaskValidationException([.. problems.Select(problem => new FieldFailure(problem.Message, Path(field, problem.Field)))]);
    }

    /// <summary>The messages of <paramref name="problems" />, in order: what a form shows under the field.</summary>
    /// <param name="problems">What the rules said.</param>
    /// <returns>One message per problem.</returns>
    public static IReadOnlyList<string> Messages(IReadOnlyList<Problem> problems)
    {
        ArgumentNullException.ThrowIfNull(problems);

        return problems.Count == 0 ? [] : [.. problems.Select(static p => p.Message)];
    }

    /// <summary>
    ///     The instant <paramref name="text" /> writes — one without an offset is a wall-clock time of
    ///     <see cref="Clock.Zone" />: what a <see cref="Moment" />'s <c>Parse</c> reads.
    /// </summary>
    /// <param name="text">The moment as text: ISO 8601 (with or without an offset), or as <paramref name="format" /> writes it.</param>
    /// <param name="format">The exact format it is written in, culture-invariant; null for ISO 8601.</param>
    /// <returns>The moment, of <see cref="DateTimeKind.Utc" />.</returns>
    /// <exception cref="FormatException"><paramref name="text" /> is no moment.</exception>
    public static DateTime ParseMoment(string text, string? format) =>
        WallText.TryMoment(text, format, out var moment) ? moment : throw WallText.NotA("moment", text, format);

    /// <summary>The moment <paramref name="text" /> writes, as <see cref="ParseMoment" /> reads it; false when it is none.</summary>
    /// <param name="text">The moment as text.</param>
    /// <param name="format">The exact format it is written in, culture-invariant; null for ISO 8601.</param>
    /// <param name="moment">The moment read; default when it is none.</param>
    /// <returns>Whether <paramref name="text" /> is a moment.</returns>
    public static bool TryParseMoment(string? text, string? format, out DateTime moment) => WallText.TryMoment(text, format, out moment);

    /// <summary>
    ///     The instant <paramref name="local" /> names on the clocks of <paramref name="zone" />, by the one rule a
    ///     <see cref="Moment" /> follows (a repeated hour is its first occurrence, a skipped one moves forward): what a
    ///     <see cref="Moment" />'s <c>FromLocal</c> makes it from.
    /// </summary>
    /// <param name="local">The wall-clock time; one of <see cref="DateTimeKind.Utc" /> or <see cref="DateTimeKind.Local" /> is the instant it names.</param>
    /// <param name="zone">The zone whose clocks show it; null for <see cref="Clock.Zone" />.</param>
    /// <returns>The instant, of <see cref="DateTimeKind.Utc" />.</returns>
    public static DateTime MomentFromLocal(DateTime local, TimeZoneInfo? zone) => WallClock.ToUtc(local, zone ?? Clock.Zone);

    /// <summary>The day <paramref name="text" /> writes — a moment's day on the wall calendar, for a moment: what a <see cref="Day" />'s <c>Parse</c> reads.</summary>
    /// <param name="text">The day (or a moment) as text: ISO 8601, or as <paramref name="format" /> writes it.</param>
    /// <param name="format">The exact format it is written in, culture-invariant; null for ISO 8601.</param>
    /// <returns>The day.</returns>
    /// <exception cref="FormatException"><paramref name="text" /> is no day.</exception>
    public static DateOnly ParseDay(string text, string? format) =>
        WallText.TryDay(text, format, out var day) ? day : throw WallText.NotA("day", text, format);

    /// <summary>The day <paramref name="text" /> writes, as <see cref="ParseDay" /> reads it; false when it is none.</summary>
    /// <param name="text">The day as text.</param>
    /// <param name="format">The exact format it is written in, culture-invariant; null for ISO 8601.</param>
    /// <param name="day">The day read; default when it is none.</param>
    /// <returns>Whether <paramref name="text" /> is a day.</returns>
    public static bool TryParseDay(string? text, string? format, out DateOnly day) => WallText.TryDay(text, format, out day);

    /// <summary>What a value left empty is told, as the only message.</summary>
    /// <returns>The required message, worded like every other rule.</returns>
    public static IReadOnlyList<string> Required() => [ValueWords.Say(new ValueProblem(ValueProblemKind.Required))];

    /// <summary>The problem of a member <c>CreateOptional</c> was given nothing for while the others were filled.</summary>
    /// <param name="member">The member left empty.</param>
    /// <returns>The required message, under the member.</returns>
    public static Problem Missing(string member) => new(member, ValueWords.Say(new ValueProblem(ValueProblemKind.Required)));

    /// <summary>
    ///     Makes a value object that checks itself as it is made, under the field that holds it: a refusal about its
    ///     <c>End</c> becomes one about <c>Km.End</c>, where the form shows it.
    /// </summary>
    /// <typeparam name="T">The value object.</typeparam>
    /// <param name="field">The member of the model that holds it.</param>
    /// <param name="make">Makes it.</param>
    /// <returns>What <paramref name="make" /> made.</returns>
    /// <exception cref="RaskValidationException">Its rules refused it; every failure named under <paramref name="field" />.</exception>
    public static T Under<T>(string field, Func<T> make)
    {
        ArgumentNullException.ThrowIfNull(make);

        try
        {
            return make();
        }
        catch (RaskValidationException refused)
        {
            throw new RaskValidationException(
                [.. refused.Failures.Select(f => new FieldFailure(f.Message, f.Fields.Count == 0 ? [field] : [.. f.Fields.Select(m => field + "." + m)]))],
                refused);
        }
    }

    /// <summary>
    ///     One end of a <see cref="DayRange{TDay}" /> or a <see cref="MomentRange{TMoment}" /> made from the value it holds,
    ///     inside the range's own attempt: what the end's type refuses is recorded under <paramref name="member" />
    ///     (<c>From</c>, <c>To</c>), so the range's <c>TryCreate</c> answers for both ends at once.
    /// </summary>
    /// <typeparam name="TEnd">The end's value object.</typeparam>
    /// <typeparam name="THeld">The value it holds.</typeparam>
    /// <param name="make">The end's generated <c>TryCreate</c>.</param>
    /// <param name="held">The value as given.</param>
    /// <param name="member">The range's member the end is.</param>
    /// <returns>The end, or null when its type refused it.</returns>
    public static TEnd? End<TEnd, THeld>(ValueMaker<TEnd, THeld> make, THeld held, string member)
        where TEnd : Value
    {
        ArgumentNullException.ThrowIfNull(make);

        if (make(held, out var made, out var problems))
        {
            return made;
        }

        ValueAttempt.Refuse([.. problems.Select(p => p with { Field = string.IsNullOrEmpty(p.Field) ? member : member + "." + p.Field })]);
        return null;
    }

    private static string[] Path(string? field, string? member)
    {
        if (string.IsNullOrEmpty(member))
        {
            return string.IsNullOrEmpty(field) ? [] : [field];
        }

        return string.IsNullOrEmpty(field) ? [member] : [field + "." + member];
    }
}
