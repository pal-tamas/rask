using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;

namespace Rask.Data;

/// <summary>
///     How the app's database orders and compares text, read from the app's language alone — case aside, accents kept
///     apart, in the language's alphabet — and the name each database gives that comparison.
/// </summary>
/// <remarks>
///     <para>
///         <c>"hu"</c> is <c>Hungarian_100_CI_AS_SC</c> on SQL Server, the ICU locale <c>hu-u-ks-level2</c> on PostgreSQL
///         (Rask's <c>rask_text</c>), and <c>RASK_TEXT</c> registered on every SQLite connection; English is
///         <c>Latin1_General_100_CI_AS_SC</c>. A language SQL Server has no collation of is refused, so every database an
///         app may run on orders its text alike.
///     </para>
///     <para>
///         The one place that decides "the collation for this text": a later reader-language order asks it for another
///         culture rather than growing a second mapping.
///     </para>
/// </remarks>
internal sealed class TextCollation
{
    /// <summary>The model annotation that carries the app's language (a BCP&#160;47 tag) to the database's connections.</summary>
    internal const string Annotation = "Rask:TextCollation";

    private static readonly ConcurrentDictionary<string, TextCollation> Known = new(StringComparer.OrdinalIgnoreCase);

    // Each language's SQL Server collation designator — the order SQL Server's `_100_` collation of it puts text in.
    // Latin1_General is the order of every language that tailors nothing (English, German, Dutch, Italian, …).
    private static readonly FrozenDictionary<string, string> Designators = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ar"] = "Arabic",
        ["ca"] = "Latin1_General",
        ["cs"] = "Czech",
        ["da"] = "Danish_Greenlandic",
        ["de"] = "Latin1_General",
        ["el"] = "Greek",
        ["en"] = "Latin1_General",
        ["es"] = "Modern_Spanish",
        ["et"] = "Estonian",
        ["fi"] = "Finnish_Swedish",
        ["fr"] = "French",
        ["he"] = "Hebrew",
        ["hr"] = "Croatian",
        ["hu"] = "Hungarian",
        ["id"] = "Latin1_General",
        ["is"] = "Icelandic",
        ["it"] = "Latin1_General",
        ["kk"] = "Kazakh",
        ["ko"] = "Korean",
        ["lt"] = "Lithuanian",
        ["lv"] = "Latvian",
        ["ms"] = "Latin1_General",
        ["nb"] = "Norwegian",
        ["nl"] = "Latin1_General",
        ["pl"] = "Polish",
        ["pt"] = "Latin1_General",
        ["ro"] = "Romanian",
        ["ru"] = "Cyrillic_General",
        ["sk"] = "Slovak",
        ["sl"] = "Slovenian",
        ["sq"] = "Albanian",
        ["sv"] = "Finnish_Swedish",
        ["th"] = "Thai",
        ["tr"] = "Turkish",
        ["uk"] = "Ukrainian",
        ["vi"] = "Vietnamese",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    private TextCollation(CultureInfo culture, string designator)
    {
        Culture = culture;
        Designator = designator;
    }

    /// <summary>The language whose order it is.</summary>
    internal CultureInfo Culture { get; }

    /// <summary>SQL Server's designator of the language's order — <c>Hungarian</c>, <c>Latin1_General</c>.</summary>
    internal string Designator { get; }

    /// <summary>What the comparison ignores: case, kana and width — never accents.</summary>
    internal static CompareOptions Options => TextComparison.Options;

    /// <summary>The SQL Server collation that compares as this does: <c>Hungarian_100_CI_AS_SC</c>.</summary>
    internal string SqlServerName => Designator + "_100_CI_AS_SC";

    /// <summary>
    ///     The ICU locale of the nondeterministic collation PostgreSQL compares by — <c>hu-u-ks-level2</c>: ICU's level 2
    ///     tells the letters and their accents apart and nothing more, so case, kana and width are ignored.
    /// </summary>
    internal string IcuLocale => Culture.Name + "-u-ks-level2";

    /// <summary>
    ///     PostgreSQL's name for the language's own ICU collation, which <c>initdb</c> imports on every server built with
    ///     ICU (<c>hu-x-icu</c>) — what a plain <c>UseNpgsql</c> orders by.
    /// </summary>
    internal string IcuCollation => Culture.Name + "-x-icu";

    /// <summary>The comparison for the language <paramref name="culture" /> names, once per tag.</summary>
    /// <exception cref="InvalidOperationException">
    ///     The tag names no language, or one SQL Server has no collation of — so not every database could order the app's
    ///     text alike.
    /// </exception>
    internal static TextCollation For(string culture)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        return Known.GetOrAdd(culture.Trim(), Read);
    }

    /// <summary>
    ///     Whether the SQL Server collation <paramref name="sqlServerCollation" /> — a database's default — compares as
    ///     this does: the same language's order, case-insensitive and accent-sensitive, whatever its version.
    /// </summary>
    internal bool IsOrderedBy(string? sqlServerCollation)
    {
        if (string.IsNullOrWhiteSpace(sqlServerCollation))
        {
            return false;
        }

        var parts = sqlServerCollation.Split('_');
        var designator = new List<string>();
        var ignoresCase = false;
        var keepsAccents = false;
        foreach (var part in parts.Skip(string.Equals(parts[0], "SQL", StringComparison.OrdinalIgnoreCase) ? 1 : 0))
        {
            switch (part.ToUpperInvariant())
            {
                case "CI": ignoresCase = true; break;
                case "AS": keepsAccents = true; break;
                case "CS" or "AI" or "KS" or "WS" or "BIN" or "BIN2": return false;
                case "SC" or "UTF8" or "VSS" or "PREF": break;
                case var other when other.All(char.IsAsciiDigit) || IsCodePage(other): break;
                default: designator.Add(part); break;
            }
        }

        return ignoresCase && keepsAccents && string.Equals(string.Join('_', designator), Designator, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Compares two strings as the collation does.</summary>
    internal int Compare(string x, string y) => Culture.CompareInfo.Compare(x, y, Options);

    private static TextCollation Read(string tag)
    {
        if (Resolved(tag) is not { Name.Length: > 0 } culture || !Designators.TryGetValue(Language(culture), out var designator))
        {
            throw new InvalidOperationException(
                $"The app's language \"{tag}\" decides how its database orders and compares text, and Rask cannot order "
                + "text in it alike on SQL Server, PostgreSQL and SQLite. Make one of these languages the app's "
                + "(AddRask(culture: …), a RaskApp's c.Cultures, Rask:Cultures): "
                + string.Join(", ", Designators.Keys.Order(StringComparer.Ordinal)) + ".");
        }

        return new TextCollation(culture, designator);
    }

    private static CultureInfo? Resolved(string tag)
    {
        try
        {
            return CultureInfo.GetCultureInfo(tag);
        }
        catch (ArgumentException)
        {
            // CultureNotFoundException among them: a tag no runtime knows, or one malformed.
            return null;
        }
    }

    // The tag's language subtag rather than TwoLetterISOLanguageName: a runtime with no culture data (an English-only
    // browser app) answers every culture with the invariant culture's data, and so with its "iv".
    private static string Language(CultureInfo culture) => culture.Name.Split('-')[0];

    private static bool IsCodePage(string part) =>
        part.StartsWith("CP", StringComparison.Ordinal) && part.Length > 2 && part[2..].All(char.IsAsciiDigit);
}
