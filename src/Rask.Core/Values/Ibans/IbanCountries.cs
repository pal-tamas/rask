using System.Collections.Frozen;

namespace Rask.Values;

// The countries SWIFT's IBAN Registry names (IbanCountries.g.cs, by scripts/upstream/iban-registry.py), by prefix.
internal static partial class IbanCountries
{
    private static readonly FrozenDictionary<string, IbanCountry> ByCode =
        All.ToFrozenDictionary(static country => country.Code, StringComparer.Ordinal);

    /// <summary>Every country the registry names, by prefix.</summary>
    public static IReadOnlyCollection<IbanCountry> Every => All;

    /// <summary>The country of <paramref name="code" />, or null when the registry names no IBAN of it.</summary>
    public static IbanCountry? Of(string code) => ByCode.GetValueOrDefault(code);
}
