using System.Globalization;
using Rask.Core.Tests.Globalization;
using Rask.Values;

namespace Rask.Core.Tests.Values;

[Collection(CultureCollection.Name)]
public sealed class MoneyTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    [Fact]
    public void Money_keeps_its_amount_exactly_and_rounds_only_when_asked()
    {
        var price = new Money(1270m, Currency.HUF) / 3m;

        var rounded = price.Rounded();

        Assert.Equal(1270m / 3m, price.Amount);
        Assert.Equal(new Money(423.33m, Currency.HUF), rounded);
        Assert.Equal(new Money(121.46m, Currency.EUR), new Money(121.455m, Currency.EUR).Rounded());
        Assert.Equal(new Money(122m, Currency.JPY), new Money(121.5m, Currency.JPY).Rounded());
    }

    [Fact]
    public void Amounts_of_one_currency_add_subtract_and_compare()
    {
        var (a, b) = (new Money(100m, Currency.EUR), new Money(21.45m, Currency.EUR));

        var (sum, difference, times) = (a + b, a - b, b * 2m);

        Assert.Equal((121.45m, 78.55m, 42.90m), (sum.Amount, difference.Amount, times.Amount));
        Assert.True(a > b);
        Assert.Equal(new Money(-100m, Currency.EUR), -a);
        Assert.Equal(times, 2m * b);
        Assert.True(b <= a && a >= b);
        Assert.True(a <= new Money(100m, Currency.EUR) && a >= new Money(100m, Currency.EUR));
        Assert.Equal(1, a.CompareTo(null));
    }

    [Fact]
    public void Money_in_no_currency_is_refused()
    {
        Currency? none = null;

        var refused = Assert.Throws<ArgumentNullException>(() => new Money(1m, none!));

        Assert.Equal("Currency", refused.ParamName);
    }

    [Fact]
    public void Amounts_of_two_currencies_are_refused_as_a_conflict()
    {
        var (euros, forints) = (new Money(1m, Currency.EUR), new Money(1m, Currency.HUF));

        var refused = Assert.Throws<CurrencyMismatch>(() => euros + forints);

        Assert.Equal((Currency.EUR, Currency.HUF), (refused.First, refused.Second));
        Assert.Contains("EUR", refused.Sentence, StringComparison.Ordinal);
        Assert.Throws<CurrencyMismatch>(() => euros < forints);
    }

    [Fact]
    public void Money_is_written_as_the_visitor_s_language_writes_it()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu-HU");
        var space = CultureInfo.CurrentCulture.NumberFormat.CurrencyGroupSeparator;

        var (euros, forints) = (new Money(121.45m, Currency.EUR), new Money(44514m, Currency.HUF));

        Assert.Equal("121,45 €", euros.ToString());
        Assert.Equal($"44{space}514 Ft", $"{forints}");
    }

    [Fact]
    public void Money_sums_in_the_currency_named_and_none_is_zero()
    {
        Money[] prices = [new(1m, Currency.EUR), new(2.5m, Currency.EUR)];

        var (sum, none) = (prices.Sum(Currency.EUR), Array.Empty<Money>().Sum(Currency.HUF));

        Assert.Equal(new Money(3.5m, Currency.EUR), sum);
        Assert.Equal(Money.Zero(Currency.HUF), none);
    }
}
