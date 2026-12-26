using System.Globalization;
using System.Text.Json;
using Rask.Core.Globalization;

namespace Rask.Core.Tests.Globalization;

/// <summary>
///     The CLDR data the app embeds for its languages (this project's <c>RaskCldrLanguages</c>: en, hu, de, ja), read
///     through one loader: the text files beside the money files, a regional culture resolved to its language, and the
///     supplemental tables generated beside the loader.
/// </summary>
public sealed class CldrDataTests
{
    private static string Text(CldrData data, params string[] path) => data.Find(path)!.Value.GetString()!;

    [Fact]
    public void A_regional_culture_reads_its_languages_lists_relative_days_and_quotation_marks()
    {
        var data = CldrData.For(CultureInfo.GetCultureInfo("hu-HU"));

        var and = data.Find("lists", "standard")!.Value[2].GetString();

        Assert.Equal("{0} és {1}", and);
        Assert.Equal("tegnap", Text(data, "relative", "day", "-1"));
        Assert.Equal("„", Text(data, "quotes", "start"));
        Assert.Equal("német", Text(data, "languages", "de"));
    }

    [Fact]
    public void A_regional_locale_the_file_keeps_reads_what_it_changes_and_its_parents_the_rest()
    {
        var british = CldrData.For(CultureInfo.GetCultureInfo("en-GB"));
        var english = CldrData.For(CultureInfo.GetCultureInfo("en"));

        var inherited = Text(british, "relative", "day", "-1");

        Assert.Equal(Text(english, "relative", "day", "-1"), inherited);
        Assert.Equal("yesterday", inherited);
    }

    [Fact]
    public void Compact_numbers_name_their_plural_forms_and_a_text_the_same_for_every_count_is_one_string()
    {
        var data = CldrData.For(CultureInfo.GetCultureInfo("en"));

        var thousand = data.Find("compact", "short", "3")!.Value;

        Assert.Equal(JsonValueKind.String, thousand.ValueKind);
        Assert.Equal("0K", thousand.GetString());
    }

    [Fact]
    public void A_language_the_app_carries_no_data_for_is_refused_rather_than_written_as_codes()
    {
        var french = CultureInfo.GetCultureInfo("fr-FR");

        var refused = Assert.Throws<InvalidOperationException>(() => CldrData.For(french));

        Assert.StartsWith("The app supports \"fr-FR\", but carries no CLDR data for it", refused.Message, StringComparison.Ordinal);
        Assert.Contains("Name it in code (Culture.FrFR), in Rask:Cultures, or in <RaskCldrLanguages>.", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_language_the_app_carries_reads_its_money_and_countries()
    {
        var hungarian = CultureInfo.GetCultureInfo("hu-HU");

        var data = CldrData.For(hungarian);

        Assert.Equal("Magyarország", data.Country("HU"));
        Assert.Equal("Ft", data.Currency("HUF")!.Value.Symbol);
    }

    [Fact]
    public void The_invariant_culture_has_no_data()
    {
        var data = CldrData.For(CultureInfo.InvariantCulture);

        Assert.Null(data.Find("lists", "standard"));
        Assert.Null(data.Currency("EUR"));
    }

    [Fact]
    public void A_week_starts_where_CLDR_says_for_the_region_and_the_world_decides_for_the_rest()
    {
        var hungary = CldrWeek.Of("HU");
        var america = CldrWeek.Of("US");
        var nowhere = CldrWeek.Of("ZZ");

        Assert.Equal(DayOfWeek.Monday, hungary.FirstDay);
        Assert.Equal(4, hungary.MinimalDays);
        Assert.Equal(DayOfWeek.Sunday, america.FirstDay);
        Assert.Equal((DayOfWeek.Saturday, DayOfWeek.Sunday), (hungary.WeekendStart, hungary.WeekendEnd));
        Assert.Equal(CldrWeek.ByRegion["001"], nowhere);
    }

    [Fact]
    public void The_EU_holds_its_members_directly_and_Europe_holds_them_through_it_or_its_subregions()
    {
        Assert.True(CldrTerritories.IsIn("HU", "EU"));
        Assert.True(CldrTerritories.IsIn("HU", "150"));
        Assert.True(CldrTerritories.IsIn("HU", "001"));
        Assert.False(CldrTerritories.IsIn("US", "EU"));
    }

    [Fact]
    public void Likely_subtags_complete_a_language_and_a_region()
    {
        Assert.Equal("hu-Latn-HU", CldrLikelySubtags.Tags["hu"]);
        Assert.Equal("hu-Latn-HU", CldrLikelySubtags.Tags["und-HU"]);
    }

    [Fact]
    public void The_forint_rounds_cash_to_five_and_the_euro_follows_the_default()
    {
        var forint = CldrCurrencyFractions.Of("HUF");
        var euro = CldrCurrencyFractions.Of("EUR");

        Assert.Equal(5, forint.CashRounding);
        Assert.Equal(0, forint.CashDigits);
        Assert.Equal((2, 0, 2, 0), euro);
    }

    [Fact]
    public void Measurement_and_unit_preferences_follow_the_region()
    {
        Assert.Equal("metric", CldrMeasurement.System["001"]);
        Assert.Equal("UK", CldrMeasurement.System["GB"]);
        Assert.Equal("US", CldrMeasurement.System["US"]);
        Assert.Equal("mile-per-gallon", CldrMeasurement.Preferences["consumption|vehicle-fuel|US"][0].Unit);
        Assert.Equal("liter-per-100-kilometer", CldrMeasurement.Preferences["consumption|default|001"][0].Unit);
    }

    [Fact]
    public void Latin_ASCII_folds_letters_the_decomposition_leaves_whole()
    {
        Assert.Equal("AE", CldrTransliteration.LatinAscii["Æ"]);
        Assert.Equal("ss", CldrTransliteration.LatinAscii["ß"]);
        Assert.Equal("o", CldrTransliteration.LatinAscii["ø"]);
    }

    [Fact]
    public void A_path_the_data_does_not_hold_or_that_runs_through_a_text_finds_nothing()
    {
        var data = CldrData.For(CultureInfo.GetCultureInfo("hu"));

        Assert.Null(data.Find("nonsense"));
        Assert.Null(data.Find("lists", "nonsense"));
        Assert.Null(data.Find("languages", "de", "deeper"));
        Assert.Null(data.Find("relative", "day", "99"));
        Assert.Null(data.Find("units", "long", "length-parsec"));
    }

    [Fact]
    public void A_culture_name_is_read_in_any_letter_case_and_an_unknown_region_falls_back_to_its_language()
    {
        var lower = CldrData.For(CultureInfo.GetCultureInfo("hu-hu"));
        var unknownRegion = CldrData.For(CultureInfo.GetCultureInfo("hu-CH"));

        Assert.Equal("tegnap", Text(lower, "relative", "day", "-1"));
        Assert.Equal("tegnap", Text(unknownRegion, "relative", "day", "-1"));
        Assert.Equal("Magyarország", unknownRegion.Country("HU"));
    }

    [Fact]
    public void A_unit_carries_its_name_its_plural_pattern_and_the_per_pattern_where_CLDR_has_one()
    {
        var data = CldrData.For(CultureInfo.GetCultureInfo("en"));

        var kilometer = data.Find("units", "long", "length-kilometer")!.Value;

        Assert.Equal("kilometers", kilometer[0].GetString());
        Assert.Equal("{0} kilometer", kilometer[1].GetProperty("one").GetString());
        Assert.Equal("{0} kilometers", kilometer[1].GetProperty("other").GetString());
        Assert.Equal("{0} per {1}", Text(data, "units", "long", "_per"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("hu")]
    [InlineData("de")]
    [InlineData("ja")]
    public void Every_shipped_language_has_every_section_at_its_own_locale(string language)
    {
        var data = CldrData.For(CultureInfo.GetCultureInfo(language));

        foreach (var section in new[] { "lists", "relative", "compact", "intervals", "units", "languages", "quotes" })
        {
            Assert.NotNull(data.Find(section));
        }

        Assert.NotNull(data.Find("compact", "short", "6"));
        Assert.NotNull(data.Find("intervals", "yMd"));
        Assert.NotNull(data.Find("relative", "hour", "f"));
    }

    [Fact]
    public void A_week_and_a_currency_are_found_in_any_letter_case_and_the_unknown_ones_get_the_defaults()
    {
        Assert.Equal(DayOfWeek.Sunday, CldrWeek.Of("us").FirstDay);
        Assert.Equal(CldrCurrencyFractions.Of("HUF"), CldrCurrencyFractions.Of("huf"));
        Assert.Equal((2, 0, 2, 0), CldrCurrencyFractions.Of("XXX1"));
        Assert.True(CldrCurrencyFractions.ByCode["CHF"].CashRounding == 5);
    }

    [Fact]
    public void A_region_is_not_in_itself_and_a_group_that_does_not_exist_holds_nothing()
    {
        Assert.False(CldrTerritories.IsIn("EU", "EU"));
        Assert.False(CldrTerritories.IsIn("HU", "NOPE"));
        Assert.False(CldrTerritories.IsIn("", "EU"));
        Assert.True(CldrTerritories.IsIn("hu", "eu"));
        Assert.Contains("HU", CldrTerritories.Contains["EU"]);
    }

    [Fact]
    public void Likely_subtags_hold_the_covered_languages_and_not_the_rest_of_ISO_639()
    {
        Assert.True(CldrLikelySubtags.Tags.ContainsKey("und"));
        Assert.Equal("ar-Arab-EG", CldrLikelySubtags.Tags["und-Arab"]);
        Assert.Equal("hu-Latn-HU", CldrLikelySubtags.Tags["und-HU"]);
        Assert.Equal("de-Latn-DE", CldrLikelySubtags.Tags["de"]);
        Assert.False(CldrLikelySubtags.Tags.ContainsKey("zzz"));
        Assert.True(CldrLikelySubtags.Tags.Count < 1000);
    }

    [Fact]
    public void The_measurement_tables_have_a_world_row_to_fall_back_to_and_every_unit_row_is_well_formed()
    {
        Assert.Equal("A4", CldrMeasurement.Paper["001"]);
        Assert.Equal("US-Letter", CldrMeasurement.Paper["US"]);
        Assert.Equal("US", CldrMeasurement.Temperature["BS"]);
        var road = CldrMeasurement.Preferences["length|road|US"];
        Assert.Equal(("mile", 0.5), (road[0].Unit, road[0].AtLeast));
        Assert.Null(road[^1].AtLeast);
        Assert.All(CldrMeasurement.Preferences, row =>
        {
            Assert.Equal(3, row.Key.Split('|').Length);
            Assert.NotEmpty(row.Value);
            Assert.All(row.Value, unit => Assert.False(string.IsNullOrEmpty(unit.Unit)));
        });
    }

    [Fact]
    public void Latin_ASCII_answers_only_ASCII_and_leaves_plain_letters_alone()
    {
        Assert.True(CldrTransliteration.LatinAscii.Count > 500);
        Assert.All(CldrTransliteration.LatinAscii, rule =>
        {
            Assert.Single(rule.Key.EnumerateRunes());
            Assert.True(rule.Value.All(char.IsAscii));
        });
        Assert.False(CldrTransliteration.LatinAscii.ContainsKey("a"));
        Assert.Equal("'", CldrTransliteration.LatinAscii["\u2019"]);
    }
}
