using System.Collections.Frozen;

namespace Rask.Values;

// The countries SWIFT's IBAN Registry names (IbanCountries.g.cs, by scripts/upstream/iban-registry.py), by prefix.
internal static partial class IbanCountries
{
    // Built on first use: a field initializer here could run before the generated half's All is set, since the order
    // of static initializers across a partial class's files is not defined.
    private static FrozenDictionary<string, IbanCountry>? s_byCode;

    private static FrozenDictionary<string, IbanCountry> ByCode =>
        s_byCode ??= All.ToFrozenDictionary(static country => country.Code, StringComparer.Ordinal);

    /// <summary>Every country the registry names, by prefix.</summary>
    public static IReadOnlyCollection<IbanCountry> Every => All;

    /// <summary>The country of <paramref name="code" />, or null when the registry names no IBAN of it.</summary>
    public static IbanCountry? Of(string code) => ByCode.GetValueOrDefault(code);
}
