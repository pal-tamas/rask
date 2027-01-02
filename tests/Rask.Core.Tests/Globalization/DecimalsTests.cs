using System.Globalization;

namespace Rask.Core.Tests.Globalization;

[Collection(CultureCollection.Name)]
public sealed class DecimalsTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose() => CultureInfo.CurrentCulture = _culture;

    [Fact]
    public void A_typed_amount_is_the_decimal_it_reads_as_not_its_exact_binary_value()
    {
        var amount = 533.01;

        var exact = (decimal)amount;
        var read = amount.ToDecimal();

        Assert.Equal(533.00999999999999090505298227m, exact);
        Assert.Equal(533.01m, read);
    }

    [Fact]
    public void An_hour_and_twenty_minutes_is_fifteen_significant_digits_of_hours()
    {
        var hours = new TimeSpan(1, 20, 0).TotalHours;

        var read = hours.ToDecimal();

        Assert.Equal(1.3333333333333332593184650250m, (decimal)hours);
        Assert.Equal(1.33333333333333m, read);
    }

    [Fact]
    public void A_tenth_and_two_tenths_add_up_to_three_tenths()
    {
        var sum = 0.1 + 0.2;

        var read = sum.ToDecimal();

        Assert.Equal(0.3m, read);
    }

    [Fact]
    public void A_whole_number_has_no_decimal_places()
    {
        const double three = 3.0;

        var read = three.ToDecimal();

        Assert.Equal("3", read.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(0, read.Scale);
    }

    [Fact]
    public void Negative_zero_is_plain_zero()
    {
        const double negativeZero = -0.0;

        var read = negativeZero.ToDecimal();

        Assert.Equal(0m, read);
        Assert.False(decimal.IsNegative(read));
    }

    [Fact]
    public void A_number_too_small_for_twenty_eight_places_is_zero()
    {
        const double tiny = 1e-30;

        var read = tiny.ToDecimal();

        Assert.Equal(0m, read);
        Assert.False(decimal.IsNegative((-tiny).ToDecimal()));
    }

    [Fact]
    public void The_largest_number_a_decimal_holds_at_fifteen_digits_is_accepted()
    {
        const double largest = 7.92281625142643e28;

        var read = largest.ToDecimal();

        Assert.Equal(79228162514264300000000000000m, read);
    }

    [Fact]
    public void A_large_number_keeps_fifteen_significant_digits()
    {
        const double large = 1.2345678901234568e17;

        var read = large.ToDecimal();

        Assert.Equal(123456789012346000m, read);
    }

    [Fact]
    public void A_number_beyond_what_a_decimal_holds_overflows()
    {
        const double huge = 1e30;

        var thrown = Assert.Throws<OverflowException>(() => huge.ToDecimal());

        Assert.Equal("1E+30 is beyond what a decimal holds (±7.9e28).", thrown.Message);
    }

    [Theory]
    [InlineData(double.NaN, "NaN is not a number, so no decimal holds it.")]
    [InlineData(double.PositiveInfinity, "+∞ is no number a decimal holds.")]
    [InlineData(double.NegativeInfinity, "-∞ is no number a decimal holds.")]
    public void Not_a_number_and_the_infinities_overflow_with_a_message_naming_them(double value, string message)
    {
        decimal Read() => value.ToDecimal();

        var thrown = Assert.Throws<OverflowException>(() => Read());

        Assert.Equal(message, thrown.Message);
    }

    [Fact]
    public void The_current_culture_does_not_change_the_number()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("hu-HU");

        var read = 1234.5.ToDecimal();

        Assert.Equal(1234.5m, read);
    }

    [Fact]
    public void Reading_a_number_allocates_nothing()
    {
        _ = 533.01.ToDecimal();
        var before = GC.GetAllocatedBytesForCurrentThread();

        var read = 533.01.ToDecimal();
        var after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(533.01m, read);
        Assert.Equal(before, after);
    }
}
