using System.Globalization;
using System.Text;

namespace Rask.Core.Forms;

// An amount as a field shows it while it is typed into: digits in groups of three, one decimal mark and at most
// so many decimals — Alpine's $money, which the runtime's data-rask-mask-money shapes as the reader types
// (rask-hooks/mask.ts, maskMoney). This is the same shape for the value the server writes into the field, and the
// way back: the text read with these marks, whatever the reader's culture says a comma is.
// Equal to the same marks made by another render: a field's handler closes over them, and an event that arrives from the page
// before is matched by what its handler reads (HandlerSameness).
internal sealed class MoneyMarks : IFieldNumbers, IEquatable<MoneyMarks>
{
    private readonly NumberFormatInfo _format;

    internal MoneyMarks(char decimals, char thousands, int precision, MoneyZeros zeros = MoneyZeros.AsHeld)
    {
        (Decimals, Thousands, Precision, Zeros) = (decimals, thousands, precision, zeros);
        _format = new NumberFormatInfo
        {
            NumberDecimalSeparator = decimals.ToString(),
            NumberGroupSeparator = thousands.ToString(),
        };
    }

    internal char Decimals { get; }

    internal char Thousands { get; }

    internal int Precision { get; }

    /// <summary>What becomes of the zeros at an amount's end once the reader has left the field, and as it is first drawn.</summary>
    internal MoneyZeros Zeros { get; }

    /// <summary>The marks as the runtime reads them: <c>".,2"</c>.</summary>
    internal string Attribute => string.Concat(Decimals.ToString(), Thousands.ToString(), Precision.ToString(CultureInfo.InvariantCulture), Zeros switch { MoneyZeros.Full => "=", MoneyZeros.None => "-", _ => "" });

    /// <summary>The value as the field shows it: <c>1234.56m</c> is <c>"1,234.56"</c>.</summary>
    /// <remarks>An amount keeps its scale up to <see cref="Precision" /> — 12.50 is "12.50" — where any other bound decimal drops its trailing zeros.</remarks>
    public string Show(object? value) => value switch
    {
        null => string.Empty,
        string text => Shape(NumberText.Pointed(text, _format.NumberDecimalSeparator, _format.NumberGroupSeparator)),
        decimal amount => Shape(Written(amount).Replace('.', Decimals)),
        _ => Shape(Plain(Binding.FormatValue(value)).Replace('.', Decimals)),
    };

    /// <summary>The text in the parsers' spelling — <c>"1 234,56"</c> is <c>"1234.56"</c> — or null when it is no amount.</summary>
    // rask-hooks/mask.ts writes the same when the field is left (settleMoney).
    private string Written(decimal amount) => Zeros switch
    {
        MoneyZeros.Full => amount.ToString("F" + Math.Max(Precision, amount.Scale).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture),
        MoneyZeros.None => amount.ToString("0.############################", CultureInfo.InvariantCulture),
        _ => amount.ToString(CultureInfo.InvariantCulture),
    };

    public string? Read(string raw) => NumberText.Invariant(raw, _format);

    // A double the invariant culture writes with an exponent, written out.
    private static string Plain(string text) => NumberText.WrittenOut(text) ?? text;

    // maskMoney's rule, without the caret: digits, one decimal mark, Precision decimals, a leading minus.
    private string Shape(string text)
    {
        var whole = new StringBuilder(text.Length);
        var fraction = new StringBuilder(Precision);
        var dotted = false;
        foreach (var c in text)
        {
            if (char.IsAsciiDigit(c))
            {
                if (!dotted)
                {
                    whole.Append(c);
                }
                else if (fraction.Length < Precision)
                {
                    fraction.Append(c);
                }
            }
            else if (c == Decimals)
            {
                dotted = true;
            }
        }

        var shaped = new StringBuilder(text.Length + (whole.Length / 3));
        if (text.AsSpan().TrimStart().StartsWith("-", StringComparison.Ordinal))
        {
            shaped.Append('-');
        }

        for (var i = 0; i < whole.Length; i++)
        {
            if (i > 0 && (whole.Length - i) % 3 == 0)
            {
                shaped.Append(Thousands);
            }

            shaped.Append(whole[i]);
        }

        return dotted && Precision > 0 ? shaped.Append(Decimals).Append(fraction).ToString() : shaped.ToString();
    }

    public bool Equals(MoneyMarks? other) =>
        other is not null && (Decimals, Thousands, Precision, Zeros) == (other.Decimals, other.Thousands, other.Precision, other.Zeros);

    public override bool Equals(object? obj) => Equals(obj as MoneyMarks);

    public override int GetHashCode() => HashCode.Combine(Decimals, Thousands, Precision, Zeros);
}
