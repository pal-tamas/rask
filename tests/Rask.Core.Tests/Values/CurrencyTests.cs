using System.Globalization;
using Rask.Core.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed class CurrencyTests
{
    private static readonly CultureInfo Hungarian = CultureInfo.GetCultureInfo("hu-HU");
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void A_code_from_a_file_is_the_member_of_that_name_in_any_letter_case()
    {
        var read = " eur ";

        var currency = Currency.Of(read);

        Assert.Same(Currency.EUR, currency);
        Assert.Equal("EUR", currency.Code);
    }

    [Theory]
    [InlineData("HFU")]
    [InlineData("")]
    [InlineData("EURO")]
    public void A_code_ISO_4217_does_not_have_is_refused_as_unprocessable(string code)
    {
        var read = code;

        var refused = Assert.Throws<InvalidCurrency>(() => Currency.Of(read));

        Assert.Equal(code, refused.Code);
        Assert.Contains("ISO 4217", refused.Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void The_minor_unit_is_ISO_4217_s_and_the_written_places_are_CLDR_s()
    {
        var forint = Currency.HUF;

        var (huf, jpy, eur, bhd) = (forint.MinorUnit, Currency.JPY.MinorUnit, Currency.EUR.MinorUnit, Currency.BHD.MinorUnit);

        Assert.Equal((2, 0, 2, 3), (huf, jpy, eur, bhd));
        Assert.Equal(0, forint.WrittenPlaces);
    }

    [Fact]
    public void A_currency_parses_as_its_code_and_is_written_and_hashed_as_it()
    {
        var parsed = Currency.Parse("huf", CultureInfo.InvariantCulture);

        var (known, unknown) = (Currency.TryParse("EUR", null, out var euro), Currency.TryParse("XYZ", null, out var none));

        Assert.Same(Currency.HUF, parsed);
        Assert.Equal((true, false), (known, unknown));
        Assert.Same(Currency.EUR, euro);
        Assert.Null(none);
        Assert.False(Currency.TryOf(null, out _));
        Assert.Equal("HUF", parsed.ToString());
        Assert.Contains(Currency.Of("HUF"), new HashSet<Currency> { Currency.HUF });
        Assert.Equal(Currency.HUF.DisplayName(RaskCulture.Current), Currency.HUF.DisplayName());
    }

    [Fact]
    public void Historical_currencies_are_members_too()
    {
        var codes = Currency.SupportedValues.Select(static c => c.Code).ToList();

        var kuna = Currency.Of("HRK");

        Assert.Contains("BYR", codes);
        Assert.Same(Currency.HRK, kuna);
    }

    [Fact]
    public void A_currency_is_named_and_signed_in_the_language_asked()
    {
        var forint = Currency.HUF;

        var (hungarian, english) = (forint.DisplayName(Hungarian), forint.DisplayName(English));

        Assert.Equal(("magyar forint", "Hungarian Forint"), (hungarian, english));
        Assert.Equal(("€", "Ft"), (Currency.EUR.Symbol(Hungarian), forint.Symbol(Hungarian)));
    }

    [Fact]
    public void A_language_the_app_ships_no_data_for_is_refused_rather_than_written_as_the_code()
    {
        var finnish = CultureInfo.GetCultureInfo("fi-FI");

        var name = Assert.Throws<InvalidOperationException>(() => Currency.EUR.DisplayName(finnish));
        var sign = Assert.Throws<InvalidOperationException>(() => Currency.EUR.Symbol(finnish));

        Assert.Contains("\"fi-FI\"", name.Message, StringComparison.Ordinal);
        Assert.Contains("\"fi-FI\"", sign.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_country_pays_in_the_currency_in_force_on_the_day()
    {
        var croatia = Country.HR;

        var (before, after, overlap) = (croatia.CurrencyOn(new DateOnly(2022, 12, 31)), croatia.CurrencyOn(new DateOnly(2023, 1, 1)),
            croatia.CurrencyOn(new DateOnly(2023, 1, 10)));

        Assert.Equal((Currency.HRK, Currency.EUR, Currency.EUR), (before, after, overlap));
        Assert.Equal(Currency.BGN, Country.BG.CurrencyOn(new DateOnly(2025, 12, 31)));
        Assert.Equal(Currency.EUR, Country.BG.CurrencyOn(new DateOnly(2026, 1, 1)));
        Assert.Equal(Currency.HUF, Country.HU.CurrencyOn(new DateOnly(2026, 12, 4)));
    }

    [Fact]
    public void A_country_is_named_in_the_language_asked_and_refused_when_unknown()
    {
        var austria = Country.Of("at");

        var name = austria.DisplayName(Hungarian);

        Assert.Equal("Ausztria", name);
        Assert.Equal("XY", Assert.Throws<InvalidCountry>(() => Country.Of("XY")).Code);
    }

    [Fact]
    public void A_country_parses_as_its_code_and_is_written_and_hashed_as_it()
    {
        var parsed = Country.Parse("hu", CultureInfo.InvariantCulture);

        var (known, unknown) = (Country.TryParse("AT", null, out var austria), Country.TryParse("XY", null, out var none));

        Assert.Same(Country.HU, parsed);
        Assert.Equal((true, false), (known, unknown));
        Assert.Same(Country.AT, austria);
        Assert.Null(none);
        Assert.False(Country.TryOf(null, out _));
        Assert.Equal("HU", parsed.ToString());
        Assert.Contains(Country.HU, Country.SupportedValues);
        Assert.Contains(Country.Of("HU"), new HashSet<Country> { Country.HU });
    }

    [Fact]
    public void A_country_in_a_language_the_app_ships_no_data_for_is_refused_rather_than_written_as_its_code()
    {
        var finnish = CultureInfo.GetCultureInfo("fi-FI");

        var refused = Assert.Throws<InvalidOperationException>(() => Country.AT.DisplayName(finnish));

        Assert.Contains("\"fi-FI\"", refused.Message, StringComparison.Ordinal);
        Assert.Equal(Country.AT.DisplayName(RaskCulture.Current), Country.AT.DisplayName());
    }
}
