using System.Buffers;
using System.Globalization;
using System.Text;
using Rask.Core.Globalization;

namespace Rask.Core.Forms;

// The text of a number as a bound field receives it, made into the one spelling the parsers read: digits, a
// dot for the fraction.
//
// A number input always sends that spelling, whatever the reader typed and in whatever language — "12,5" in a
// Hungarian browser arrives as "12.5" — so text made of digits, a sign, a dot and an exponent is left exactly
// as it is, in every culture. Anything else was typed into a TEXT field (or written by hand into a frame), and
// is the reader's own spelling: read in their culture, with its decimal separator and its groups of three.
// The parsers must never be shown it as it is: to them a comma is a separator of thousands wherever it stands,
// and "12,5" is one hundred and twenty-five.
internal static class NumberText
{
    private static readonly SearchValues<char> Plain = SearchValues.Create("0123456789+-.eE");
    private static readonly SearchValues<char> Digits = SearchValues.Create("0123456789");

    /// <summary>The number in the parsers' spelling, or null when the text is no number in the reader's culture.</summary>
    internal static string? Invariant(string raw) =>
        raw.AsSpan().ContainsAnyExcept(Plain) ? Invariant(raw, RaskCulture.Current.NumberFormat) : raw;

    /// <inheritdoc cref="Invariant(string)" />
    internal static string? Invariant(string raw, NumberFormatInfo format)
    {
        var text = Pointed(raw, format.NumberDecimalSeparator, format.NumberGroupSeparator).AsSpan().Trim();
        var negative = text.StartsWith("-", StringComparison.Ordinal) || text.StartsWith(Minus, StringComparison.Ordinal);
        if (negative || text.StartsWith("+", StringComparison.Ordinal))
        {
            text = text[1..];
        }

        var point = text.IndexOf(format.NumberDecimalSeparator, StringComparison.Ordinal);
        var fraction = point < 0 ? default : text[(point + format.NumberDecimalSeparator.Length)..];
        if (point >= 0 && (fraction.IsEmpty || fraction.ContainsAnyExcept(Digits)))
        {
            return null;
        }

        // ",5" is a half.
        var digits = point < 0 ? text : text[..point];
        var whole = point is 0 ? "0" : Ungrouped(digits, format.NumberGroupSeparator);
        if (whole is null)
        {
            return null;
        }

        return string.Concat(negative ? "-" : string.Empty, whole, point < 0 ? string.Empty : ".", fraction);
    }

    /// <summary>
    ///     The text with the reader's own decimal mark for a dot that can be nothing else: the one dot of a text without the mark, where a dot groups no
    ///     thousands. The number pad has a dot, and 12.5 is not 125.
    /// </summary>
    /// <remarks>So 1.234 is 1,234 there, one and a bit; 1.234,56 and 1.234.567 are as a German writes them, and keep their dots.</remarks>
    // rask-hooks/money.ts does the same as it is typed or pasted (maskMoney).
    internal static string Pointed(string text, string mark, string thousands) =>
        mark is not "." && thousands is not "." && !text.Contains(mark, StringComparison.Ordinal) && text.AsSpan().Count('.') == 1
            ? text.Replace(".", mark, StringComparison.Ordinal)
            : text;

    /// <summary>
    ///     A number copied from elsewhere, in marks that are not the reader's, in the parsers' spelling; null where it is none, or could be read as two.
    /// </summary>
    /// <remarks>
    ///     What stands last of two different marks is the decimal one: <c>1,234,567.89</c> and <c>1.234.567,89</c>. A mark that comes more than once groups
    ///     thousands, and so do a space and an apostrophe. One comma alone, <c>12,5</c> where a comma groups, could be either, and is none.
    /// </remarks>
    internal static string? Copied(string raw, string mark)
    {
        var text = raw.Trim().Replace(Minus, "-", StringComparison.Ordinal);
        // 1,5E+05: an exponent leaves no doubt what the number is; before it stands the reader's mark, or the dot all programs write.
        if (text.AsSpan().ContainsAny('e', 'E'))
        {
            return WrittenOut(text.Replace(mark, ".", StringComparison.Ordinal));
        }

        var (dot, comma) = (text.LastIndexOf('.'), text.LastIndexOf(','));
        var spaced = text.Any(static c => IsSpace(c) || IsApostrophe(c));
        var last = Math.Max(dot, comma);
        // The mark before the decimals: the last of two kinds, or the only one where something else groups.
        var hasDecimals = last >= 0 && text.IndexOf(text[last], StringComparison.Ordinal) == last && ((dot >= 0 && comma >= 0) || spaced);
        if (!hasDecimals && !spaced && text.Count(static c => c is '.' or ',') < 2)
        {
            return null;
        }

        var fraction = hasDecimals ? text[(last + 1)..] : string.Empty;
        var negative = text.StartsWith('-');
        var groups = string.Concat((hasDecimals ? text[..last] : text)[(negative ? 1 : 0)..].Select(static c => IsSpace(c) || IsApostrophe(c) || c is '.' or ',' ? ' ' : c));
        if (Ungrouped(groups, " ") is not { } whole || fraction.AsSpan().ContainsAnyExcept(Digits) || (hasDecimals && fraction.Length == 0))
        {
            return null;
        }

        return string.Concat(negative ? "-" : string.Empty, whole, hasDecimals ? "." : string.Empty, fraction);
    }

    // What a spreadsheet and a typesetter write before a negative number.
    private const string Minus = "\u2212";

    /// <summary>A number written with an exponent, written out: <c>1e3</c> is <c>1000</c>. Null for anything else.</summary>
    internal static string? WrittenOut(string text) =>
        text.AsSpan().ContainsAny('e', 'E') && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : null;

    // Digits alone, or groups of three after a first group of one to three: "1 234 567". A separator anywhere
    // else — "12,5" where the comma groups — is not this number written differently, it is no number.
    private static string? Ungrouped(ReadOnlySpan<char> whole, string separator)
    {
        var digits = new StringBuilder(whole.Length);
        var (group, groups) = (0, 0);
        foreach (var c in whole)
        {
            if (char.IsAsciiDigit(c))
            {
                digits.Append(c);
                group++;
                continue;
            }

            if (!Separates(c, separator) || group == 0 || (groups == 0 ? group > 3 : group != 3))
            {
                return null;
            }

            groups++;
            group = 0;
        }

        return group > 0 && (groups == 0 || group == 3) ? digits.ToString() : null;
    }

    // A culture that groups with a space writes a no-break one; a reader types the one on the keyboard.
    private static bool Separates(char c, string separator) =>
        separator.Length == 1 && (c == separator[0] || (IsSpace(c) && IsSpace(separator[0])));

    private static bool IsApostrophe(char c) => c is '\'' or '\u2019';

    private static bool IsSpace(char c) => c is ' ' or ' ' or ' ';
}
