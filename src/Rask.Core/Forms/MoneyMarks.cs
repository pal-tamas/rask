using System.Globalization;
using System.Text;

namespace Rask.Core.Forms;

// An amount as a field shows it while it is typed into: digits in groups of three, one decimal mark and at most
// so many decimals — Alpine's $money, which the runtime's data-rask-mask-money shapes as the reader types
// (rask-hooks/money.ts, maskMoney). This is the same shape for the value the server writes into the field, and the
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
        // A text that was refused is shown as it came: shaping it would leave another number in the field than the one the message is about.
        string text => NumberText.Invariant(text, _format) is { } read && DecimalsOf(read) <= Precision ? Shape(read.Replace('.', Decimals)) : text,
        decimal amount => Shape(Written(amount).Replace('.', Decimals), most: int.MaxValue),
        _ => Shape(Plain(Binding.FormatValue(value)).Replace('.', Decimals)),
    };

    // rask-hooks/money.ts writes the same when the field is left (settleMoney).
    private string Written(decimal amount) => Zeros switch
    {
        MoneyZeros.Full => Trimmed(amount.ToString("F" + Math.Max(Precision, amount.Scale).ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),
        MoneyZeros.None => amount.ToString("0.############################", CultureInfo.InvariantCulture),
        _ => Trimmed(amount.ToString(CultureInfo.InvariantCulture)),
    };

    private static int DecimalsOf(string text) => text.IndexOf('.') is var at and >= 0 ? text.Length - at - 1 : 0;

    // No zero past the precision, which is how a column pads a number; a digit that counts stays, for what is shown is what is held.
    private string Trimmed(string text)
    {
        while (DecimalsOf(text) > Precision && text[^1] is '0')
        {
            text = text[..^1];
        }

        return text.TrimEnd('.');
    }

    /// <summary>The text in the parsers' spelling — <c>"1 234,56"</c> is <c>"1234.56"</c> — or null when it is no amount, or could be two.</summary>
    /// <remarks>
    ///     A text comes as the reader typed it, in these marks, or as it was copied elsewhere (money.ts leaves such a one as it is): with another
    ///     language's marks where they can be nothing else, or with an exponent, as a spreadsheet writes one. A unit behind it is not read past: which one this field
    ///     counts in, nobody has said, and ten hectolitres are no ten litres.
    /// </remarks>
    public string? Read(string raw) => NumberText.Invariant(raw, _format) ?? NumberText.Copied(raw, _format.NumberDecimalSeparator);

    // A double the invariant culture writes with an exponent, written out.
    private static string Plain(string text) => NumberText.WrittenOut(text) ?? text;

    // maskMoney's rule, without the caret: digits, one decimal mark, Precision decimals, a leading minus. A decimal the member holds is never cut: it has
    // `most` of them, and is shown as it is.
    private string Shape(string text, int? most = null)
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
                else if (fraction.Length < (most ?? Precision))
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

        return dotted && (Precision > 0 || fraction.Length > 0) ? shaped.Append(Decimals).Append(fraction).ToString() : shaped.ToString();
    }

    public bool Equals(MoneyMarks? other) =>
        other is not null && (Decimals, Thousands, Precision, Zeros) == (other.Decimals, other.Thousands, other.Precision, other.Zeros);

    public override bool Equals(object? obj) => Equals(obj as MoneyMarks);

    public override int GetHashCode() => HashCode.Combine(Decimals, Thousands, Precision, Zeros);
}
