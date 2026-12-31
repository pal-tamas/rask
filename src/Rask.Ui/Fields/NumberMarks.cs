namespace Rask;

/// <summary>How an amount is written while it is typed: the reader's decimal mark, digits in groups of three, and as many decimals as its rule allows. Left, a price of two has them both; any other number none that is a zero at its end.</summary>
internal static class NumberMarks
{
    // No rule says how many decimals there are: as many as a decimal is typed with, so nothing the member holds is cut.
    private const int Unlimited = 10;

    private const int PriceDecimals = 2;

    /// <summary>The marks of a <c>decimal</c> member; null for any other, which the input draws by itself. A whole number has none: a year is no "2 026".</summary>
    internal static MoneyMarks? For(Type type, FieldShape? shape)
    {
        if ((Nullable.GetUnderlyingType(type) ?? type) != typeof(decimal))
        {
            return null;
        }

        // Two decimals are how a price is written, 10 000,50. More are the most a column keeps, a percent of nine: 10, not 10,000000000.
        return Of(shape?.Scale ?? Unlimited, shape?.Scale is <= PriceDecimals ? MoneyZeros.Full : MoneyZeros.None);
    }

    internal static MoneyMarks Of(int decimals, MoneyZeros zeros)
    {
        var format = FormattingCulture.Of(CultureInfo.CurrentCulture).NumberFormat;
        var mark = format.NumberDecimalSeparator[0];
        return new MoneyMarks(mark, format.NumberGroupSeparator is [var group, ..] && group != mark ? group : ' ', decimals, zeros);
    }

    /// <summary><paramref name="input" />, shown and read with <paramref name="marks" />: no step says them.</summary>
    internal static HTMLInputElement<T> On<T>(HTMLInputElement<T> input, MoneyMarks marks)
    {
        input.Money = marks;
        return input.InputMode(marks.Precision == 0 ? InputMode.Numeric : InputMode.Decimal);
    }
}
