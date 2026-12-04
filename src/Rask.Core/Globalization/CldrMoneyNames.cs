using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Rask.Core.Globalization;

/// <summary>
///     The names and signs CLDR gives currencies and countries in one language, for <see cref="Values.Currency" />,
///     <see cref="Values.Country" /> and <see cref="Values.Money" />.
/// </summary>
/// <remarks>
///     <para>
///         The data is the app's own: <c>Rask.Core.targets</c> embeds <c>build/cldr/&lt;language&gt;.json</c> for every
///         language <c>Rask:Cultures</c> names (or <c>RaskCldrLanguages</c> lists) into the app's assembly, under
///         <c>Rask.Cldr.&lt;language&gt;.json</c> — so a server and its browser half carry the same release and write the
///         same text, and a browser app downloads only its own languages. It is looked for in every loaded assembly, the
///         entry one first.
///     </para>
///     <para>
///         A language the app ships none for has no names: the callers write the code instead.
///     </para>
/// </remarks>
internal sealed class CldrMoneyNames
{
    // The manifest resource Rask.Core.targets embeds a language's data under: Rask.Cldr.hu.json.
    private const string ResourcePrefix = "Rask.Cldr.";

    private static readonly CldrMoneyNames None = new(null, []);

    private static readonly ConcurrentDictionary<string, CldrMoneyNames> ByCulture = new(StringComparer.OrdinalIgnoreCase);

    private static readonly ConcurrentDictionary<string, Dictionary<string, Locale>?> ByLanguage = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, Locale>? _locales;

    // The locale the culture resolves to, then its parents in the file, the language itself last.
    private readonly string[] _chain;

    private CldrMoneyNames(Dictionary<string, Locale>? locales, string[] chain)
    {
        _locales = locales;
        _chain = chain;
    }

    /// <summary>The names of <paramref name="culture" />'s language and region; none where the app ships no data for it.</summary>
    internal static CldrMoneyNames For(CultureInfo culture) =>
        culture.Name.Length == 0 ? None : ByCulture.GetOrAdd(culture.Name, Resolve);

    /// <summary>A currency's name and sign, or null where this language names none.</summary>
    internal (string Name, string Symbol)? Currency(string code)
    {
        foreach (var locale in _chain)
        {
            if (_locales![locale].Currencies?.TryGetValue(code, out var named) == true)
            {
                return named;
            }
        }

        return null;
    }

    /// <summary>A country's name, or null where this language names none.</summary>
    internal string? Country(string code)
    {
        foreach (var locale in _chain)
        {
            if (_locales![locale].Countries?.TryGetValue(code, out var named) == true)
            {
                return named;
            }
        }

        return null;
    }

    private static CldrMoneyNames Resolve(string culture)
    {
        var language = culture.Split('-')[0];
        if (ByLanguage.GetOrAdd(language, Load) is not { } locales)
        {
            return None;
        }

        // The culture's own locale, or the nearest it falls back to by dropping its last part: hu-HU → hu.
        var at = culture;
        while (!locales.ContainsKey(at) && at.Contains('-', StringComparison.Ordinal))
        {
            at = at[..at.LastIndexOf('-')];
        }

        if (!locales.ContainsKey(at))
        {
            at = language;
        }

        var chain = new List<string>();
        for (string? step = at; step is not null && locales.TryGetValue(step, out var locale) && !chain.Contains(step); step = locale.Parent)
        {
            chain.Add(step);
        }

        return chain.Count == 0 ? None : new CldrMoneyNames(locales, [.. chain]);
    }

    private static Dictionary<string, Locale>? Load(string language)
    {
        var name = ResourcePrefix + language.ToLowerInvariant() + ".json";
        var entry = Assembly.GetEntryAssembly();
        var holder = entry?.GetManifestResourceInfo(name) is not null
            ? entry
            : AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => !a.IsDynamic && a.GetManifestResourceInfo(name) is not null);

        using var stream = holder?.GetManifestResourceStream(name);
        return stream is null ? null : Read(stream);
    }

    private static Dictionary<string, Locale> Read(Stream stream)
    {
        using var document = JsonDocument.Parse(stream);
        var locales = new Dictionary<string, Locale>(StringComparer.OrdinalIgnoreCase);
        foreach (var locale in document.RootElement.GetProperty("locales").EnumerateObject())
        {
            var held = locale.Value;
            locales[locale.Name] = new Locale(
                held.TryGetProperty("parent", out var parent) ? parent.GetString() : null,
                held.TryGetProperty("currencies", out var currencies)
                    ? currencies.EnumerateObject().ToDictionary(
                        static c => c.Name, static c => (c.Value[0].GetString()!, c.Value[1].GetString()!), StringComparer.Ordinal)
                    : null,
                held.TryGetProperty("countries", out var countries)
                    ? countries.EnumerateObject().ToDictionary(static c => c.Name, static c => c.Value.GetString()!, StringComparer.Ordinal)
                    : null);
        }

        return locales;
    }

    private sealed record Locale(
        string? Parent,
        Dictionary<string, (string Name, string Symbol)>? Currencies,
        Dictionary<string, string>? Countries);
}
