using System.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed class PricingTests
{
    private static readonly VatRate Standard = VatRate.Create(27m);

    [Fact]
    public void From_the_gross_the_net_is_rounded_and_the_vat_is_what_is_left()
    {
        var gross = new Money(1000m, Currency.HUF);

        var price = Pricing.FromGross(gross, Standard, 3m);

        Assert.Equal((1000m, 787.40m, 212.60m), (price.Gross.Amount, price.Net.Amount, price.Vat.Amount));
        Assert.Equal(price.Gross, price.Net + price.Vat);
        Assert.Equal(1000m / 3m, price.GrossUnit.Amount);
        Assert.Equal(Currency.HUF, price.Vat.Currency);
    }

    [Fact]
    public void Two_prices_are_equal_when_their_currency_and_amounts_are()
    {
        var price = Pricing.FromGross(new Money(1000m, Currency.HUF), Standard, 3m);

        var (same, other, euros) = (Pricing.FromGross(new Money(1000m, Currency.HUF), Standard, 3m),
            Pricing.FromGross(new Money(999m, Currency.HUF), Standard, 3m), Pricing.FromGross(new Money(1000m, Currency.EUR), Standard, 3m));

        Assert.Equal(price, same);
        Assert.Equal(price.GetHashCode(), same.GetHashCode());
        Assert.NotEqual(price, other);
        Assert.NotEqual(price, euros);
        Assert.False(price.Equals(null));
    }

    [Fact]
    public void From_the_net_the_vat_is_rounded_and_the_gross_is_the_sum()
    {
        var net = new Money(95.63m, Currency.EUR);

        var price = Pricing.FromNet(net, Standard, 1m);

        Assert.Equal((121.45m, 95.63m, 25.82m), (price.Gross.Amount, price.Net.Amount, price.Vat.Amount));
    }

    [Fact]
    public void Both_given_are_kept_when_the_rate_joins_them_within_one_minor_unit()
    {
        var (gross, net) = (new Money(121.46m, Currency.EUR), new Money(95.63m, Currency.EUR));

        var price = Pricing.FromBoth(gross, net, Standard, 2m);

        Assert.Equal((121.46m, 95.63m, 25.83m), (price.Gross.Amount, price.Net.Amount, price.Vat.Amount));
        Assert.Equal(new Money(60.73m, Currency.EUR), price.GrossUnit);
    }

    [Theory]
    [InlineData("130", "95.63")]
    [InlineData("100", "120")]
    [InlineData("100", "-78.74")]
    public void Both_given_that_cannot_be_one_price_are_refused_as_unprocessable(string gross, string net)
    {
        var (given, without) = (new Money(decimal.Parse(gross, CultureInfo.InvariantCulture), Currency.EUR),
            new Money(decimal.Parse(net, CultureInfo.InvariantCulture), Currency.EUR));

        var refused = Assert.Throws<InvalidPricing>(() => Pricing.FromBoth(given, without, Standard, 1m));

        Assert.Equal((given, without), (refused.Gross, refused.Net));
    }

    [Fact]
    public void A_gross_and_a_net_of_two_currencies_are_a_conflict()
    {
        var (gross, net) = (new Money(127m, Currency.EUR), new Money(100m, Currency.HUF));

        var refused = Assert.Throws<CurrencyMismatch>(() => Pricing.FromBoth(gross, net, Standard, 1m));

        Assert.Equal(Currency.HUF, refused.Second);
    }

    [Fact]
    public void Over_no_quantity_the_unit_prices_are_zero()
    {
        var gross = new Money(127m, Currency.HUF);

        var price = Pricing.FromGross(gross, Standard, 0m);

        Assert.Equal((Money.Zero(Currency.HUF), Money.Zero(Currency.HUF)), (price.GrossUnit, price.NetUnit));
    }

    [Fact]
    public void A_rate_outside_0_to_100_is_refused()
    {
        var percent = 127m;

        var refused = Record.Exception(() => VatRate.Create(percent));

        Assert.IsAssignableFrom<UnprocessableContent>(refused);
    }
}
