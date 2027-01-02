using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace Rask.Values;

/// <summary>
///     The base of a value object that holds one text, with its rules declared where it is:
///     <c>public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 1000);</c>
/// </summary>
/// <remarks>
///     <para>
///         The constructor trims the text (unless <c>Trim: false</c>), tidies it as the record's own
///         <see cref="Normalize" /> says, puts it in capitals when it is declared <c>Upper: true</c> (in small letters
///         for <c>Lower: true</c>), and checks it — filled, then the lengths and the pattern — throwing a <see cref="UnprocessableContent" /> when a rule refuses it. The generated
///         half adds <c>DriverName.Create(value, field)</c>, which shows a refusal under the field, <c>TryCreate</c>
///         and <c>CreateOptional</c>; a form over a generated model asks the same rules, and the column is
///         given <c>MaxLength</c> as its length. A longer text is not cut in its field: it stays as it was typed or pasted, with the message
///         under it, until it fits. Write <c>.MaxLength(n)</c> on the input where the browser is to stop.
///     </para>
///     <para>
///         <see cref="Value" /> is get-only, so <c>name with { Value = … }</c> does not compile. Two values are equal
///         when they are of the same type and hold the same text.
///     </para>
/// </remarks>
public abstract record Text : Value
{
    // Declared patterns are compile-time constants, so this holds one Regex per pattern an app declares.
    private static readonly ConcurrentDictionary<string, Regex> Patterns = new(StringComparer.Ordinal);

    /// <summary>Keeps <paramref name="Value" /> once the rules the other arguments declare accept it.</summary>
    /// <param name="Value">The text as given; the derived record's own positional parameter.</param>
    /// <param name="MaxLength">The most characters it may hold, and the column's length; 0 for no limit.</param>
    /// <param name="MinLength">The fewest characters it must hold; 0 for none beyond being filled.</param>
    /// <param name="Pattern">A regular expression the text must match — anchor it (<c>^…$</c>) to cover the whole text — or null.</param>
    /// <param name="Message">
    ///     What a text that breaks a rule declared here — too short, too long, not matching <paramref name="Pattern" /> —
    ///     is told, said once however many it breaks; or null for the framework's words for each. A text left blank is
    ///     still told it is required.
    /// </param>
    /// <param name="Trim">Whether surrounding blanks are cut off before the text is checked and kept.</param>
    /// <param name="Upper">
    ///     Whether the text is kept in capitals — <c>"wvwzzz1jzxw000001"</c> becomes <c>"WVWZZZ1JZXW000001"</c>, and
    ///     <c>"ő"</c> <c>"Ő"</c> — after it is trimmed and before it is checked, so the lengths and the pattern see it
    ///     as it is kept. Culture-invariant: the same text is kept on every machine.
    /// </param>
    /// <param name="Lower">
    ///     Whether the text is kept in small letters — <c>"Ada@Example.COM"</c> becomes <c>"ada@example.com"</c> — at the
    ///     same step as <paramref name="Upper" />, culture-invariant. A text is kept in capitals or in small letters, never both.
    /// </param>
    /// <param name="Required">
    ///     Whether the text must be filled. With <c>false</c> an empty text (or only blanks) is a value of its own,
    ///     kept as <c>""</c> and asked only its own <c>Rules()</c>; the lengths and the pattern are checked for a filled one.
    /// </param>
    /// <exception cref="ArgumentOutOfRangeException">A length is negative, the fewest exceed the most, or it is declared both <c>Upper</c> and <c>Lower</c>.</exception>
    /// <exception cref="UnprocessableContent">A rule refuses the text.</exception>
#pragma warning disable IDE1006 // PascalCase on purpose: the declaration reads `Text(Value, MaxLength: 1000)`, like an attribute's named argument
    protected Text(
        string Value, int MaxLength = 0, int MinLength = 0, string? Pattern = null, string? Message = null, bool Trim = true, bool Upper = false,
        bool Lower = false, bool Required = true)
#pragma warning restore IDE1006
        : this(Value, new TextDeclared(MaxLength, MinLength, Pattern, Message, Trim, Upper, Lower, Required))
    {
    }

    // What the bases of one kind of text (Email, Phone, Url, Password, Multiline, TaxNumber, Iban) hand on: Text's rules and the kind,
    // which adds its own format check and tells a bound input what it is typed into.
    private protected Text(string value, TextDeclared declared)
        : base(checkNow: false)
    {
        if (declared.MaxLength < 0 || declared.MinLength < 0 || (declared.MaxLength > 0 && declared.MinLength > declared.MaxLength))
        {
            throw new ArgumentOutOfRangeException(
                nameof(declared), declared, "A length is never negative, and the fewest characters never exceed the most.");
        }

        if (declared is { Upper: true, Lower: true })
        {
            throw new ArgumentOutOfRangeException(
                nameof(declared), declared, "A text is kept in capitals or in small letters, not both: declare Upper: true or Lower: true.");
        }

        if (DeclaredRules.IsReading)
        {
            DeclaredRules.Note(new TextRules(declared.MaxLength, declared.MinLength, declared.Pattern, declared.Required, declared.Kind));
        }

        if (RowLoading.IsOn)
        {
            Value = value ?? "";
            return;
        }

        if (declared.Kind == TextKind.TaxNumber && !TaxNumberForms.IsMember(declared.Region))
        {
            throw new ArgumentOutOfRangeException(
                nameof(declared), declared.Region,
                "A tax number's Region is an EU-27 member state's ISO 3166-1 code (\"HU\", \"AT\", \"GR\") or \"XI\" (Northern Ireland). " +
                "Declared with none, it is the country " +
                "of the app's first language in Rask:Cultures (\"hu-HU\" is HU): declare TaxNumber(Value, Region: \"HU\"), or name the app's language.");
        }

        if (declared.Kind == TextKind.Iban && declared.Region is { Length: > 0 } region && !Country.TryOf(region, out _))
        {
            throw new ArgumentOutOfRangeException(
                nameof(declared), region, "An IBAN's Region is an ISO 3166-1 country code (\"HU\", \"DE\"): declare Iban(Value, Region: \"HU\").");
        }

        Value = Kept(value ?? "", declared);
        if (string.IsNullOrWhiteSpace(Value))
        {
            if (!declared.Required)
            {
                Value = "";
            }

            Check(declared.Required ? [Say(ValueProblemKind.Required)] : null);
            return;
        }

        Check(Problems(Value, declared));
    }

    /// <summary>The text it holds.</summary>
    public string Value { get; }

    /// <summary>
    ///     Whether the text holds <paramref name="value" />, compared character by character — and in a query the column's
    ///     <c>LIKE</c>, by its collation: <c>Driver.Where(d =&gt; d.Name.Contains(typed))</c>, no <c>.Value</c> written.
    /// </summary>
    /// <param name="value">The text looked for.</param>
    /// <returns>Whether it is in the text.</returns>
    public bool Contains(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Value.Contains(value, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Whether the text starts with <paramref name="value" />, compared character by character — and in a query the
    ///     column's <c>LIKE 'value%'</c>: <c>Driver.Where(d =&gt; d.Name.StartsWith(typed))</c>.
    /// </summary>
    /// <param name="value">The start looked for.</param>
    /// <returns>Whether the text starts with it.</returns>
    public bool StartsWith(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Value.StartsWith(value, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Whether the text ends with <paramref name="value" />, compared character by character — and in a query the
    ///     column's <c>LIKE '%value'</c>: <c>Driver.Where(d =&gt; d.Name.EndsWith(typed))</c>.
    /// </summary>
    /// <param name="value">The end looked for.</param>
    /// <returns>Whether the text ends with it.</returns>
    public bool EndsWith(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return Value.EndsWith(value, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Tidies the text before it is kept: what a record overrides to strip the marks a source puts around it —
    ///     <c>protected override string Normalize(string text) =&gt; text.Replace("=", "").Replace("'", "");</c> — so
    ///     <c>Create</c>, <c>TryCreate</c>, <c>CreateOptional</c>, a bound field and a JSON read all keep the same text.
    /// </summary>
    /// <remarks>
    ///     Run as the value is made: after the trim, before <c>Upper</c> or <c>Lower</c>, the lengths and the pattern, so
    ///     those see the tidied text; a text it leaves blank is a blank one (<c>CreateOptional</c> answers null). A stored
    ///     value is loaded as it was stored, never tidied again. It is called from the constructor, so it reads only
    ///     <paramref name="text" />, never a member of the record.
    /// </remarks>
    /// <param name="text">The text as given, trimmed unless the record is declared <c>Trim: false</c>.</param>
    /// <returns>The text to keep; by default <paramref name="text" /> itself.</returns>
    protected virtual string Normalize(string text) => text;

    /// <summary>What it converts as: its text as <see cref="ToString" /> writes it — a password's masked.</summary>
    private protected sealed override IConvertible Held => Shown();

    /// <summary>The text it holds — a <see cref="Password" />'s masked, so a log line or an interpolation never shows it.</summary>
    /// <returns><see cref="Value" />, or <c>"••••"</c> for a password.</returns>
    public sealed override string ToString() => Shown();

    // What ToString says: the text, or the mask a password puts over it.
    private protected virtual string Shown() => Value;

    // Trimmed, tidied by the record's own Normalize, put in capitals or small letters, then compacted as its kind keeps
    // it (a tax number, an IBAN): the text as it is kept.
    private string Kept(string given, TextDeclared declared)
    {
        var tidied = Normalize(declared.Trim ? given.Trim() : given) ?? "";
        if (declared.Upper)
        {
            tidied = tidied.ToUpperInvariant();
        }
        else if (declared.Lower)
        {
            tidied = tidied.ToLowerInvariant();
        }

        return TextFormats.Kept(declared, tidied);
    }

    private static List<Problem>? Problems(string text, TextDeclared declared)
    {
        List<Problem>? problems = null;

        if (text.Length < declared.MinLength)
        {
            (problems ??= []).Add(Say(ValueProblemKind.TooShort, declared.MinLength, declared.Message));
        }

        if (declared.MaxLength > 0 && text.Length > declared.MaxLength)
        {
            (problems ??= []).Add(Say(ValueProblemKind.TooLong, declared.MaxLength, declared.Message));
        }

        if (declared.Pattern is { } pattern && !Matches(pattern, text))
        {
            (problems ??= []).Add(Say(ValueProblemKind.Pattern, null, declared.Message));
        }

        if (TextFormats.Refusal(declared, text) is { } format)
        {
            (problems ??= []).Add(Say(format.Kind, format.Limit, declared.Message));
        }

        return ValueWords.Once(problems, declared.Message);
    }

    private static Problem Say(ValueProblemKind kind, object? limit = null, string? message = null) =>
        Problem.Whole(ValueWords.Say(new ValueProblem(kind, limit, message)));

    private static bool Matches(string pattern, string text) =>
        Patterns.GetOrAdd(pattern, static p => new Regex(p, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
            .IsMatch(text);
}
