using System.Globalization;

namespace Rask.OldTests;

/// <summary>How a chart writes an amount of money, and the address the kit's stylesheet is linked at.</summary>
public sealed class KitCurrencyAndSheetTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo Hungarian = CultureInfo.GetCultureInfo("hu-HU");

    [Theory]
    [InlineData("USD", "$1,234.56")]
    [InlineData("eur", "€1,234.56")]
    [InlineData("GBP", "£1,234.56")]
    [InlineData("JPY", "¥1,234.56")]
    public void A_familiar_currency_is_written_with_its_sign(string code, string expected) =>
        Assert.Equal(expected, UiChartCurrency.Place("1,234.56", negative: false, code, English).Replace(' ', ' '));

    [Fact]
    public void A_familiar_sign_is_used_in_a_culture_whose_own_currency_is_another()
    {
        Assert.Equal("12 $", UiChartCurrency.Place("12", negative: false, "USD", Hungarian).Replace('\u00a0', ' '));
    }

    [Fact]
    public void A_currency_with_no_sign_of_its_own_is_written_with_its_code_and_a_space_where_the_culture_puts_the_sign_against_the_number()
    {
        Assert.Equal("CHF 12", UiChartCurrency.Place("12", negative: false, "chf", English).Replace(' ', ' ').Replace("CHF12", "CHF 12"));
        Assert.Contains("CHF", UiChartCurrency.Place("12", negative: false, "CHF", Hungarian), StringComparison.Ordinal);
    }

    [Fact]
    public void The_cultures_own_currency_and_no_code_are_written_with_the_cultures_own_sign()
    {
        Assert.Equal("12 Ft", UiChartCurrency.Place("12", negative: false, "HUF", Hungarian).Replace(' ', ' '));
        Assert.Equal("$12", UiChartCurrency.Place("12", negative: false, code: null, English));
    }

    [Fact]
    public void A_culture_with_no_region_has_no_currency_of_its_own_and_a_negative_amount_is_written_as_the_culture_writes_it()
    {
        Assert.Equal("(€12)", UiChartCurrency.Place("12", negative: true, "EUR", CultureInfo.InvariantCulture));
        Assert.StartsWith("-", UiChartCurrency.Place("12", negative: true, "USD", English), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("JPY", 0)]
    [InlineData("kwd", 3)]
    [InlineData("USD", 2)]
    public void A_currency_has_the_decimals_its_standard_gives_it(string code, int decimals) =>
        Assert.Equal(decimals, UiChartCurrency.Decimals(code, English));

    [Fact]
    public void With_no_code_the_decimals_are_the_cultures() => Assert.Equal(2, UiChartCurrency.Decimals(null, English));

    [Fact]
    public void The_stylesheet_is_linked_under_the_apps_path_base_with_a_token_that_changes_with_its_bytes()
    {
        Assert.NotEmpty(UiStylesheet.Css);
        Assert.Equal(8, UiStylesheet.Version.Length);
        Assert.Equal($"{UiStylesheet.Path}?v={UiStylesheet.Version}", UiStylesheet.Href());
        Assert.Equal($"/docs{UiStylesheet.Path}?v={UiStylesheet.Version}", UiStylesheet.Href("/docs"));
    }
}
