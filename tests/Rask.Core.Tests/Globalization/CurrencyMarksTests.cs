using System.Globalization;
using Rask.Core.Globalization;

namespace Rask.Core.Tests.Globalization;

public sealed class CurrencyMarksTests
{
    [Theory]
    [InlineData(0, 14)]
    [InlineData(1, 9)]
    [InlineData(2, 12)]
    [InlineData(3, 11)]
    [InlineData(4, 15)]
    [InlineData(5, 8)]
    [InlineData(6, 13)]
    [InlineData(7, 10)]
    [InlineData(8, 8)]
    public void A_sign_of_letters_stands_a_space_away_from_a_negative_amount(int pattern, int spaced)
    {
        var format = new NumberFormatInfo { CurrencySymbol = "$", CurrencyNegativePattern = pattern };

        var signed = CurrencyMarks.Signed(format, "Ft");

        Assert.Equal(("Ft", spaced), (signed.CurrencySymbol, signed.CurrencyNegativePattern));
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 3)]
    [InlineData(2, 2)]
    public void A_sign_of_letters_stands_a_space_away_from_a_positive_amount(int pattern, int spaced)
    {
        var format = new NumberFormatInfo { CurrencySymbol = "$", CurrencyPositivePattern = pattern };

        var signed = CurrencyMarks.Signed(format, "Ft");

        Assert.Equal(spaced, signed.CurrencyPositivePattern);
    }

    [Fact]
    public void A_sign_that_is_no_letter_keeps_the_culture_s_patterns_and_its_own_sign_changes_nothing()
    {
        var format = new NumberFormatInfo { CurrencySymbol = "$", CurrencyPositivePattern = 1, CurrencyNegativePattern = 5 };

        var (euro, none, own) = (CurrencyMarks.Signed(format, "€"), CurrencyMarks.Signed(format, ""), CurrencyMarks.Signed(format, "$"));

        Assert.Equal((1, 5), (euro.CurrencyPositivePattern, euro.CurrencyNegativePattern));
        Assert.Equal((1, 5), (none.CurrencyPositivePattern, none.CurrencyNegativePattern));
        Assert.Same(format, own);
    }
}
