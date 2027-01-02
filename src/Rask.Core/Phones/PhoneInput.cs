using System.Text;

namespace Rask.Core.Phones;

/// <summary>
///     A typed phone number read down to its digits: blanks (space, tab, no-break spaces) and <c>-./()</c> dropped, a
///     leading <c>+</c> kept apart. Letters are refused, an extension (<c>x12</c>, <c>ext. 12</c>, <c>mellék 12</c>,
///     <c>#12</c>) on its own refusal.
/// </summary>
internal static class PhoneInput
{
    // More digits than this is no number of any kind (libphonenumber's longest input).
    private const int MaxDigits = 250;

    private static readonly string[] ExtensionWords = ["x", "ext", "extn", "extension", "m", "mell", "mellék"];

    /// <summary>Reads <paramref name="text" />; <see cref="PhoneRefusal.None" /> with its digits, or why it is no number.</summary>
    /// <param name="text">The number as it was typed.</param>
    /// <param name="digits">Its digits, the calling code's included, when it is read.</param>
    /// <param name="plus">Whether it begins with <c>+</c>.</param>
    public static PhoneRefusal Read(string text, out string digits, out bool plus)
    {
        var read = new StringBuilder(text.Length);
        plus = false;
        digits = string.Empty;
        var trimmed = text.AsSpan().Trim();
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (char.IsAsciiDigit(c))
            {
                read.Append(c);
            }
            else if (c == '+' && read.Length == 0 && !plus)
            {
                plus = true;
            }
            else if (!IsSeparator(c))
            {
                return read.Length > 0 && IsExtension(trimmed[i..]) ? PhoneRefusal.Extension : PhoneRefusal.Invalid;
            }
        }

        digits = read.ToString();
        return digits.Length switch
        {
            0 => PhoneRefusal.Invalid,
            > MaxDigits => PhoneRefusal.TooLong,
            _ => PhoneRefusal.None,
        };
    }

    private static bool IsSeparator(char c) =>
        c is ' ' or '\t' or ' ' or ' ' or ' ' or '-' or '.' or '/' or '(' or ')';

    // "#12", ";ext=12", ", 12", "x12", "ext. 12", "mellék 12": a mark or an extension word, then digits to the end.
    private static bool IsExtension(ReadOnlySpan<char> rest)
    {
        if (rest[0] is '#' or ';' or ',')
        {
            return true;
        }

        var word = 0;
        while (word < rest.Length && char.IsLetter(rest[word]))
        {
            word++;
        }

        if (word == 0 || !ExtensionWords.Contains(rest[..word].ToString(), StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        var number = rest[word..].TrimStart(". :=\t ");
        return !number.IsEmpty && !number.ContainsAnyExceptInRange('0', '9');
    }
}
