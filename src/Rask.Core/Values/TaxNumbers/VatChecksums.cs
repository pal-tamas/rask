// Ported from stdnum-js 1.17.5 (src/util/checksum.ts, src/util/iso7064.ts, src/util/isValidDate.ts),
// Copyright (c) 2020 David Koblas, MIT licence: see THIRD-PARTY-NOTICES.txt at the repository root (packed into the Rask package).

namespace Rask.Values;

// The check-digit sums the EU VAT number rules (VatNumbers) share.
internal static class VatChecksums
{
    private const string Alphanumeric = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ";

    /// <summary>Whether every character is an ASCII digit (and there is at least one).</summary>
    public static bool IsDigits(ReadOnlySpan<char> text) => !text.IsEmpty && !text.ContainsAnyExceptInRange('0', '9');

    /// <summary>The ASCII digit at <paramref name="index" /> as a number.</summary>
    public static int Digit(ReadOnlySpan<char> text, int index) => text[index] - '0';

    /// <summary>The digits as a whole number; the caller has checked they are digits and fit.</summary>
    public static long Number(ReadOnlySpan<char> digits)
    {
        long number = 0;
        foreach (var c in digits)
        {
            number = (number * 10) + (c - '0');
        }

        return number;
    }

    /// <summary>
    ///     The sum of each character's value (its place in 0-9A-Z) times its weight, the weights repeating, modulo
    ///     <paramref name="modulus" /> — a negative weight counted as Python counts it, never below 0.
    /// </summary>
    public static int WeightedSum(ReadOnlySpan<char> text, ReadOnlySpan<int> weights, int modulus)
    {
        var sum = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var weighted = Alphanumeric.IndexOf(text[i], StringComparison.Ordinal) * weights[i % weights.Length];
            sum = (sum + (((weighted % modulus) + modulus) % modulus)) % modulus;
        }

        return sum;
    }

    /// <summary>Whether the digits pass the Luhn check: every second from the right doubled, the sum a multiple of 10.</summary>
    public static bool Luhn(ReadOnlySpan<char> digits) => LuhnSum(digits) % 10 == 0;

    /// <summary>The Luhn sum of the digits modulo 10, the rightmost not doubled.</summary>
    public static int LuhnSum(ReadOnlySpan<char> digits)
    {
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var value = digits[digits.Length - 1 - i] - '0';
            if (i % 2 == 1)
            {
                value *= 2;
                value = (value / 10) + (value % 10);
            }

            sum += value;
        }

        return sum % 10;
    }

    /// <summary>The Luhn check digit the digits are completed with.</summary>
    public static int LuhnDigit(ReadOnlySpan<char> digits)
    {
        Span<char> completed = stackalloc char[digits.Length + 1];
        digits.CopyTo(completed);
        completed[^1] = '0';
        return (10 - LuhnSum(completed)) % 10;
    }

    /// <summary>ISO 7064 Mod 11, 10 over the digits: whether they end in the right check digit.</summary>
    public static bool Mod11Mod10(ReadOnlySpan<char> digits)
    {
        var check = 5;
        foreach (var c in digits)
        {
            check = (((check == 0 ? 10 : check) * 2 % 11) + (c - '0')) % 10;
        }

        return check == 1;
    }

    /// <summary>ISO 7064 Mod 97, 10: the characters (0-9A-Z, a letter as its two-digit place) modulo 97 is 1.</summary>
    public static bool Mod97(ReadOnlySpan<char> text)
    {
        var remainder = 0;
        foreach (var c in text)
        {
            var value = Alphanumeric.IndexOf(c, StringComparison.Ordinal);
            if (value < 0)
            {
                return false;
            }

            remainder = value < 10 ? ((remainder * 10) + value) % 97 : ((remainder * 100) + value) % 97;
        }

        return remainder == 1;
    }

    /// <summary>Whether year, month and day name a day that is, and that is not after today (a birth date).</summary>
    public static bool IsPastDay(int year, int month, int day) =>
        year is >= 1 and <= 9999 && month is >= 1 and <= 12 && day >= 1 && day <= DateTime.DaysInMonth(year, month) &&
        new DateOnly(year, month, day) <= Clock.Today;
}
