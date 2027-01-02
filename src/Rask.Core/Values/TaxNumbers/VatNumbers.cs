// Ported from stdnum-js 1.17.5 (src/<country>/<vat module>.ts, the modules its `euVat` table names),
// Copyright (c) 2020 David Koblas, MIT licence: see THIRD-PARTY-NOTICES.txt at the repository root (packed into the Rask package).

using System.Buffers;
using static Rask.Values.VatChecksums;

namespace Rask.Values;

// The VAT identification number of each EU-27 member state other than Hungary (HungarianTaxNumbers), and of Northern
// Ireland (XI, in the EU VAT area under the Windsor Framework): its form and its check digits, as stdnum-js checks
// them (XI as the member states' published construction rules give it). Each rule is handed the national part — separators gone, capitals,
// the country's prefix cut off — and answers it compacted, or null when it is no such number.
internal static class VatNumbers
{
    private const string IrishLetters = "WABCDEFGHIJKLMNOPQRSTUV";
    private static readonly SearchValues<char> IrishCheckLetters = SearchValues.Create(IrishLetters);

    /// <summary>The compacted national part of a VAT number of <paramref name="country" />, or null when it is none.</summary>
    /// <param name="country">The ISO 3166-1 code of an EU-27 member state other than HU (Greece is GR), or XI.</param>
    /// <param name="number">The national part: no separators, in capitals, no country prefix.</param>
    public static string? Compact(string country, string number) =>
        country switch
        {
            "AT" => Austria(number),
            "BE" => Belgium(number),
            "BG" => Bulgaria(number),
            "CY" => Cyprus(number),
            "CZ" => Czechia(number),
            "DE" => Germany(number),
            "DK" => Denmark(number),
            "EE" => Estonia(number),
            "ES" => Spain(number),
            "FI" => Finland(number),
            "FR" => France(number),
            "GR" => Greece(number),
            "HR" => Croatia(number),
            "IE" => Ireland(number),
            "IT" => Italy(number),
            "LT" => Lithuania(number),
            "LU" => Luxembourg(number),
            "LV" => Latvia(number),
            "MT" => Malta(number),
            "NL" => Netherlands(number),
            "PL" => Poland(number),
            "PT" => Portugal(number),
            "RO" => Romania(number),
            "SE" => Sweden(number),
            "SI" => Slovenia(number),
            "SK" => Slovakia(number),
            "XI" => NorthernIreland(number),
            _ => null,
        };

    // at/uid: U and 8 digits, the last a Luhn-based check digit.
    private static string? Austria(string n) =>
        n.Length == 9 && n[0] == 'U' && IsDigits(n.AsSpan(1)) && (16 - LuhnSum(n.AsSpan(1, 7))) % 10 == Digit(n, 8) ? n : null;

    // be/vat: 10 digits starting 0 or 1 (a 9-digit one gains its 0), the last two 97 minus the rest modulo 97.
    private static string? Belgium(string n)
    {
        if (n.StartsWith("(0)", StringComparison.Ordinal))
        {
            n = "0" + n[3..];
        }

        if (n.Length == 9)
        {
            n = "0" + n;
        }

        return n.Length == 10 && IsDigits(n) && n[0] is '0' or '1' && 97 - (Number(n.AsSpan(0, 8)) % 97) == Number(n.AsSpan(8)) ? n : null;
    }

    // bg/vat: 9 digits for a legal entity (weighted, mod 11), 10 for a person.
    private static string? Bulgaria(string n)
    {
        if (n.Length is not (9 or 10) || !IsDigits(n))
        {
            return null;
        }

        if (n.Length == 10)
        {
            return n;
        }

        var sum = WeightedSum(n.AsSpan(0, 8), [1, 2, 3, 4, 5, 6, 7, 8], 11);
        if (sum == 10)
        {
            sum = WeightedSum(n.AsSpan(0, 8), [3, 4, 5, 6, 7, 8, 9, 10], 11);
        }

        return sum % 10 == Digit(n, 8) ? n : null;
    }

    // cy/vat: 8 digits (never starting 12) and a check letter.
    private static string? Cyprus(string n)
    {
        ReadOnlySpan<int> weights = [1, 0, 5, 7, 9, 13, 15, 17, 19, 21];
        if (n.Length != 9 || !IsDigits(n.AsSpan(0, 8)) || n[8] is < 'A' or > 'Z' || n.StartsWith("12", StringComparison.Ordinal))
        {
            return null;
        }

        var sum = 0;
        for (var i = 0; i < 8; i++)
        {
            sum += i % 2 == 0 ? weights[Digit(n, i)] : Digit(n, i);
        }

        return (char)('A' + (sum % 26)) == n[8] ? n : null;
    }

    // cz/dic: 8 digits for a legal entity, 9 starting 6 for a special one, else a birth number (rodné číslo).
    private static string? Czechia(string n)
    {
        if (n.Length is not (8 or 9 or 10) || !IsDigits(n))
        {
            return null;
        }

        if (n.Length == 8)
        {
            var v = (11 - WeightedSum(n.AsSpan(0, 7), [8, 7, 6, 5, 4, 3, 2], 11)) % 11;
            var check = v == 0 ? 1 : v % 10;
            return n[0] != '9' && check == Digit(n, 7) ? n : null;
        }

        if (n.Length == 9 && n[0] == '6')
        {
            var sum = WeightedSum(n.AsSpan(1, 7), [8, 7, 6, 5, 4, 3, 2], 11);
            var digit = (((8 - ((10 - sum) % 11)) % 10) + 10) % 10;
            return digit == Digit(n, 8) ? n : null;
        }

        return CzechBirthNumber(n) ? n : null;
    }

    // cz/rc: YYMMDD (the month +50 for a woman, +20 when the day's numbers ran out), then 3 or 4 digits.
    private static bool CzechBirthNumber(string n)
    {
        var month = (int)Number(n.AsSpan(2, 2)) % 50 % 20;
        var year = (int)Number(n.AsSpan(0, 2)) + 1900;
        if (n.Length == 9)
        {
            if (year >= 1980)
            {
                year -= 100;
            }

            if (year > 1953)
            {
                return false;
            }
        }
        else if (year < 1954)
        {
            year += 100;
        }

        if (!IsPastDay(year, month, (int)Number(n.AsSpan(4, 2))))
        {
            return false;
        }

        return n.Length == 9 || Number(n.AsSpan(0, 9)) % 11 % (year < 1985 ? 10 : 11) == Digit(n, 9);
    }

    // de/vat: 9 digits, not starting 0, ISO 7064 Mod 11, 10.
    private static string? Germany(string n) => n.Length == 9 && IsDigits(n) && n[0] != '0' && Mod11Mod10(n) ? n : null;

    // dk/cvr: 8 digits, not starting 0, weighted mod 11.
    private static string? Denmark(string n) =>
        n.Length == 8 && IsDigits(n) && n[0] != '0' &&
        (11 - WeightedSum(n.AsSpan(0, 7), [2, 7, 6, 5, 4, 3, 2], 11)) % 11 == Digit(n, 7)
            ? n
            : null;

    // ee/kmkr: 9 digits, weighted 3-7-1 mod 10.
    private static string? Estonia(string n) =>
        n.Length == 9 && IsDigits(n) && (10 - WeightedSum(n.AsSpan(0, 8), [3, 7, 1], 10)) % 10 == Digit(n, 8) ? n : null;

    // es/nif: a DNI (8 digits and a letter), an NIE (X, Y or Z, 7 digits and a letter), a K/L/M number, or a CIF.
    private static string? Spain(string n)
    {
        const string DniLetters = "TRWAGMYFPDXBNJZSQVHLCKE";
        if (n.Length != 9)
        {
            return null;
        }

        if (n[0] is 'K' or 'L' or 'M')
        {
            return IsDigits(n.AsSpan(1, 7)) && DniLetters[(int)(Number(n.AsSpan(1, 7)) % 23)] == n[8] ? n : null;
        }

        if (char.IsAsciiDigit(n[0]))
        {
            return IsDigits(n.AsSpan(0, 8)) && DniLetters[(int)(Number(n.AsSpan(0, 8)) % 23)] == n[8] ? n : null;
        }

        if (n[0] is 'X' or 'Y' or 'Z')
        {
            return IsDigits(n.AsSpan(1, 7)) && !char.IsAsciiDigit(n[8]) &&
                   DniLetters[(int)((((n[0] - 'X') * 10_000_000L) + Number(n.AsSpan(1, 7))) % 23)] == n[8]
                ? n
                : null;
        }

        return SpanishCompany(n) ? n : null;
    }

    // es/cif: an entity type letter, 7 digits, and a check digit or its letter.
    private static bool SpanishCompany(string n)
    {
        const string Letters = "JABCDEFGHI";
        if (!IsDigits(n.AsSpan(1, 7)) || !"ABCDEFGHJNPQRSUVW".Contains(n[0], StringComparison.Ordinal) ||
            !(char.IsAsciiDigit(n[8]) || Letters.Contains(n[8], StringComparison.Ordinal)))
        {
            return false;
        }

        var check = LuhnDigit(n.AsSpan(1, 7));
        return n[8] == Letters[check] || n[8] - '0' == check;
    }

    // fi/alv: 8 digits, weighted mod 11.
    private static string? Finland(string n) =>
        n.Length == 8 && IsDigits(n) && WeightedSum(n, [7, 9, 10, 5, 8, 4, 2, 1], 11) == 0 ? n : null;

    // fr/tva: two check characters and a SIREN (9 digits, Luhn — Monaco's 000… excepted).
    private static string? France(string n)
    {
        const string Alphabet = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
        if (n.Length != 11 || !IsDigits(n.AsSpan(2)))
        {
            return null;
        }

        var c0 = Alphabet.IndexOf(n[0], StringComparison.Ordinal);
        var c1 = Alphabet.IndexOf(n[1], StringComparison.Ordinal);
        if (c0 < 0 || c1 < 0 || (n.AsSpan(2, 3) is not "000" && !Luhn(n.AsSpan(2))))
        {
            return null;
        }

        var siren = Number(n.AsSpan(2));
        if (c0 < 10 && c1 < 10)
        {
            return (12 + (3 * (siren % 97))) % 97 == (c0 * 10) + c1 ? n : null;
        }

        var value = c0 < 10 ? (c0 * 24) + c1 - 10 : (c0 * 34) + c1 - 100;
        return (siren + 1 + (value / 11)) % 11 == value % 11 ? n : null;
    }

    // gr/vat: 9 digits (an old 8-digit one gains a leading 0), a doubling sum mod 11.
    private static string? Greece(string n)
    {
        if (n.Length == 8)
        {
            n = "0" + n;
        }

        if (n.Length != 9 || !IsDigits(n))
        {
            return null;
        }

        long sum = 0;
        for (var i = 0; i < 8; i++)
        {
            sum = (sum * 2) + Digit(n, i);
        }

        return sum * 2 % 11 % 10 == Digit(n, 8) ? n : null;
    }

    // hr/oib: 11 digits, ISO 7064 Mod 11, 10.
    private static string? Croatia(string n) => n.Length == 11 && IsDigits(n) && Mod11Mod10(n) ? n : null;

    // ie/vat: 7 digits and one or two letters, or the old form with a letter (or + or *) second.
    private static string? Ireland(string n)
    {
        const string Alphabet = IrishLetters;
        if (n.Length is not (8 or 9) || !char.IsAsciiDigit(n[0]) || !IsDigits(n.AsSpan(2, 5)) ||
            n.AsSpan(7).ContainsAnyExcept(IrishCheckLetters))
        {
            return null;
        }

        if (IsDigits(n.AsSpan(0, 7)))
        {
            return n[7] == IrishCheck(n[..7] + n[8..], Alphabet) ? n : null;
        }

        return n[1] is (>= 'A' and <= 'Z') or '+' or '*' && n[7] == IrishCheck(n.Substring(2, 5) + n[0], Alphabet) ? n : null;
    }

    private static char IrishCheck(string value, string alphabet)
    {
        value = value.PadLeft(7, '0');
        var sum = 0;
        for (var i = 0; i < 7; i++)
        {
            sum += (8 - i) * Digit(value, i);
        }

        if (value.Length == 8)
        {
            sum += 9 * alphabet.IndexOf(value[7], StringComparison.Ordinal);
        }

        return alphabet[sum % 23];
    }

    // it/iva: 11 digits, a province code 001-100 (or 120, 121, 888, 999), Luhn.
    private static string? Italy(string n)
    {
        if (n.Length != 11 || !IsDigits(n))
        {
            return null;
        }

        var office = Number(n.AsSpan(7, 3));
        return (office is >= 1 and <= 100 or 120 or 121 or 888 or 999) && Luhn(n) ? n : null;
    }

    // lt/pvm: 9 digits (the 8th a 1) or 12 (the 11th a 1), the Estonian personal-code check.
    private static string? Lithuania(string n)
    {
        if (n.Length is not (9 or 12) || !IsDigits(n) || n[n.Length - 2] != '1')
        {
            return null;
        }

        var front = n.AsSpan(0, n.Length - 1);
        var sum = WeightedSum(front, [1, 2, 3, 4, 5, 6, 7, 8, 9, 1, 2, 3, 4, 5, 6], 11);
        if (sum == 10)
        {
            sum = WeightedSum(front, [3, 4, 5, 6, 7, 8, 9, 1, 2, 3, 4, 5, 6, 7, 8, 9], 11);
        }

        return sum % 10 == Digit(n, n.Length - 1) ? n : null;
    }

    // lu/tva: 8 digits, the last two the rest modulo 89.
    private static string? Luxembourg(string n) =>
        n.Length == 8 && IsDigits(n) && Number(n.AsSpan(0, 6)) % 89 == Number(n.AsSpan(6)) ? n : null;

    // lv/pvn: 11 digits — a person's code (a birth date, or 32… since 2017) or a legal entity's.
    private static string? Latvia(string n)
    {
        if (n.Length != 11 || !IsDigits(n))
        {
            return null;
        }

        if (n[0] > '3')
        {
            return WeightedSum(n, [9, 1, 4, 8, 3, 10, 2, 5, 7, 6, 1], 11) == 3 ? n : null;
        }

        if (!n.StartsWith("32", StringComparison.Ordinal) &&
            !IsPastDay(((18 + Digit(n, 6)) * 100) + (int)Number(n.AsSpan(4, 2)), (int)Number(n.AsSpan(2, 2)), (int)Number(n.AsSpan(0, 2))))
        {
            return null;
        }

        var sum = 1 + WeightedSum(n.AsSpan(0, 10), [10, 5, 8, 4, 2, 1, 6, 3, 7, 9], 11);
        return sum % 11 % 10 == Digit(n, 10) ? n : null;
    }

    // mt/vat: 8 digits, not starting 0, weighted mod 37.
    private static string? Malta(string n) =>
        n.Length == 8 && IsDigits(n) && n[0] != '0' && WeightedSum(n, [3, 4, 6, 7, 8, 9, 10, 1], 37) == 0 ? n : null;

    // nl/btw: 9 digits, B and 2 digits; the 9 pass the eleven-test, or the whole the Mod 97 of the 2020 numbers.
    private static string? Netherlands(string n)
    {
        n = (n.Length >= 3 ? n[..^3] : "").PadLeft(9, '0') + (n.Length >= 3 ? n[^3..] : n);
        if (n.Length != 12 || !IsDigits(n.AsSpan(0, 9)) || !IsDigits(n.AsSpan(10)) || n[9] != 'B' ||
            Number(n.AsSpan(0, 9)) == 0 || Number(n.AsSpan(10)) == 0)
        {
            return null;
        }

        return WeightedSum(n.AsSpan(0, 9), [9, 8, 7, 6, 5, 4, 3, 2, -1], 11) == 0 || Mod97("NL" + n) ? n : null;
    }

    // pl/nip: 10 digits, weighted mod 11.
    private static string? Poland(string n) =>
        n.Length == 10 && IsDigits(n) && WeightedSum(n, [6, 5, 7, 2, 3, 4, 5, 6, 7, -1], 11) == 0 ? n : null;

    // pt/nif: 9 digits, not starting 0, weighted mod 11.
    private static string? Portugal(string n) =>
        n.Length == 9 && IsDigits(n) && n[0] != '0' &&
        (11 - WeightedSum(n.AsSpan(0, 8), [9, 8, 7, 6, 5, 4, 3, 2], 11)) % 11 % 10 == Digit(n, 8)
            ? n
            : null;

    // ro/cif: a CUI of 2 to 10 digits, or a person's 13-digit CNP.
    private static string? Romania(string n)
    {
        if (!IsDigits(n))
        {
            return null;
        }

        return n.Length switch
        {
            13 => RomanianPerson(n) ? n : null,
            >= 2 and <= 10 => RomanianCompany(n) ? n : null,
            _ => null,
        };
    }

    // ro/cui: not starting 0; padded to 10, weighted mod 11 times 10.
    private static bool RomanianCompany(string n)
    {
        if (n[0] == '0')
        {
            return false;
        }

        var padded = n.PadLeft(10, '0');
        return 10 * WeightedSum(padded.AsSpan(0, 9), [7, 5, 3, 2, 1, 7, 5, 3, 2], 11) % 11 % 10 == Digit(padded, 9);
    }

    // ro/cnp: sex and century, a birth date, a county, a serial, a weighted check digit.
    private static bool RomanianPerson(string n)
    {
        ReadOnlySpan<int> centuries = [19, 19, 19, 18, 18, 20, 20, 19, 19, 19];
        if (n[0] == '0' ||
            !IsPastDay((centuries[Digit(n, 0)] * 100) + (int)Number(n.AsSpan(1, 2)), (int)Number(n.AsSpan(3, 2)), (int)Number(n.AsSpan(5, 2))))
        {
            return false;
        }

        var county = Number(n.AsSpan(7, 2));
        if (county is not ((>= 1 and <= 48) or 51 or 52 or 70 or (>= 80 and <= 83)))
        {
            return false;
        }

        var sum = WeightedSum(n.AsSpan(0, 12), [2, 7, 9, 1, 4, 6, 3, 5, 8, 2, 7, 9], 11);
        return (sum == 10 ? 1 : sum) == Digit(n, 12);
    }

    // se/vat: a 10-digit organisation number (Luhn) and 01.
    private static string? Sweden(string n) =>
        n.Length == 12 && IsDigits(n) && n.EndsWith("01", StringComparison.Ordinal) && Luhn(n.AsSpan(0, 10)) ? n : null;

    // si/ddv: 8 digits, not starting 0, weighted mod 11 (a sum of 0 has no check digit).
    private static string? Slovenia(string n)
    {
        if (n.Length != 8 || !IsDigits(n) || n[0] == '0')
        {
            return null;
        }

        var sum = 11 - WeightedSum(n.AsSpan(0, 7), [8, 7, 6, 5, 4, 3, 2], 11);
        return sum != 11 && sum % 10 == Digit(n, 7) ? n : null;
    }

    // sk/dph: 10 digits, not starting 0, the third 2, 3, 4, 7, 8 or 9, the whole a multiple of 11.
    private static string? Slovakia(string n) =>
        n.Length == 10 && IsDigits(n) && n[0] != '0' && n[2] is '2' or '3' or '4' or '7' or '8' or '9' && Number(n) % 11 == 0 ? n : null;

    // xi: Northern Ireland's VAT number, the body of the UK's (GB stays out: no EU VAT area). Not from stdnum-js: from
    // the construction rules the member states released for publication, in the European Commission's layout — BMF
    // (Austria), "Information über die Konstruktionsregeln der Umsatzsteuer-Identifikationsnummern (UID)", Stand
    // November 2020, sections "GB" and "XI – Nordirische UID" (the XI algorithm is GB's, only the prefix differs):
    // https://bmf.gv.at/dam/jcr:d6794f8f-d321-43df-9840-1a841f9bf5dc/BMF_UID_Konstruktionsregeln_Stand_November%202020.pdf
    // Format 1: GD and 000-499 (a government department), HA and 500-999 (a health authority). Format 2: 9 digits, or
    // 12 (a branch 001-999 after them), not all 0; with S = 8·C1 + 7·C2 + 6·C3 + 5·C4 + 4·C5 + 3·C6 + 2·C7 + C8C9,
    // MOD97 is S mod 97 = 0 with C1-C7 not in 0100000-0999999, 9490001-9700000 or 9990001-9999999, and MOD9755 is
    // (S + 55) mod 97 = 0 with C1-C7 not in 0000001-1000000; either one makes it a number.
    private static string? NorthernIreland(string n)
    {
        if (n.Length == 5 && IsDigits(n.AsSpan(2)))
        {
            var unit = Number(n.AsSpan(2));
            return (n.StartsWith("GD", StringComparison.Ordinal) && unit < 500) || (n.StartsWith("HA", StringComparison.Ordinal) && unit >= 500)
                ? n
                : null;
        }

        if (n.Length is not (9 or 12) || !IsDigits(n) || Number(n.AsSpan(0, 9)) == 0 || (n.Length == 12 && Number(n.AsSpan(9)) == 0))
        {
            return null;
        }

        var front = Number(n.AsSpan(0, 7));
        var sum = (WeightedSum(n.AsSpan(0, 7), [8, 7, 6, 5, 4, 3, 2], 97) + (int)Number(n.AsSpan(7, 2))) % 97;
        var mod97 = sum == 0 && front is not ((>= 100_000 and <= 999_999) or (>= 9_490_001 and <= 9_700_000) or >= 9_990_001);
        var mod9755 = (sum + 55) % 97 == 0 && front is not (>= 1 and <= 1_000_000);
        return mod97 || mod9755 ? n : null;
    }
}
