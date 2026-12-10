using static Rask.Values.VatChecksums;

namespace Rask.Values;

// A Hungarian account number (pénzforgalmi jelzőszám, GIRO): 16 or 24 digits, written 8-8 or 8-8-8. The first 8 are
// the bank, the branch and a check digit; the rest are the account and its check digit. Each part's digits, weighted
// 9-7-3-1 over and over, sum to a multiple of 10 (the Magyar Nemzeti Bank's rule for
// the pénzforgalmi jelzőszám).
// A 16-digit number is the 24-digit one whose last 8 are zeros — the form the IBAN holds.
internal static class HungarianGiro
{
    /// <summary>The 24-digit BBAN of a GIRO number of 16 or 24 digits whose parts hold, or null.</summary>
    public static string? Bban(string digits) =>
        digits.Length is 16 or 24 && IsDigits(digits) && Holds(digits) ? digits.PadRight(24, '0') : null;

    /// <summary>Whether the first 8 digits and the rest each sum, weighted 9-7-3-1, to a multiple of 10.</summary>
    public static bool Holds(ReadOnlySpan<char> digits) =>
        digits.Length > 8 &&
        WeightedSum(digits[..8], [9, 7, 3, 1], 10) == 0 &&
        WeightedSum(digits[8..], [9, 7, 3, 1], 10) == 0;

    /// <summary>The 24-digit BBAN as Hungarians write it: <c>11773016-11111018</c>, or 8-8-8 where the last 8 are not zeros.</summary>
    public static string Written(string bban)
    {
        if (bban.Length != 24)
        {
            return bban;
        }

        return bban.AsSpan(16).ContainsAnyExcept('0') ? $"{bban[..8]}-{bban[8..16]}-{bban[16..]}" : $"{bban[..8]}-{bban[8..16]}";
    }
}
