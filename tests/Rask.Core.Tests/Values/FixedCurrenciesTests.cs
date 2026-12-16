using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed class FixedCurrenciesTests
{
    [Fact]
    public void A_field_over_an_aggregate_or_a_type_derived_from_it_reads_the_currency_its_column_is_fixed_to()
    {
        FixedCurrencies.Fix(typeof(FixedBill), nameof(FixedBill.Total), Currency.EUR);

        var (total, derived, other, unrelated) = (FixedCurrencies.Of(typeof(FixedBill), nameof(FixedBill.Total)),
            FixedCurrencies.Of(typeof(FixedTippedBill), nameof(FixedBill.Total)), FixedCurrencies.Of(typeof(FixedBill), "Tip"),
            FixedCurrencies.Of(typeof(FixedCurrenciesTests), nameof(FixedBill.Total)));

        Assert.Equal(Currency.EUR, total);
        Assert.Equal(Currency.EUR, derived);
        Assert.Null(other);
        Assert.Null(unrelated);
    }
}

public class FixedBill
{
    public Money? Total { get; init; }
}

public sealed class FixedTippedBill : FixedBill
{
    public Money? Tip { get; init; }
}
