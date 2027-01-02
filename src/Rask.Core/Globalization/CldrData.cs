using System.Collections.Concurrent;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Rask.Values;

namespace Rask.Core.Globalization;

/// <summary>
///     What CLDR says in one language, from the data the app embeds: the names and signs of currencies and countries (for
///     <see cref="Values.Currency" />, <see cref="Values.Country" /> and <see cref="Values.Money" />), and the words a
///     language writes around values — lists, relative times, compact numbers, date intervals, unit names, language names,
///     quotation marks.
/// </summary>
/// <remarks>
///     <para>
///         The data is the app's own, carried two ways. <c>Rask.Core.targets</c> embeds <c>build/cldr/&lt;language&gt;.json</c>
///         (money) and <c>build/cldr/&lt;language&gt;.text.json</c> (text) for every language <c>Rask:Cultures</c> names (or
///         <c>RaskCldrLanguages</c> lists) into the app's assembly, under <c>Rask.Cldr.&lt;language&gt;[.text].json</c>, looked
///         for in every loaded assembly, the entry one first. And the Rask source generator embeds the same files of every
///         language an assembly names in code (<c>Culture.Hu</c>), and of English where an app names none, registering them
///         here (<see cref="Register" />) as the assembly loads. A server and its browser half carry the same release and
///         write the same text, and a browser app downloads only its own languages.
///     </para>
///     <para>
///         A file holds the language's locales, a regional one only where it differs from its parent: a lookup takes the
///         first locale up the parent chain (<c>hu-HU</c>, <c>hu</c>) that has the key. A language the app carries none for
///         is a mistake the app's start already refuses (<see cref="RefuseUncarried" />): asked for anyway, <see cref="For" />
///         throws rather than let a page write bare codes.
///     </para>
///     <para>
///         The supplemental data (week, territories, likely subtags, measurement, currency fractions, transliteration) is not
///         per language: it is the <c>Cldr*.g.cs</c> classes beside this one, which the linker drops where unused.
///     </para>
///     <para>Public only so generated code can register its data; an application does not call it.</para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class CldrData
{
    // The manifest resource Rask.Core.targets embeds a language's data under: Rask.Cldr.hu.json, Rask.Cldr.hu.text.json.
    private const string ResourcePrefix = "Rask.Cldr.";

    private static readonly CldrData None = new(null, [], null, []);

    private static readonly ConcurrentDictionary<string, CldrData> ByCulture = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, Money?> MoneyByLanguage = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, Text?> TextByLanguage = new(StringComparer.OrdinalIgnoreCase);

    // What the source generator embedded, by language: the money file's bytes and the text file's.
    private static readonly ConcurrentDictionary<string, (Func<ReadOnlySpan<byte>> Money, Func<ReadOnlySpan<byte>> Text)> Registered =
        new(StringComparer.OrdinalIgnoreCase);

    private readonly Money? _money;

    // The locales to look in, nearest first, in each file.
    private readonly string[] _moneyChain;

    private readonly Text? _text;

    private readonly string[] _textChain;

    private CldrData(Money? money, string[] moneyChain, Text? text, string[] textChain)
    {
        _money = money;
        _moneyChain = moneyChain;
        _text = text;
        _textChain = textChain;
    }

    /// <summary>
    ///     Registers the CLDR data an assembly carries for <paramref name="language" /> — what the Rask source generator
    ///     embedded for a <c>Culture.Hu</c> the assembly names. The first registration of a language is the one read; another
    ///     assembly's of the same language is the same release's, and is passed over.
    /// </summary>
    /// <param name="language">The language: <c>"hu"</c>.</param>
    /// <param name="money">The bytes of <c>build/cldr/&lt;language&gt;.json</c>.</param>
    /// <param name="text">The bytes of <c>build/cldr/&lt;language&gt;.text.json</c>.</param>
    public static void Register(string language, Func<ReadOnlySpan<byte>> money, Func<ReadOnlySpan<byte>> text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(language);
        ArgumentNullException.ThrowIfNull(money);
        ArgumentNullException.ThrowIfNull(text);
        _ = Registered.TryAdd(language, (money, text));
    }

    /// <summary>Whether the app carries CLDR data for <paramref name="language" />, embedded either way.</summary>
    internal static bool Carries(string language) =>
        Registered.ContainsKey(language) || Holder(ResourcePrefix + language.ToLowerInvariant() + ".json") is not null
        || Holder(ResourcePrefix + language.ToLowerInvariant() + ".text.json") is not null;

    /// <summary>
    ///     Refuses, as the app starts, a culture it supports whose language it carries no CLDR data for — which would write
    ///     its country and currency names, lists and relative times as bare codes.
    /// </summary>
    /// <param name="options">The app's languages.</param>
    /// <exception cref="InvalidOperationException">A supported culture's language has no data.</exception>
    internal static void RefuseUncarried(RaskCultureOptions options)
    {
        List<Culture> named = [.. options.SupportedCultures, .. options.SupportedUICultures ?? []];
        if (options.DefaultCulture is { } chosen)
        {
            named.Add(chosen);
        }

        if (named.Find(static c => !Carries(c.Language)) is { } bare)
        {
            throw new InvalidOperationException(Uncarried(bare.Tag));
        }
    }

    /// <summary>The data of <paramref name="culture" />'s language and region; none for the invariant culture.</summary>
    /// <exception cref="InvalidOperationException">The app carries no CLDR data for the culture's language.</exception>
    internal static CldrData For(CultureInfo culture) =>
        culture.Name.Length == 0 ? None : ByCulture.GetOrAdd(culture.Name, Resolve);

    // What a language with no data is told, at start and on a read: where to name it so it is carried.
    private static string Uncarried(string tag)
    {
        var member = Culture.TryOf(tag, out var culture) ? $"Culture.{culture.MemberName}" : "a Culture member";
        return $"The app supports \"{tag}\", but carries no CLDR data for it — its country and currency names, lists and "
            + $"relative times would be bare codes. Name it in code ({member}), in Rask:Cultures, or in <RaskCldrLanguages>.";
    }

    /// <summary>A currency's name and sign, or null where this language names none.</summary>
    internal (string Name, string Symbol)? Currency(string code)
    {
        foreach (var locale in _moneyChain)
        {
            if (_money!.Locales[locale].Currencies?.TryGetValue(code, out var named) == true)
            {
                return named;
            }
        }

        return null;
    }

    /// <summary>A country's name, or null where this language names none.</summary>
    internal string? Country(string code)
    {
        foreach (var locale in _moneyChain)
        {
            if (_money!.Locales[locale].Countries?.TryGetValue(code, out var named) == true)
            {
                return named;
            }
        }

        return null;
    }

    /// <summary>
    ///     What the text data holds at <paramref name="path" /> (<c>"lists", "standard"</c>; <c>"relative", "day", "-1"</c>), from
    ///     the nearest locale that has it; null where this language ships none or none says it. The value is a string, a list
    ///     or a plural map (an object of counts, where a count left out reads as <c>other</c>), as the section documents it
    ///     in <c>scripts/upstream/cldr-text.py</c>.
    /// </summary>
    internal JsonElement? Find(params string[] path)
    {
        foreach (var locale in _textChain)
        {
            var at = _text!.Locales[locale];
            var found = true;
            foreach (var key in path)
            {
                if (at.ValueKind != JsonValueKind.Object || !at.TryGetProperty(key, out at))
                {
                    found = false;
                    break;
                }
            }

            if (found)
            {
                return at;
            }
        }

        return null;
    }

    private static CldrData Resolve(string culture)
    {
        var language = culture.Split('-')[0];
        var money = MoneyByLanguage.GetOrAdd(language, LoadMoney);
        var text = TextByLanguage.GetOrAdd(language, LoadText);
        if (money is null && text is null)
        {
            throw new InvalidOperationException(Uncarried(culture));
        }

        return new CldrData(
            money, money is null ? [] : ChainOf(culture, language, money.Parents),
            text, text is null ? [] : ChainOf(culture, language, text.Parents));
    }

    // The culture's own locale, or the nearest it falls back to by dropping its last part (hu-HU → hu), then its parents
    // in the file, the language itself last.
    private static string[] ChainOf(string culture, string language, Dictionary<string, string?> parents)
    {
        var at = culture;
        while (!parents.ContainsKey(at) && at.Contains('-', StringComparison.Ordinal))
        {
            at = at[..at.LastIndexOf('-')];
        }

        if (!parents.ContainsKey(at))
        {
            at = language;
        }

        var chain = new List<string>();
        for (string? step = at; step is not null && parents.TryGetValue(step, out var up) && !chain.Contains(step); step = up)
        {
            chain.Add(step);
        }

        return [.. chain];
    }

    private static Stream? Open(string language, string suffix)
    {
        var name = ResourcePrefix + language.ToLowerInvariant() + suffix;
        return Holder(name)?.GetManifestResourceStream(name);
    }

    // The assembly that embeds the resource: the entry one first, else any loaded one.
    private static Assembly? Holder(string name)
    {
        var entry = Assembly.GetEntryAssembly();
        return entry?.GetManifestResourceInfo(name) is not null
            ? entry
            : AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.GetManifestResourceInfo(name) is not null);
    }

    private static Money? LoadMoney(string language)
    {
        if (Registered.TryGetValue(language, out var embedded))
        {
            using var document = Parse(embedded.Money());
            return ReadMoney(document);
        }

        using var stream = Open(language, ".json");
        if (stream is null)
        {
            return null;
        }

        using var read = JsonDocument.Parse(stream);
        return ReadMoney(read);
    }

    private static Text? LoadText(string language)
    {
        // The document is kept: the locales' bodies are views into it, and the language's data lives as long as the app.
        if (Registered.TryGetValue(language, out var embedded))
        {
            var document = Parse(embedded.Text());
            var (locales, parents) = ReadText(document);
            return new Text(document, locales, parents);
        }

        using var stream = Open(language, ".text.json");
        if (stream is null)
        {
            return null;
        }

        var read = JsonDocument.Parse(stream);
        var (readLocales, readParents) = ReadText(read);
        return new Text(read, readLocales, readParents);
    }

    // The document of bytes the generator embedded: copied once into the document, which outlives the span.
    private static JsonDocument Parse(ReadOnlySpan<byte> json)
    {
        var reader = new Utf8JsonReader(json);
        return JsonDocument.ParseValue(ref reader);
    }

    private static Money ReadMoney(JsonDocument document)
    {
        var locales = new Dictionary<string, MoneyLocale>(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var locale in document.RootElement.GetProperty("locales").EnumerateObject())
        {
            var held = locale.Value;
            var parent = held.TryGetProperty("parent", out var up) ? up.GetString() : null;
            locales[locale.Name] = new MoneyLocale(
                held.TryGetProperty("currencies", out var currencies)
                    ? currencies.EnumerateObject().ToDictionary(
                        static c => c.Name, static c => (c.Value[0].GetString()!, c.Value[1].GetString()!), StringComparer.Ordinal)
                    : null,
                held.TryGetProperty("countries", out var countries)
                    ? countries.EnumerateObject().ToDictionary(static c => c.Name, static c => c.Value.GetString()!, StringComparer.Ordinal)
                    : null);
            parents[locale.Name] = parent;
        }

        return new Money(locales, parents);
    }

    private static (Dictionary<string, JsonElement> Locales, Dictionary<string, string?> Parents) ReadText(JsonDocument document)
    {
        var locales = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var locale in document.RootElement.GetProperty("locales").EnumerateObject())
        {
            locales[locale.Name] = locale.Value;
            parents[locale.Name] = locale.Value.TryGetProperty("parent", out var parent) ? parent.GetString() : null;
        }

        return (locales, parents);
    }

    private sealed record Money(Dictionary<string, MoneyLocale> Locales, Dictionary<string, string?> Parents);

    private sealed record Text(JsonDocument Document, Dictionary<string, JsonElement> Locales, Dictionary<string, string?> Parents);

    private sealed record MoneyLocale(
        Dictionary<string, (string Name, string Symbol)>? Currencies,
        Dictionary<string, string>? Countries);
}
