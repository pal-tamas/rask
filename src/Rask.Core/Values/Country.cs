using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     A country, by its ISO 3166-1 alpha-2 code: <c>Country.HU</c>, <c>Country.AT</c>, or <c>Country.Of("AT")</c> for
///     a code read from a file; and <c>Country.XI</c>, Northern Ireland as the EU VAT area names it (VIES, OSS).
/// </summary>
/// <remarks>
///     Every country is one of the generated members, so a code is checked as it is named, and <see cref="Of" /> refuses
///     a code it does not have with <see cref="InvalidCountry" />. Stored as its code, a <c>char(2)</c> column. Its name in
///     the visitor's language (<see cref="DisplayName" />) and the currency it paid in on a day (<see cref="CurrencyOn" />)
///     come from Unicode CLDR, followed daily (<c>scripts/upstream/cldr-money.py</c>). <c>XI</c> is a user-assigned code
///     neither ISO 3166-1 nor CLDR has: the follower writes it in from <c>scripts/upstream/cldr-money.supplement.json</c>,
///     with the names that file gives it and the currencies of <c>GB</c>, which stays as CLDR names it.
/// </remarks>
[System.Text.Json.Serialization.JsonConverter(typeof(CountryJson))]
public sealed partial record Country : IParsable<Country>
{
    // The currencies it has paid in, the newest first, each from its first day to its last (none: still), as the table writes them: HRK19940530-20230114.
    private readonly string _paid;

    private Country(string code, string paid)
    {
        Code = code;
        _paid = paid;
    }

    // The country a stored column names: one of the generated members, or a refusal.
    private Country(string code)
        : this(Of(code))
    {
    }

    /// <summary>The ISO 3166-1 alpha-2 code: <c>"HU"</c>; <c>"XI"</c> for Northern Ireland in the EU VAT area.</summary>
    public string Code { get; }

    /// <summary>
    ///     The prefix VIES and an invoice write before its VAT number: its code, but <c>"EL"</c> for Greece (<see cref="GR" />);
    ///     <c>"XI"</c> for Northern Ireland.
    /// </summary>
    public string VatPrefix => Code is "GR" ? "EL" : Code;

    /// <summary>Every country CLDR names.</summary>
    public static IEnumerable<Country> SupportedValues => ByCode.Values;

    /// <summary>The country of <paramref name="code" />, in any letter case.</summary>
    /// <param name="code">The ISO 3166-1 alpha-2 code: <c>"AT"</c>, <c>"hu"</c>.</param>
    /// <returns>The country.</returns>
    /// <exception cref="InvalidCountry">There is no such code.</exception>
    public static Country Of(string code) =>
        TryOf(code, out var country) ? country : throw new InvalidCountry(code);

    /// <summary>The country of <paramref name="code" />, or false when there is no such code.</summary>
    /// <param name="code">The ISO 3166-1 alpha-2 code, in any letter case, surrounding spaces ignored.</param>
    /// <param name="country">The country, when there is one.</param>
    /// <returns>Whether there is one.</returns>
    public static bool TryOf([NotNullWhen(true)] string? code, [NotNullWhen(true)] out Country? country)
    {
        country = null;
        return code is not null && ByCode.TryGetValue(code.Trim(), out country);
    }

    /// <summary>
    ///     The country a VAT number's prefix names, in any letter case: <c>"EL"</c> is <see cref="GR" /> (VIES writes Greece
    ///     so), and an ISO code — <c>"GR"</c>, <c>"hu"</c>, <c>"XI"</c> — is its own country.
    /// </summary>
    /// <param name="prefix">The prefix: <c>"EL"</c>, <c>"AT"</c>.</param>
    /// <returns>The country.</returns>
    /// <exception cref="InvalidCountry">It names no country.</exception>
    public static Country OfVatPrefix(string prefix) =>
        TryOfVatPrefix(prefix, out var country) ? country : throw new InvalidCountry(prefix);

    /// <summary>The country a VAT number's prefix names (<see cref="OfVatPrefix" />), or false when it names none.</summary>
    /// <param name="prefix">The prefix, in any letter case, surrounding spaces ignored.</param>
    /// <param name="country">The country, when there is one.</param>
    /// <returns>Whether there is one.</returns>
    public static bool TryOfVatPrefix([NotNullWhen(true)] string? prefix, [NotNullWhen(true)] out Country? country)
    {
        if (prefix is not null && prefix.AsSpan().Trim().Equals("EL", StringComparison.OrdinalIgnoreCase))
        {
            country = GR;
            return true;
        }

        return TryOf(prefix, out country);
    }

    /// <inheritdoc cref="Of" />
    public static Country Parse(string s, IFormatProvider? provider) => Of(s);

    /// <inheritdoc />
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, [MaybeNullWhen(false)] out Country result) =>
        TryOf(s, out result);

    /// <summary>
    ///     Its name in <paramref name="culture" />'s language — <c>Ausztria</c> in Hungarian — as <c>Intl.DisplayNames</c>
    ///     with <c>type: "region"</c> names it; the code where the app ships no CLDR data for that language.
    /// </summary>
    /// <param name="culture">The language; the visitor's (<see cref="RaskCulture.Current" />) when none is given.</param>
    /// <returns>The name.</returns>
    public string DisplayName(CultureInfo? culture = null) =>
        CldrData.For(culture ?? RaskCulture.Current).Country(Code) ?? Code;

    /// <summary>
    ///     The currency it paid in on <paramref name="day" />: Croatia's is <c>HRK</c> until 2022 and <c>EUR</c> from
    ///     2023-01-01, Bulgaria's <c>BGN</c> until 2025 and <c>EUR</c> from 2026-01-01. On a day two were legal tender
    ///     together, the newer one.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The currency, or null on a day it paid in none (before the first CLDR knows, or a region with none).</returns>
    public Currency? CurrencyOn(DateOnly day)
    {
        var on = day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        foreach (var paid in _paid.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var ends = paid[3..].Split('-');
            if (string.CompareOrdinal(ends[0], on) <= 0 && (ends[1].Length == 0 || string.CompareOrdinal(ends[1], on) >= 0))
            {
                return Currency.Of(paid[..3]);
            }
        }

        return null;
    }

    /// <summary>Two countries are one when their codes are.</summary>
    /// <param name="other">The other country.</param>
    /// <returns>Whether they are the same country.</returns>
    public bool Equals(Country? other) => other is not null && string.Equals(Code, other.Code, StringComparison.Ordinal);

    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Code);

    /// <summary>The ISO 3166-1 alpha-2 code: <c>HU</c>.</summary>
    /// <returns>The code.</returns>
    public override string ToString() => Code;
}
