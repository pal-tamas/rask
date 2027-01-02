using static Rask.Values.VatChecksums;

namespace Rask.Values;

// A Hungarian tax number (adószám): the 8-digit törzsszám whose last digit checks the rest (weights 9-7-3-1, the
// community VAT number stdnum-js calls ANUM), then on the full 11-digit form the ÁFA code (1-5) and the code of the
// tax directorate (területi kód) that keeps the taxpayer.
internal static class HungarianTaxNumbers
{
    /// <summary>The digits of a Hungarian tax number — 8 (the törzsszám) or 11 (the full adószám) — or null when it is none.</summary>
    /// <param name="number">The national part: no separators, no <c>HU</c>.</param>
    public static string? Compact(string number) =>
        number.Length is 8 or 11 && IsDigits(number) && IsTaxpayer(number.AsSpan(0, 8)) &&
        (number.Length == 8 || (number[8] is >= '1' and <= '5' && IsDirectorate((int)Number(number.AsSpan(9, 2)))))
            ? number
            : null;

    /// <summary>The 11 digits as Hungarians write them, <c>12345676-2-41</c>; any other length as it is.</summary>
    public static string Domestic(string digits) => digits.Length == 11 ? digits[..8] + "-" + digits[8..9] + "-" + digits[9..] : digits;

    // The törzsszám's 8th digit: the weighted sum of all 8 is a multiple of 10.
    private static bool IsTaxpayer(ReadOnlySpan<char> core) => WeightedSum(core, [9, 7, 3, 1], 10) == 0;

    // The területi kód: 02-20 the county directorates (Baranya 02 … Zala 20, in the alphabetical order of the
    // counties), 22-40 the same counties' second series (Baranya 22 … Zala 40), 41-43 the Budapest directorates
    // (North, East, South), 44 the large taxpayers' directorate (Kiemelt Adózók Adóigazgatósága) and 51 the priority
    // cases' (Kiemelt Ügyek Adóigazgatósága, which also keeps foreign taxpayers). NAV publishes no code table of its
    // own that could be cited here (nav.gov.hu was searched on 2026-12-10); the list is the one the Hungarian trade
    // press repeats from NAV's numbering, e.g. https://www.cegtalalo.hu/hirek/ezt-erdemes-tudni-az-adoszamrol
    // (2023-10-20). 01, 21 and 45-50 are no directorate's; neither is anything above 51.
    private static bool IsDirectorate(int code) => code is (>= 2 and <= 20) or (>= 22 and <= 44) or 51;
}
