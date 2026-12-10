using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Rask.Core.Phones;

/// <summary>
///     libphonenumber's parse, without what Rask has no use for (letters for digits, extensions, carrier codes): the
///     calling code from a <c>+</c> or an international prefix, else the home region's; the national prefix cut off a
///     national number; then the number held to the lengths and kinds of the region it turns out to be of.
/// </summary>
internal static class PhoneParser
{
    // libphonenumber's bounds on a national significant number.
    private const int MinNationalLength = 2;
    private const int MaxNationalLength = 17;
    private const int MaxCallingCodeLength = 3;

    /// <summary>
    ///     Reads <paramref name="text" /> with <paramref name="home" /> for a number without a calling code;
    ///     <paramref name="meant" /> is the number it would be without the national prefix written after its calling code.
    /// </summary>
    public static bool Parse(
        string text, PhoneRegion home, [NotNullWhen(true)] out PhoneNumber? number, out PhoneRefusal refusal, out PhoneNumber? meant)
    {
        number = null;
        meant = null;
        refusal = PhoneInput.Read(text, out var digits, out var plus);
        if (refusal != PhoneRefusal.None)
        {
            return false;
        }

        if (!Split(digits, plus, home, out var callingCode, out var nationalNumber, out var international))
        {
            refusal = PhoneRefusal.CountryCode;
            return false;
        }

        var metadata = callingCode == home.CallingCode ? home : PhoneMetadata.Main(callingCode)!;
        var stripped = metadata.StripNationalPrefix(nationalNumber, international);
        if (metadata.General.LengthOf(stripped) is not (PhoneLength.TooShort or PhoneLength.Invalid))
        {
            nationalNumber = stripped;
        }

        if (Validate(callingCode, nationalNumber, out number, out refusal))
        {
            return true;
        }

        // "+36 06 30 123 4567": refused, but told apart — without the prefix it is a number, so say what to leave out.
        var withoutPrefix = metadata.StripNationalPrefix(nationalNumber, international: false);
        if (international && !string.Equals(withoutPrefix, nationalNumber, StringComparison.Ordinal)
                          && Validate(callingCode, withoutPrefix, out meant, out _))
        {
            refusal = PhoneRefusal.NationalPrefixAfterCountryCode;
        }

        return false;
    }

    // The calling code and the national number: after a "+" or the home region's international prefix, the calling code
    // the digits begin with; else the home region's.
    private static bool Split(string digits, bool plus, PhoneRegion home, out int callingCode, out string nationalNumber, out bool international)
    {
        international = true;
        if (plus)
        {
            return CallingCode(digits, out callingCode, out nationalNumber);
        }

        var prefix = home.InternationalPrefix?.Start.Match(digits);
        if (prefix is { Success: true } && prefix.Length < digits.Length && digits[prefix.Length] != '0')
        {
            return CallingCode(digits[prefix.Length..], out callingCode, out nationalNumber);
        }

        international = false;
        callingCode = home.CallingCode;
        nationalNumber = WithoutOwnCallingCode(digits, home);
        return true;
    }

    // "36301234567" typed in Hungary: the calling code without its "+", as libphonenumber reads it — when the digits are
    // no number of the region with it and are one without it, or are too long for one.
    private static string WithoutOwnCallingCode(string digits, PhoneRegion home)
    {
        var own = home.CallingCode.ToString(CultureInfo.InvariantCulture);
        if (!digits.StartsWith(own, StringComparison.Ordinal))
        {
            return digits;
        }

        var rest = home.StripNationalPrefix(digits[own.Length..], international: false);
        var general = home.General;
        return (!general.Pattern.Matches(digits) && general.Pattern.Matches(rest)) || general.LengthOf(digits) == PhoneLength.TooLong
            ? rest
            : digits;
    }

    private static bool CallingCode(string digits, out int callingCode, out string nationalNumber)
    {
        callingCode = 0;
        nationalNumber = string.Empty;
        if (digits.Length == 0 || digits[0] == '0')
        {
            return false;
        }

        for (var length = 1; length <= MaxCallingCodeLength && length <= digits.Length; length++)
        {
            var code = int.Parse(digits.AsSpan(0, length), NumberStyles.None, CultureInfo.InvariantCulture);
            if (PhoneMetadata.IsCallingCode(code))
            {
                callingCode = code;
                nationalNumber = digits[length..];
                return true;
            }
        }

        return false;
    }

    private static bool Validate(int callingCode, string nationalNumber, [NotNullWhen(true)] out PhoneNumber? number, out PhoneRefusal refusal)
    {
        number = null;
        refusal = nationalNumber.Length switch
        {
            < MinNationalLength => PhoneRefusal.TooShort,
            > MaxNationalLength => PhoneRefusal.TooLong,
            _ => PhoneRefusal.None,
        };
        if (refusal != PhoneRefusal.None)
        {
            return false;
        }

        if (RegionOf(callingCode, nationalNumber) is { } region && region.TypeOf(nationalNumber) is var type and not PhoneNumberType.Unknown)
        {
            number = new PhoneNumber(callingCode, nationalNumber, region.Id, type);
            return true;
        }

        refusal = PhoneMetadata.Main(callingCode)!.General.LengthOf(nationalNumber) switch
        {
            PhoneLength.TooShort => PhoneRefusal.TooShort,
            PhoneLength.TooLong => PhoneRefusal.TooLong,
            _ => PhoneRefusal.Invalid,
        };
        return false;
    }

    // Of the regions sharing a calling code, the one whose leading digits the number begins with or, for a region with
    // none, of which it is a number (+1 416… is Canada's, +7 7… Kazakhstan's).
    private static PhoneRegion? RegionOf(int callingCode, string nationalNumber)
    {
        PhoneRegion? only = null;
        var count = 0;
        foreach (var region in PhoneMetadata.ForCallingCode(callingCode))
        {
            count++;
            only = region;
            var picked = region.LeadingDigits is { } leading
                ? leading.Begins(nationalNumber)
                : region.TypeOf(nationalNumber) != PhoneNumberType.Unknown;
            if (picked)
            {
                return region;
            }
        }

        return count == 1 ? only : null;
    }
}
