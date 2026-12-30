using Rask.Values;

namespace Rask;

/// <summary>How an amount is written while it is typed: the reader's decimal mark, digits in groups of three, and as many decimals as its rule allows.</summary>
internal static class NumberMarks
{
    // No rule says how many decimals there are: as many as a decimal is typed with, so nothing the member holds is cut.
    private const int Unlimited = 10;

    /// <summary>The marks of a <c>decimal</c> member; null for any other, which the input draws by itself. A whole number has none: a year is no "2 026".</summary>
    internal static MoneyMarks? For(Type type, FieldShape? shape) =>
        (Nullable.GetUnderlyingType(type) ?? type) == typeof(decimal) ? Of(shape?.Scale ?? Unlimited) : null;

    internal static MoneyMarks Of(int decimals)
    {
        var format = FormattingCulture.Of(CultureInfo.CurrentCulture).NumberFormat;
        var mark = format.NumberDecimalSeparator[0];
        return new MoneyMarks(mark, format.NumberGroupSeparator is [var group, ..] && group != mark ? group : ' ', decimals);
    }

    /// <summary><paramref name="input" />, shown and read with <paramref name="marks" />: no step says them.</summary>
    internal static HTMLInputElement<T> On<T>(HTMLInputElement<T> input, MoneyMarks marks)
    {
        input.Money = marks;
        return input.InputMode(marks.Precision == 0 ? InputMode.Numeric : InputMode.Decimal);
    }

    /// <summary>The currency of the reader's country; euros where it is not known.</summary>
    internal static Currency OwnCurrency()
    {
        try
        {
            return Currency.TryOf(new RegionInfo(FormattingCulture.Of(CultureInfo.CurrentCulture).Name).ISOCurrencySymbol, out var own) ? own : Currency.EUR;
        }
        catch (ArgumentException)
        {
            return Currency.EUR;
        }
    }
}
