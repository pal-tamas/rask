using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Rask.Core.Globalization;

/// <summary>
///     What CLDR says in one language, from the data the app embeds: the names and signs of currencies and countries (for
///     <see cref="Values.Currency" />, <see cref="Values.Country" /> and <see cref="Values.Money" />), and the words a
///     language writes around values — lists, relative times, compact numbers, date intervals, unit names, language names,
///     quotation marks.
/// </summary>
/// <remarks>
///     <para>
///         The data is the app's own: <c>Rask.Core.targets</c> embeds <c>build/cldr/&lt;language&gt;.json</c> (money) and
///         <c>build/cldr/&lt;language&gt;.text.json</c> (text) for every language <c>Rask:Cultures</c> names (or
///         <c>RaskCldrLanguages</c> lists) into the app's assembly, under <c>Rask.Cldr.&lt;language&gt;[.text].json</c> — so a
///         server and its browser half carry the same release and write the same text, and a browser app downloads only
///         its own languages. It is looked for in every loaded assembly, the entry one first.
///     </para>
///     <para>
///         A file holds the language's locales, a regional one only where it differs from its parent: a lookup takes the
///         first locale up the parent chain (<c>hu-HU</c>, <c>hu</c>) that has the key. A language the app ships none for
///         has no data: the callers write the code instead.
///     </para>
///     <para>
///         The supplemental data (week, territories, likely subtags, measurement, currency fractions, transliteration) is not
///         per language: it is the <c>Cldr*.g.cs</c> classes beside this one, which the linker drops where unused.
///     </para>
/// </remarks>
internal sealed class CldrData
{
    // The manifest resource Rask.Core.targets embeds a language's data under: Rask.Cldr.hu.json, Rask.Cldr.hu.text.json.
    private const string ResourcePrefix = "Rask.Cldr.";

    private static readonly CldrData None = new(null, [], null, []);

    private static readonly ConcurrentDictionary<string, CldrData> ByCulture = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, Money?> MoneyByLanguage = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, Text?> TextByLanguage = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>The data of <paramref name="culture" />'s language and region; none where the app ships none for it.</summary>
    internal static CldrData For(CultureInfo culture) =>
        culture.Name.Length == 0 ? None : ByCulture.GetOrAdd(culture.Name, Resolve);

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
            return None;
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
        var entry = Assembly.GetEntryAssembly();
        var holder = entry?.GetManifestResourceInfo(name) is not null
            ? entry
            : AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.GetManifestResourceInfo(name) is not null);
        return holder?.GetManifestResourceStream(name);
    }

    private static Money? LoadMoney(string language)
    {
        using var stream = Open(language, ".json");
        return stream is null ? null : ReadMoney(stream);
    }

    private static Text? LoadText(string language)
    {
        using var stream = Open(language, ".text.json");
        return stream is null ? null : ReadText(stream);
    }

    private static Money ReadMoney(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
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

    private static Text ReadText(Stream stream)
    {
        // The document is kept: the locales' bodies are views into it, and the language's data lives as long as the app.
        var document = JsonDocument.Parse(stream);
        var locales = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var parents = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var locale in document.RootElement.GetProperty("locales").EnumerateObject())
        {
            locales[locale.Name] = locale.Value;
            parents[locale.Name] = locale.Value.TryGetProperty("parent", out var parent) ? parent.GetString() : null;
        }

        return new Text(document, locales, parents);
    }

    private sealed record Money(Dictionary<string, MoneyLocale> Locales, Dictionary<string, string?> Parents);

    private sealed record Text(JsonDocument Document, Dictionary<string, JsonElement> Locales, Dictionary<string, string?> Parents);

    private sealed record MoneyLocale(
        Dictionary<string, (string Name, string Symbol)>? Currencies,
        Dictionary<string, string>? Countries);
}
