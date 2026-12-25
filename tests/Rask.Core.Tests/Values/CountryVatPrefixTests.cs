using Rask.Values;

namespace Rask.Core.Tests.Values;

/// <summary>
///     The prefix VIES and an invoice write before a VAT number, and the country one names: Greece is <c>EL</c>, every
///     other country its ISO code (<c>XI</c> for Northern Ireland).
/// </summary>
public sealed class CountryVatPrefixTests
{
    [Fact]
    public void Greece_is_written_EL_before_its_VAT_number()
    {
        var greece = Country.GR;

        var prefix = greece.VatPrefix;

        Assert.Equal("EL", prefix);
        Assert.Equal("GR", greece.Code);
    }

    [Theory]
    [InlineData("XI")]
    [InlineData("HU")]
    [InlineData("AT")]
    [InlineData("GB")]
    [InlineData("US")]
    public void Every_other_country_is_written_with_its_code(string code)
    {
        var country = Country.Of(code);

        var prefix = country.VatPrefix;

        Assert.Equal(code, prefix);
    }

    [Fact]
    public void Every_country_but_Greece_writes_its_code_and_its_prefix_names_it_again()
    {
        var countries = Country.SupportedValues.ToList();

        var differing = countries.Where(c => !string.Equals(c.VatPrefix, c.Code, StringComparison.Ordinal)).ToList();

        Assert.Same(Country.GR, Assert.Single(differing));
        Assert.All(countries, c => Assert.Same(c, Country.OfVatPrefix(c.VatPrefix)));
    }

    [Theory]
    [InlineData("EL")]
    [InlineData("el")]
    [InlineData(" El ")]
    [InlineData("GR")]
    [InlineData("gr")]
    public void EL_and_GR_both_name_Greece_in_any_letter_case(string prefix)
    {
        var text = prefix;

        var country = Country.OfVatPrefix(text);

        Assert.Same(Country.GR, country);
        Assert.True(Country.TryOfVatPrefix(text, out var tried));
        Assert.Same(Country.GR, tried);
    }

    [Theory]
    [InlineData("XI", "XI")]
    [InlineData("xi", "XI")]
    [InlineData("hu", "HU")]
    [InlineData(" at ", "AT")]
    public void An_ISO_code_names_its_own_country(string prefix, string code)
    {
        var text = prefix;

        var country = Country.OfVatPrefix(text);

        Assert.Same(Country.Of(code), country);
    }

    [Theory]
    [InlineData("ZZ")]
    [InlineData("")]
    [InlineData("E")]
    [InlineData("ELL")]
    public void A_prefix_that_names_no_country_is_refused(string prefix)
    {
        var text = prefix;

        var refusal = Assert.Throws<InvalidCountry>(() => Country.OfVatPrefix(text));

        Assert.Equal(text, refusal.Code);
        Assert.False(Country.TryOfVatPrefix(text, out var none));
        Assert.Null(none);
    }

    [Fact]
    public void No_prefix_names_no_country()
    {
        string? prefix = null;

        var found = Country.TryOfVatPrefix(prefix, out var country);

        Assert.False(found);
        Assert.Null(country);
    }

    [Theory]
    [InlineData("EL 094259216", "GR094259216", "EL094259216")]
    [InlineData("el094259216", "GR094259216", "EL094259216")]
    [InlineData("GR 094259216", "GR094259216", "EL094259216")]
    [InlineData("XI 434 0314 94", "XI434031494", "XI434031494")]
    public void A_tax_number_reads_and_writes_its_prefix_through_the_country(string typed, string stored, string community)
    {
        var text = typed;

        var number = PartnerTaxNumber.Create(text);

        Assert.Equal((stored, community), (number.Value, number.Community));
        Assert.Same(Country.OfVatPrefix(community[..2]), number.Country);
    }
}
