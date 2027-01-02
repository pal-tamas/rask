using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     A currency, by its ISO 4217 code — the current ones and the historical (<c>HRK</c>, <c>BYR</c>):
///     <c>Currency.HUF</c>, <c>Currency.EUR</c>, or <c>Currency.Of("EUR")</c> for a code read from a file.
/// </summary>
/// <remarks>
///     <para>
///         Every currency is one of the generated members, so a code is checked as it is named: a typo
///         (<c>Currency.HFU</c>) does not compile, and <see cref="Of" /> refuses a code ISO 4217 does not have with
///         <see cref="InvalidCurrency" />. Stored as its code, a <c>char(3)</c> column.
///     </para>
///     <para>
///         <see cref="MinorUnit" /> is ISO 4217's: the places money of it is reckoned and rounded in (HUF 2, JPY 0).
///         What a person reads is written to the places CLDR writes it in (HUF 0: <c>44 514 Ft</c>), in the sign and name
///         of the visitor's language (<see cref="Symbol" />, <see cref="DisplayName" />). Both come from Unicode CLDR and
///         the ISO list, followed daily (<c>scripts/upstream/cldr-money.py</c>).
///     </para>
/// </remarks>
[System.Text.Json.Serialization.JsonConverter(typeof(CurrencyJson))]
public sealed partial record Currency : IParsable<Currency>
{
    // Kept beside the code, never stored: the code is the one value a column holds.
    private readonly int _minorUnit;
    private readonly int _places;

    private Currency(string code, int minorUnit, int places)
    {
        Code = code;
        _minorUnit = minorUnit;
        _places = places;
    }

    // The currency a stored column names: one of the generated members, or a refusal.
    private Currency(string code)
        : this(Of(code))
    {
    }

    /// <summary>The ISO 4217 code: <c>"HUF"</c>.</summary>
    public string Code { get; }

    /// <summary>ISO 4217's minor unit: how many places money of it is reckoned and rounded in — HUF 2, EUR 2, JPY 0.</summary>
    public int MinorUnit => _minorUnit;

    /// <summary>How many places an amount of it is written to, as CLDR writes it: HUF 0, CZK 0, EUR 2.</summary>
    internal int WrittenPlaces => _places;

    /// <summary>Every currency ISO 4217 names, the historical ones too — what <c>Intl.supportedValuesOf("currency")</c> lists.</summary>
    public static IEnumerable<Currency> SupportedValues => ByCode.Values;

    /// <summary>The currency of <paramref name="code" />, in any letter case.</summary>
    /// <param name="code">The ISO 4217 code: <c>"EUR"</c>, <c>"huf"</c>.</param>
    /// <returns>The currency.</returns>
    /// <exception cref="InvalidCurrency">ISO 4217 has no such code.</exception>
    public static Currency Of(string code) =>
        TryOf(code, out var currency) ? currency : throw new InvalidCurrency(code);

    /// <summary>The currency of <paramref name="code" />, or false when ISO 4217 has no such code.</summary>
    /// <param name="code">The ISO 4217 code, in any letter case, surrounding spaces ignored.</param>
    /// <param name="currency">The currency, when there is one.</param>
    /// <returns>Whether there is one.</returns>
    public static bool TryOf([NotNullWhen(true)] string? code, [NotNullWhen(true)] out Currency? currency)
    {
        currency = null;
        return code is not null && ByCode.TryGetValue(code.Trim(), out currency);
    }

    /// <inheritdoc cref="Of" />
    public static Currency Parse(string s, IFormatProvider? provider) => Of(s);

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Currency result) =>
        TryOf(s, out result);

    /// <summary>
    ///     Its name in <paramref name="culture" />'s language — <c>magyar forint</c> in Hungarian, <c>Hungarian Forint</c>
    ///     in English — as <c>Intl.DisplayNames</c> with <c>type: "currency"</c> names it; the code where the app ships no
    ///     CLDR data for that language.
    /// </summary>
    /// <param name="culture">The language; the visitor's (<see cref="RaskCulture.Current" />) when none is given.</param>
    /// <returns>The name.</returns>
    public string DisplayName(CultureInfo? culture = null) =>
        CldrData.For(culture ?? RaskCulture.Current).Currency(Code)?.Name ?? Code;

    /// <summary>
    ///     The sign <paramref name="culture" />'s language writes it with — its narrow one where it has one, as
    ///     <c>Intl.NumberFormat</c>'s <c>currencyDisplay: "narrowSymbol"</c>: <c>€</c> and <c>Ft</c> in Hungarian; the code
    ///     where the app ships no CLDR data for that language.
    /// </summary>
    /// <param name="culture">The language; the visitor's (<see cref="RaskCulture.Current" />) when none is given.</param>
    /// <returns>The sign.</returns>
    public string Symbol(CultureInfo? culture = null) =>
        CldrData.For(culture ?? RaskCulture.Current).Currency(Code)?.Symbol ?? Code;

    /// <summary>Two currencies are one when their codes are.</summary>
    /// <param name="other">The other currency.</param>
    /// <returns>Whether they are the same currency.</returns>
    public bool Equals(Currency? other) => other is not null && string.Equals(Code, other.Code, StringComparison.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Code);

    /// <summary>The ISO 4217 code: <c>HUF</c>.</summary>
    /// <returns>The code.</returns>
    public override string ToString() => Code;
}
