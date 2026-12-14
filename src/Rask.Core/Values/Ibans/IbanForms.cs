using System.Buffers;
using static Rask.Values.VatChecksums;

namespace Rask.Values;

// How an IBAN is written: what is typed (an IBAN in its print or electronic form, or — in Hungary — the GIRO account
// number), what is kept (the electronic form: no spaces, capitals), and the forms read off what is kept.
internal static class IbanForms
{
    // What people put between the groups — spaces and dashes of every kind — dropped.
    private static readonly SearchValues<char> Separators = SearchValues.Create(
        " \t\u00A0\u202F-\u00AD\u2010\u2011\u2012\u2013\u2014\u2015\u2212\uFE63\uFF0D");

    /// <summary>
    ///     The region an IBAN is declared with, in capitals; for none, the app's home region. "" when neither names a
    ///     country, which only means no domestic account number is read.
    /// </summary>
    public static string RegionOf(string? declared) => declared?.Trim().ToUpperInvariant() ?? TaxNumberForms.HomeRegion();

    /// <summary>
    ///     The IBAN as it is kept — <c>HU42117730161111101800000000</c> — or null when <paramref name="text" /> is none:
    ///     an IBAN of a country SWIFT's registry names, in that country's form, with check digits that hold; in
    ///     <paramref name="region" /> HU also a GIRO account number of 16 or 24 digits.
    /// </summary>
    public static string? Stored(string text, string region)
    {
        var clean = Clean(text);
        if (clean.StartsWith("IBAN", StringComparison.Ordinal) && clean.Length > 4 && char.IsAsciiLetterUpper(clean[4]))
        {
            clean = clean[4..];
        }

        if (clean.Length >= 2 && char.IsAsciiLetterUpper(clean[0]) && char.IsAsciiLetterUpper(clean[1]))
        {
            return IsIban(clean) ? clean : null;
        }

        return region is "HU" && HungarianGiro.Bban(clean) is { } bban ? WithCheckDigits("HU", bban) : null;
    }

    /// <summary>The kept IBAN's country prefix: <c>HU</c>.</summary>
    public static string CountryOf(string iban) => iban[..2];

    /// <summary>The kept IBAN's BBAN — what follows the prefix and the check digits.</summary>
    public static string BbanOf(string iban) => iban[4..];

    /// <summary>The bank identifier the registry places in the country's BBAN, or "" where it names none (0 long).</summary>
    public static string BankOf(string iban) => Part(iban, static country => (country.BankStart, country.BankLength));

    /// <summary>The branch identifier the registry places in the country's BBAN, or "" where it names none (0 long).</summary>
    public static string BranchOf(string iban) => Part(iban, static country => (country.BranchStart, country.BranchLength));

    /// <summary>
    ///     The account number as its own country writes it: a Hungarian one as its GIRO number,
    ///     <c>11773016-11111018</c> (24 digits where the last 8 are not zeros); any other as its BBAN.
    /// </summary>
    public static string Domestic(string iban) =>
        CountryOf(iban) is "HU" ? HungarianGiro.Written(BbanOf(iban)) : BbanOf(iban);

    /// <summary>The print form: groups of four, <c>HU42 1177 3016 1111 1018 0000 0000</c>.</summary>
    public static string Grouped(string iban)
    {
        var groups = (iban.Length + 3) / 4;
        return string.Create(iban.Length + Math.Max(groups - 1, 0), iban, static (span, value) =>
        {
            var at = 0;
            for (var i = 0; i < value.Length; i++)
            {
                if (i > 0 && i % 4 == 0)
                {
                    span[at++] = ' ';
                }

                span[at++] = value[i];
            }
        });
    }

    /// <summary>An IBAN of <paramref name="region" /> as a refusal shows it, in print form; Germany's where the registry names none of it.</summary>
    public static string Example(string region) => Grouped((IbanCountries.Of(region) ?? IbanCountries.Of("DE")!).Example);

    // A part of a kept IBAN's BBAN where its country's registry entry places it; a kept IBAN's country is always one.
    private static string Part(string iban, Func<IbanCountry, (int Start, int Length)> where)
    {
        var (start, length) = where(IbanCountries.Of(CountryOf(iban))!);
        return BbanOf(iban).Substring(start, length);
    }

    // A whole IBAN: a country the registry names, its length and form, check digits that hold, and — in Hungary — the
    // GIRO check digits of the account number inside it.
    private static bool IsIban(string iban)
    {
        if (IbanCountries.Of(iban[..2]) is not { } country || iban.Length != country.Length || !IsDigits(iban.AsSpan(2, 2)))
        {
            return false;
        }

        for (var i = 0; i < country.Bban.Length; i++)
        {
            var c = iban[i + 4];
            var fits = country.Bban[i] switch
            {
                'n' => char.IsAsciiDigit(c),
                'a' => char.IsAsciiLetterUpper(c),
                _ => char.IsAsciiDigit(c) || char.IsAsciiLetterUpper(c),
            };
            if (!fits)
            {
                return false;
            }
        }

        return Remainder(iban) == 1 && (country.Code is not "HU" || HungarianGiro.Holds(iban.AsSpan(4)));
    }

    // The IBAN for a country's BBAN: the check digits that make it hold, 98 less the remainder with 00 in their place.
    private static string WithCheckDigits(string country, string bban)
    {
        var check = 98 - Remainder(country + "00" + bban);
        return country + check.ToString("00", System.Globalization.CultureInfo.InvariantCulture) + bban;
    }

    // ISO 13616's check: the first four characters moved to the end, each letter as two digits (A is 10), modulo 97.
    private static int Remainder(string iban)
    {
        var remainder = 0;
        for (var i = 0; i < iban.Length; i++)
        {
            var c = iban[(i + 4) % iban.Length];
            remainder = char.IsAsciiDigit(c)
                ? ((remainder * 10) + (c - '0')) % 97
                : ((remainder * 100) + (c - 'A' + 10)) % 97;
        }

        return remainder;
    }

    private static string Clean(string text)
    {
        if (text.AsSpan().IndexOfAny(Separators) < 0)
        {
            return text.ToUpperInvariant();
        }

        var kept = new System.Text.StringBuilder(text.Length);
        foreach (var c in text.Where(static c => !Separators.Contains(c)))
        {
            kept.Append(char.ToUpperInvariant(c));
        }

        return kept.ToString();
    }
}
