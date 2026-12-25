using System.Buffers;
using System.Globalization;

namespace Rask.Values;

// How a tax number is written: what is typed (separators, a country prefix or none), what is kept (the ISO country
// and the full national number, compacted), and the forms read off what is kept.
internal static class TaxNumberForms
{
    // What people put between the parts — spaces, dashes of every kind, dots, slashes, commas, colons — dropped.
    private static readonly SearchValues<char> Separators = SearchValues.Create(
        " \t\u00A0\u202F-\u00AD\u2010\u2011\u2012\u2013\u2014\u2015\u2212\uFE63\uFF0D./,:");

    // The app's language and the region it names, worked out once per language (one reference, so never torn).
    private static HomeRegionOf? s_home;

    /// <summary>
    ///     The region a tax number is declared with, in capitals; for none, the app's home region — the country of its
    ///     language (<c>hu-HU</c>, or <c>hu</c> by CLDR's likely subtags, is HU), never the visitor's.
    /// </summary>
    public static string RegionOf(string? declared) => declared?.Trim().ToUpperInvariant() ?? HomeRegion();

    /// <summary>
    ///     Whether <paramref name="country" /> issues EU VAT numbers, by its ISO 3166-1 code: an EU-27 member state
    ///     (Greece is GR), or XI, Northern Ireland under the Windsor Framework. GB is none: it left the EU VAT area.
    /// </summary>
    public static bool IsMember(string? country) =>
        country is "AT" or "BE" or "BG" or "CY" or "CZ" or "DE" or "DK" or "EE" or "ES" or "FI" or "FR" or "GR" or "HR" or "HU"
            or "IE" or "IT" or "LT" or "LU" or "LV" or "MT" or "NL" or "PL" or "PT" or "RO" or "SE" or "SI" or "SK" or "XI";

    /// <summary>
    ///     What is kept of <paramref name="text" />: the ISO country and the compacted national number, <c>HU12345676241</c> —
    ///     the country its prefix names (<c>EL</c> is Greece), else <paramref name="region" />; null when it is no tax number.
    /// </summary>
    public static string? Stored(string text, string region)
    {
        var clean = Clean(text);
        if (clean.Length >= 2 && char.IsAsciiLetterUpper(clean[0]) && char.IsAsciiLetterUpper(clean[1]))
        {
            if (Country.TryOfVatPrefix(clean[..2], out var named) && IsMember(named.Code) && Compact(named.Code, clean[2..]) is { } prefixed)
            {
                return named.Code + prefixed;
            }
        }

        // A national number that only starts like a prefix — a French one whose check characters are letters — is the region's.
        return Compact(region, clean) is { } national ? region + national : null;
    }

    /// <summary>The country of a kept tax number: its first two letters, or <paramref name="region" /> for one stored without them.</summary>
    public static string CountryOf(string stored, string region) =>
        stored.Length >= 2 && char.IsAsciiLetterUpper(stored[0]) && char.IsAsciiLetterUpper(stored[1]) ? stored[..2] : region;

    /// <summary>The national number of a kept tax number: what follows its country.</summary>
    public static string NationalOf(string stored, string region) =>
        stored.Length >= 2 && char.IsAsciiLetterUpper(stored[0]) && char.IsAsciiLetterUpper(stored[1]) ? stored[2..] : stored;

    /// <summary>The prefix VIES and an invoice write before a VAT number (<see cref="Country.VatPrefix" />): <c>EL</c> for Greece.</summary>
    public static string VatPrefix(string country) => Country.TryOf(country, out var known) ? known.VatPrefix : country;

    /// <summary>The VAT number of a kept tax number: its prefix and the national number, a Hungarian one's first 8 digits.</summary>
    public static string Community(string stored, string region)
    {
        var country = CountryOf(stored, region);
        var national = NationalOf(stored, region);
        return VatPrefix(country) + (country is "HU" && national.Length > 8 ? national[..8] : national);
    }

    /// <summary>The national number as its own country writes it: a Hungarian adószám as <c>12345676-2-41</c>.</summary>
    public static string Domestic(string stored, string region) =>
        CountryOf(stored, region) is "HU" ? HungarianTaxNumbers.Domestic(NationalOf(stored, region)) : NationalOf(stored, region);

    /// <summary>A tax number of <paramref name="country" /> as its own country writes it: what a refusal shows.</summary>
    public static string Example(string country) =>
        country switch
        {
            "AT" => "U13585627",
            "BE" => "0403019261",
            "BG" => "175074752",
            "CY" => "10259033P",
            "CZ" => "25123891",
            "DE" => "136695976",
            "DK" => "13585628",
            "EE" => "100931558",
            "ES" => "B58378431",
            "FI" => "20774740",
            "FR" => "40303265045",
            "GR" => "023456780",
            "HR" => "33392005961",
            "HU" => "12345676-2-41",
            "IE" => "6433435F",
            "IT" => "00743110157",
            "LT" => "119511515",
            "LU" => "15027442",
            "LV" => "40003521600",
            "MT" => "11679112",
            "NL" => "004495445B01",
            "PL" => "8567346215",
            "PT" => "501964843",
            "RO" => "18547290",
            "SE" => "123456789701",
            "SI" => "50223054",
            "XI" => "434031494",
            _ => "2022749619",
        };

    // The country of the app's language: its own region, else the one CLDR's likely subtags give it (ICU's specific
    // culture); "" where the runtime has no culture data to say.
    internal static string HomeRegion()
    {
        var language = AppLanguage.Of(null);
        if (s_home is { } home && string.Equals(home.Language, language, StringComparison.Ordinal))
        {
            return home.Region;
        }

        var region = "";
        try
        {
            var specific = CultureInfo.CreateSpecificCulture(language);
            if (specific.Name.Length > 0)
            {
                region = new RegionInfo(specific.Name).TwoLetterISORegionName;
            }
        }
        catch (ArgumentException)
        {
            // CultureNotFoundException is one: a tag the runtime does not know names no region.
        }

        s_home = new HomeRegionOf(language, region);
        return region;
    }

    private sealed record HomeRegionOf(string Language, string Region);

    private static string? Compact(string country, string national) =>
        country is "HU" ? HungarianTaxNumbers.Compact(national) : VatNumbers.Compact(country, national);

    // The text with its separators dropped, in capitals (culture-invariant).
    private static string Clean(string text)
    {
        var kept = new System.Text.StringBuilder(text.Length);
        foreach (var c in text.Where(static c => !Separators.Contains(c)))
        {
            kept.Append(char.ToUpperInvariant(c));
        }

        return kept.ToString();
    }
}
