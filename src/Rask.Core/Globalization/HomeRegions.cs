using System.Diagnostics.CodeAnalysis;
using Rask.Values;

namespace Rask.Core.Globalization;

/// <summary>
///     The app's home region — the country of the first language it names — and the time zone that region keeps, out of
///     Unicode CLDR: a language's likely country from <c>CldrLikelySubtags.g.cs</c>, the one likely-subtags table
///     (<c>scripts/upstream/cldr-supplemental.py</c>), and each country's zones from <c>HomeRegions.g.cs</c>
///     (<c>scripts/upstream/cldr-money.py</c>).
/// </summary>
/// <remarks>
///     A tag that names its region (<c>hu-HU</c>, <c>en-GB</c>) is that region; a bare language (<c>hu</c>, <c>de</c>,
///     <c>en</c>) is the country CLDR's likely subtags write it in (HU, DE, US), and a script form (<c>zh-Hant</c>) the
///     same (TW). Pure string work, no <see cref="System.Globalization.CultureInfo" />: a browser app with no culture
///     data answers the same.
/// </remarks>
internal static partial class HomeRegions
{
    /// <summary>The country <paramref name="language" /> names, else the one its language is most likely written in.</summary>
    /// <param name="language">A BCP&#160;47 tag, as <c>Rask:Cultures</c> lists it.</param>
    /// <param name="region">The country.</param>
    /// <returns>Whether CLDR knows one.</returns>
    internal static bool TryRegionOf(string? language, [NotNullWhen(true)] out Country? region)
    {
        region = null;
        if (string.IsNullOrWhiteSpace(language))
        {
            return false;
        }

        var parts = language.Trim().Replace('_', '-').Split('-');
        var script = parts.Length > 1 && parts[1].Length == 4 && parts[1].All(char.IsAsciiLetter) ? parts[1] : null;
        var named = parts.Skip(script is null ? 1 : 2).FirstOrDefault();
        if (named is { Length: 2 } && named.All(char.IsAsciiLetter) && Country.TryOf(named, out region))
        {
            return true;
        }

        // A numeric region (es-419, en-001) is an area, not a country: the language's likely one stands for it. "und" is
        // no language, so it has no country, though CLDR's table writes it in English.
        if (parts[0].Equals("und", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return (script is not null && CldrLikelySubtags.Tags.TryGetValue(parts[0] + "-" + script, out var likely)
                || CldrLikelySubtags.Tags.TryGetValue(parts[0], out likely))
               && LikelyCountry(likely) is { } country
               && Country.TryOf(country, out region);
    }

    // The region of a full tag (hu-Latn-HU → HU), or null where it ends in an area (eo-Latn-001).
    private static string? LikelyCountry(string tag)
    {
        var last = tag[(tag.LastIndexOf('-') + 1)..];
        return last.Length == 2 && last.All(char.IsAsciiLetterUpper) ? last : null;
    }

    /// <summary>The country <paramref name="language" /> names, else the one its language is most likely written in.</summary>
    /// <param name="language">A BCP&#160;47 tag, as <c>Rask:Cultures</c> lists it.</param>
    /// <returns>The country.</returns>
    /// <exception cref="InvalidOperationException">CLDR knows no country for it.</exception>
    internal static Country RegionOf(string language) =>
        TryRegionOf(language, out var region)
            ? region
            : throw new InvalidOperationException(
                $"The app's first language, \"{language}\" (Rask:Cultures), names no country, and Unicode CLDR knows none it "
                + "is most likely written in. Name the country in the tag — \"xx-HU\" — so the app's home region (its time "
                + "zone, and the region a phone or tax number is read in) is known.");

    /// <summary>The one IANA zone <paramref name="region" /> keeps, or why there is none to take.</summary>
    /// <param name="region">The app's home region.</param>
    /// <param name="language">The tag it came from, for the refusal.</param>
    /// <param name="zone">The zone — <c>Europe/Budapest</c> for HU.</param>
    /// <param name="refusal">Why none: the region keeps several, or none CLDR knows of.</param>
    /// <returns>Whether the region keeps exactly one.</returns>
    internal static bool TryZoneOf(
        Country region, string language, [NotNullWhen(true)] out string? zone, [NotNullWhen(false)] out string? refusal)
    {
        zone = null;
        refusal = null;
        if (ZonesOf.TryGetValue(region.Code, out var zones) && zones is [var only])
        {
            zone = only;
            return true;
        }

        var start = $"The app's home region is {region.Code} (Rask:Cultures starts with \"{language}\"), ";
        refusal = zones is { Length: > 1 }
            ? start + $"which keeps several time zones: {string.Join(", ", zones)}. Name the one the app's users live "
              + $"by in appsettings.json, beside \"Cultures\" — \"Rask\": {{ \"TimeZone\": \"{zones[0]}\" }}, say. Rask never "
              + "takes the machine's zone."
            : start + "and Unicode CLDR knows no time zone it keeps. Name the app's — \"Rask\": { \"TimeZone\": "
              + "\"Europe/Budapest\" } in appsettings.json. Rask never takes the machine's zone.";
        return false;
    }

    /// <summary>The IANA zone of the app whose first language is <paramref name="language" />.</summary>
    /// <param name="language">A BCP&#160;47 tag, as <c>Rask:Cultures</c> lists it.</param>
    /// <returns>Its home region's one zone.</returns>
    /// <exception cref="InvalidOperationException">
    ///     CLDR knows no country for the tag, or the country keeps several zones (US, RU, BR, AU, CA, MX…) or none.
    /// </exception>
    internal static string ZoneOf(string language) =>
        TryZoneOf(RegionOf(language), language, out var zone, out var refusal) ? zone : throw new InvalidOperationException(refusal);

    /// <summary>
    ///     Makes the zone of <paramref name="language" />'s home region the app's (<c>AmbientClock.HomeZone</c>), which the
    ///     wall clock shows where the app names no zone of its own — or none, for an app that names no language.
    /// </summary>
    /// <param name="language">The app's first language, or null where it names none.</param>
    /// <exception cref="InvalidOperationException">
    ///     CLDR knows no country for the tag, or the country keeps several zones or none: the app names its zone.
    /// </exception>
    internal static void UseZoneOf(string? language)
    {
        AmbientClock.HomeZone = null;
        if (language is not null)
        {
            AmbientClock.UseHomeZone(ZoneOf(language), $"The app's home region, {RegionOf(language).Code},");
        }
    }
}
