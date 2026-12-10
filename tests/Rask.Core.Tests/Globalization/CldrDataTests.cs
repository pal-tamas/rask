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
    public void A_language_the_app_ships_no_text_for_has_none_and_money_stays_where_it_was()
    {
        var french = CldrData.For(CultureInfo.GetCultureInfo("fr-FR"));
        var hungarian = CldrData.For(CultureInfo.GetCultureInfo("hu-HU"));

        Assert.Null(french.Find("lists", "standard"));
        Assert.Null(french.Country("HU"));
        Assert.Equal("Magyarország", hungarian.Country("HU"));
        Assert.Equal("Ft", hungarian.Currency("HUF")!.Value.Symbol);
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
}
