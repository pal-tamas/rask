using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Rask.Core.Globalization;

/// <summary>
///     What Rask itself writes on a page: "Next", "No results found", "This field is required." It is there in English and
///     Hungarian, and in any other language with a file of yours.
/// </summary>
/// <remarks>
///     <para>
///         Put <c>RaskStrings.de.json</c> into <c>Resources</c> with the names of the table below. Write the ones you want; the rest stays as
///         it is, and a name that does not exist does not compile. The same file changes a word in a language that is there.
///     </para>
///     <para>
///         <c>{0}</c> and <c>{1}</c> are the values, in any order. A value object's <c>Message:</c> and the text you give a component go
///         before all of this.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Adding a text of your own to that file. These names are Rask's; yours go into
///         <see href="https://rask.sh/docs/guides/translations/">a file of the app</see>.
///     </para>
/// </remarks>
/// <example>
///     <code lang="json">
/// {
///   "PaginationSummary": "{0}–{1} von {2} Ergebnissen",
///   "PaginationNext": "Weiter",
///   "ValidationRequired": "Bitte ausfüllen."
/// }
///     </code>
/// </example>
/// <page address="framework-strings" description="Translate or reword what Rask itself writes on a page, from pagers to validation messages, with one JSON file for each language and a checked list of names." title="The framework's own text" group="Languages" order="3" members="RaskString" search="Translate the built-in texts of a C# web app" />
public static class RaskStrings
{
    // The English of each text that carries values, parsed once. Indexed by key — up to the highest, since a key may
    // pin its value past a gap (several branches add keys at once) — and a benign race: two threads parsing the same
    // literal store equal results.
    private static readonly CompositeFormat?[] _english = new CompositeFormat?[(int)Enum.GetValues<RaskString>().Max() + 1];

    // A translation parsed once. Bounded by what the app's catalogs hold.
    private static readonly ConcurrentDictionary<string, CompositeFormat?> _translated = new(StringComparer.Ordinal);

    // Set from a generated [ModuleInitializer] when an app ships a RaskStrings catalog. Null otherwise.
    internal static IRaskStringSource? Source { get; private set; }

    // The translations libraries carry for the texts they render, asked after the app's own. Replaced
    // whole on each registration, so a reader never sees one half written.
    // Core's own Hungarian is the first of them (CoreHungarian).
    private static IRaskStringSource[] _libraries = [CoreHungarian.Instance];

    /// <summary>
    ///     Registers the app's translations for the framework's own text. Called by generated code.
    /// </summary>
    /// <remarks>The app's word is final: its translation of a key is used over any library's.</remarks>
    public static void UseSource(IRaskStringSource source) => Source = source;

    /// <summary>
    ///     Registers the translations a library ships for the framework texts it renders — the UI kit's
    ///     Hungarian. Called by generated code.
    /// </summary>
    /// <remarks>
    ///     A library's translation is used where the app has none for that key, and ahead of the English.
    ///     A library opts its <c>Resources/RaskStrings.{culture}.json</c> into this with
    ///     <c>&lt;RaskStringsLibrary&gt;true&lt;/RaskStringsLibrary&gt;</c>.
    /// </remarks>
    public static void UseLibrarySource(IRaskStringSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_translated)
        {
            if (Array.IndexOf(_libraries, source) < 0)
            {
                _libraries = [.. _libraries, source];
            }
        }
    }

    /// <summary>
    ///     The translated text for <paramref name="key" />, or <paramref name="fallback" /> — the
    ///     framework's English — when the app has no translation for it.
    /// </summary>
    /// <remarks>
    ///     Reading this consults the visitor's UI language through <see cref="RaskCulture.CurrentUI" />,
    ///     which also marks the calling component as culture-dependent so a language switch repaints it.
    /// </remarks>
    public static string Get(RaskString key, string fallback) => Translation(key) ?? fallback;

    /// <summary>
    ///     The text for <paramref name="key" /> with <paramref name="arg0" /> written into its <c>{0}</c>.
    /// </summary>
    /// <remarks>
    ///     <paramref name="fallback" /> is the framework's English and is itself such a text:
    ///     <c>RaskStrings.Get(RaskString.OtpCharacter, "Character {0} of {1}", cell, length)</c>. A translation that asks
    ///     for a value the text does not carry is passed over for the English, so this never throws.
    /// </remarks>
    public static string Get<T0>(RaskString key, string fallback, T0 arg0)
    {
        var (text, culture) = Template(key, fallback, 1);
        return string.Format(culture, text, arg0);
    }

    /// <summary>
    ///     The text for <paramref name="key" /> with two values written into its <c>{0}</c> and <c>{1}</c>.
    /// </summary>
    /// <inheritdoc cref="Get{T0}(RaskString, string, T0)" path="/remarks" />
    public static string Get<T0, T1>(RaskString key, string fallback, T0 arg0, T1 arg1)
    {
        var (text, culture) = Template(key, fallback, 2);
        return string.Format(culture, text, arg0, arg1);
    }

    /// <summary>
    ///     The text for <paramref name="key" /> with three values written into its <c>{0}</c>, <c>{1}</c>
    ///     and <c>{2}</c>.
    /// </summary>
    /// <inheritdoc cref="Get{T0}(RaskString, string, T0)" path="/remarks" />
    public static string Get<T0, T1, T2>(RaskString key, string fallback, T0 arg0, T1 arg1, T2 arg2)
    {
        var (text, culture) = Template(key, fallback, 3);
        return string.Format(culture, text, arg0, arg1, arg2);
    }

    /// <summary>
    ///     The text for <paramref name="key" /> in the app's own language (<see cref="RaskCulture.App" />), whoever reads
    ///     it — for a sentence made of the model's names (<c>[DisplayName("Cég")]</c>), which are written in that one
    ///     language: "A cég nem törölhető…" whole, never "The cég cannot be deleted…". An app that names no language
    ///     leaves it to the visitor's, as <see cref="Get(RaskString, string)" /> does.
    /// </summary>
    internal static string InAppLanguage(RaskString key, string fallback) =>
        AppTranslation(key) ?? fallback;

    /// <inheritdoc cref="InAppLanguage(RaskString, string)" />
    internal static string InAppLanguage<T0>(RaskString key, string fallback, T0 arg0)
    {
        var (text, culture) = Template(key, fallback, 1, AppTranslation(key));
        return string.Format(culture, text, arg0);
    }

    /// <inheritdoc cref="InAppLanguage(RaskString, string)" />
    internal static string InAppLanguage<T0, T1>(RaskString key, string fallback, T0 arg0, T1 arg1)
    {
        var (text, culture) = Template(key, fallback, 2, AppTranslation(key));
        return string.Format(culture, text, arg0, arg1);
    }

    // The app's language when it named one — then a library speaks it too, the language being the app's word and not
    // the machine's — else the visitor's.
    private static string? AppTranslation(RaskString key) =>
        global::Rask.AppLanguage.Named(Ambient.Services) is { } language ? Translation(key, culture: null, language) : Translation(key);

    /// <summary>Test-only: forgets every registered source, but Core's own Hungarian, which ships with the framework.</summary>
    internal static void ResetForTests()
    {
        Source = null;
        _libraries = [CoreHungarian.Instance];
    }

    // The app's translation, else the first library's, else nothing, in culture's language — the visitor's when
    // that is null. An app with no catalog and no languages of its own — the common case — pays three reads here
    // and never asks for the culture.
    internal static string? Translation(RaskString key, CultureInfo? culture = null) => Translation(key, culture, tag: null);

    // The same in the language `tag` names, when given: one the app named itself, which is never the machine's.
    private static string? Translation(RaskString key, CultureInfo? culture, string? tag)
    {
        // No culture service lists a language a visitor may choose, so the active culture is the app's (RaskCulture.App):
        // Hungarian when that is hu, the default text otherwise — never the machine's.
        // With languages configured, the culture in effect decides as before: a render's, a handler's, a job's app scope.
        if (tag is null && culture is null && !RaskCulture.IsEnabled && global::Rask.AppLanguage.Named(Ambient.Services) is { } appLanguage)
        {
            tag = appLanguage;
        }

        var named = tag is not null;
        var app = Source;

        // A library speaks only the languages the app says it ships: without that list the language is
        // the machine's, and an English app would turn Hungarian on a Hungarian server. A language the app
        // named itself (`named`) is never the machine's.
        var libraries = RaskCulture.IsEnabled || named ? _libraries : [];
        if (app is null && libraries.Length == 0)
        {
            return null;
        }

        var language = tag ?? (culture ?? RaskCulture.CurrentUI).Name;
        if (app?.Get(key, language) is { } own)
        {
            return own;
        }

        foreach (var library in libraries)
        {
            if (library.Get(key, language) is { } text)
            {
                return text;
            }
        }

        return null;
    }

    // The text to write the values into, and the culture to write them in.
    private static (CompositeFormat Text, IFormatProvider? Culture) Template(RaskString key, string fallback, int values) =>
        Template(key, fallback, values, Translation(key));

    // The same over a translation already looked up.
    private static (CompositeFormat Text, IFormatProvider? Culture) Template(RaskString key, string fallback, int values, string? found)
    {
        if (found is { } translation
            && _translated.GetOrAdd(translation, Parse) is { } translated
            && translated.MinimumArgumentCount <= values)
        {
            return (translated, RaskCulture.Current);
        }

        // The English writes its values the way the kit always has: culture-neutral.
        return (_english[(int)key] ??= CompositeFormat.Parse(fallback), CultureInfo.InvariantCulture);
    }

    // Once per translation, so a hand-written source's stray brace costs one exception and not one a render.
    private static CompositeFormat? Parse(string text)
    {
        try
        {
            return CompositeFormat.Parse(text);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
