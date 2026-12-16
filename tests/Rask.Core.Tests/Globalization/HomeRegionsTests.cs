using Rask.Core.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Globalization;

// The app's home region — the country of its first language — and the one time zone that region keeps, out of Unicode
// CLDR: a tag that names its country is that country, a bare language the one CLDR's likely subtags write it in.
public sealed class HomeRegionsTests
{
    [Theory]
    [InlineData("hu", "HU")]
    [InlineData("de", "DE")]
    [InlineData("en", "US")]
    [InlineData("pt", "BR")]
    [InlineData("fr", "FR")]
    [InlineData("ja", "JP")]
    [InlineData("HU", "HU")]
    [InlineData("agq", "CM")]
    public void A_bare_language_lands_in_the_country_CLDR_most_likely_writes_it_in(string language, string country)
    {
        var tag = language;

        var found = HomeRegions.TryRegionOf(tag, out var region);

        Assert.True(found);
        Assert.Equal(Country.Of(country), region);
    }

    [Theory]
    [InlineData("hu-HU", "HU")]
    [InlineData("en-GB", "GB")]
    [InlineData("en_US", "US")]
    [InlineData("de-AT", "AT")]
    [InlineData("zh-Hant-TW", "TW")]
    [InlineData("sr-Latn-RS", "RS")]
    public void A_tag_that_names_its_country_is_that_country(string language, string country)
    {
        var tag = language;

        var region = HomeRegions.RegionOf(tag);

        Assert.Equal(Country.Of(country), region);
    }

    [Theory]
    [InlineData("zh-Hant", "TW")]
    [InlineData("zh-Hans", "CN")]
    [InlineData("hu-Latn", "HU")]
    [InlineData("es-419", "ES")]
    [InlineData("en-001", "US")]
    [InlineData("az-Arab", "IR")]
    public void A_script_or_an_area_reads_the_likely_country_of_the_language_it_belongs_to(string language, string country)
    {
        var tag = language;

        var region = HomeRegions.RegionOf(tag);

        Assert.Equal(Country.Of(country), region);
    }

    [Theory]
    [InlineData("xx")]
    [InlineData("tlh")]
    [InlineData("")]
    [InlineData("und")]
    [InlineData("und-Latn")]
    [InlineData("eo")]
    public void A_language_CLDR_knows_no_country_of_is_refused_asking_for_one(string language)
    {
        var tag = language;

        var refused = Assert.Throws<InvalidOperationException>(() => HomeRegions.RegionOf(tag));

        Assert.Contains($"\"{tag}\" (Rask:Cultures), names no country", refused.Message, StringComparison.Ordinal);
        Assert.Contains("\"xx-HU\"", refused.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("hu", "Europe/Budapest")]
    [InlineData("hu-HU", "Europe/Budapest")]
    [InlineData("en-GB", "Europe/London")]
    [InlineData("fr", "Europe/Paris")]
    [InlineData("hi", "Asia/Kolkata")]
    [InlineData("uk", "Europe/Kyiv")]
    public void A_region_of_one_zone_keeps_it_by_its_IANA_name(string language, string zone)
    {
        var tag = language;

        var kept = HomeRegions.ZoneOf(tag);

        Assert.Equal(zone, kept);
        Assert.True(TimeZoneInfo.TryFindSystemTimeZoneById(kept, out _));
    }

    [Theory]
    [InlineData("de", "Europe/Berlin")]
    [InlineData("es", "Europe/Madrid")]
    [InlineData("pt-PT", "Europe/Lisbon")]
    [InlineData("zh", "Asia/Shanghai")]
    public void A_region_of_several_zones_keeps_the_one_CLDR_calls_its_primary_zone(string language, string zone)
    {
        var tag = language;

        var kept = HomeRegions.ZoneOf(tag);

        Assert.Equal(zone, kept);
    }

    [Theory]
    [InlineData("en", "US", "America/New_York")]
    [InlineData("en-US", "US", "America/Los_Angeles")]
    [InlineData("ru", "RU", "Europe/Moscow")]
    [InlineData("pt", "BR", "America/Sao_Paulo")]
    [InlineData("en-AU", "AU", "Australia/Sydney")]
    [InlineData("fr-CA", "CA", "America/Toronto")]
    [InlineData("es-MX", "MX", "America/Mexico_City")]
    public void A_region_of_several_zones_and_no_primary_one_is_refused_asking_for_TimeZone(string language, string region, string oneOfThem)
    {
        var tag = language;

        var refused = Assert.Throws<InvalidOperationException>(() => HomeRegions.ZoneOf(tag));

        Assert.StartsWith($"The app's home region is {region} (Rask:Cultures starts with \"{tag}\"), which keeps ", refused.Message, StringComparison.Ordinal);
        Assert.Contains(oneOfThem, refused.Message, StringComparison.Ordinal);
        Assert.Contains("\"TimeZone\"", refused.Message, StringComparison.Ordinal);
        Assert.Contains("never takes the machine's zone", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_home_region_reads_the_one_likely_subtags_table_CldrData_reads()
    {
        var languages = CldrLikelySubtags.Tags.Where(t => !t.Key.StartsWith("und", StringComparison.Ordinal)).ToList();

        var disagree = languages
            .Where(t => t.Value.Split('-')[^1] is { Length: 2 } country && Country.TryOf(country, out _))
            .Where(t => !HomeRegions.TryRegionOf(t.Key, out var region) || region.Code != t.Value.Split('-')[^1])
            .Select(t => t.Key)
            .ToList();

        Assert.True(languages.Count > 250, $"only {languages.Count} languages in the likely subtags");
        Assert.Empty(disagree);
    }

    [Fact]
    public void Every_zone_the_table_names_is_one_this_machine_knows()
    {
        var zones = Country.SupportedValues
            .Select(c => HomeRegions.TryZoneOf(c, c.Code, out var zone, out _) ? zone : null)
            .OfType<string>()
            .ToList();

        var unknown = zones.Where(z => !TimeZoneInfo.TryFindSystemTimeZoneById(z, out _)).ToList();

        Assert.True(zones.Count > 150, $"only {zones.Count} countries keep one zone");
        Assert.Empty(unknown);
    }
}
