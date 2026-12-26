using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Tests.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>A tax number declared with no region: of the app's home region.</summary>
public sealed partial record HomeTaxNumber(string Value) : TaxNumber(Value);

// A tax number declared without a Region is of the app's home region — the country of its first language in
// Rask:Cultures, a bare language by CLDR's likely subtags — and never of the visitor's language. The app's language is
// process-wide, so these take turns with the other culture tests.
[Collection(CultureCollection.Name)]
public sealed class TaxNumberHomeRegionTests
{
    [Theory]
    [InlineData("hu-HU")]
    [InlineData("hu")]
    public void A_number_without_a_prefix_is_of_the_country_of_the_apps_language(string language)
    {
        var number = InApp(new RaskCultureOptions { SupportedCultures = { Culture.Of(language), Culture.En } }, static () => HomeTaxNumber.Create("12345676-2-41"));

        var forms = (number.Value, number.Region, number.Domestic);

        Assert.Equal(("HU12345676241", Country.HU, "12345676-2-41"), forms);
    }

    [Fact]
    public void The_first_language_the_app_names_decides_not_a_later_one()
    {
        var austrian = InApp(new RaskCultureOptions { SupportedCultures = { Culture.DeAT, Culture.HuHU } }, static () => HomeTaxNumber.TryCreate("U13585627", out var n, out _) ? n : null);

        var hungarian = InApp(new RaskCultureOptions { SupportedCultures = { Culture.DeAT, Culture.HuHU } }, static () => HomeTaxNumber.TryCreate("12345676", out var n, out _) ? n : null);

        Assert.Equal("ATU13585627", austrian?.Value);
        Assert.Null(hungarian);
    }

    [Fact]
    [RestoreCulture]
    public void The_visitors_language_does_not_move_the_region()
    {
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de-AT");

        var number = InApp(new RaskCultureOptions { SupportedCultures = { Culture.HuHU, Culture.DeAT } }, static () => HomeTaxNumber.Create("12345676"));

        Assert.Equal(("HU12345676", Country.HU), (number.Value, number.Region));
    }

    [Fact]
    public void An_explicit_region_wins_over_the_apps_home_region()
    {
        var number = InApp(new RaskCultureOptions { SupportedCultures = { Culture.HuHU } }, static () => AustrianTaxNumber.Create("U13585627"));

        var region = number.Region;

        Assert.Equal(Country.AT, region);
    }

    [Fact]
    public void An_app_whose_language_names_no_eu_country_is_told_to_declare_the_region()
    {
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => InApp(null, static () => HomeTaxNumber.Create("12345676")));

        var message = refused.Message;

        Assert.Contains("Region: \"HU\"", message, StringComparison.Ordinal);
    }

    // Runs make with the app's language as options name it (none: English), then puts the app's language back.
    private static T InApp<T>(RaskCultureOptions? options, Func<T> make)
    {
        RaskCulture.UseApp(options);
        try
        {
            return make();
        }
        finally
        {
            RaskCulture.UseApp(null);
        }
    }
}
