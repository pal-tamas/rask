using Rask.Core.Forms;
using Rask.Values;

namespace Rask.Core.Tests.Values;

public sealed class FixedCurrenciesTests
{
    [Fact]
    public void A_form_over_an_aggregate_reads_the_currency_its_column_is_fixed_to()
    {
        FixedCurrencies.Fix(typeof(FixedBill), nameof(FixedBill.Total), Currency.EUR);

        var (total, other, unrelated) = (FixedCurrencies.Of(typeof(FixedBillForm), nameof(FixedBill.Total)),
            FixedCurrencies.Of(typeof(FixedBillForm), "Tip"), FixedCurrencies.Of(typeof(FixedCurrenciesTests), nameof(FixedBill.Total)));

        Assert.Equal(Currency.EUR, total);
        Assert.Null(other);
        Assert.Null(unrelated);
    }
}

public sealed class FixedBill
{
    public Money? Total { get; init; }
}

[FormOver(typeof(FixedBill))]
public sealed class FixedBillForm
{
    public Money? Total { get; init; }
}
