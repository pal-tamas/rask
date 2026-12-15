using Rask.Core.Globalization;

namespace Rask.Core.Phones;

/// <summary>The sentences a refused phone number is told with that need the number as it was meant.</summary>
internal static class PhoneMessages
{
    /// <summary>
    ///     "A +36 után ne írja be a 06 előhívót: +36 30 123 4567." for a number typed with its national prefix after its
    ///     calling code, in the visitor's language; null for any other text.
    /// </summary>
    /// <param name="text">The number as it was typed.</param>
    /// <param name="region">The CLDR region a number without a calling code is read in.</param>
    public static string? NationalPrefixAfterCountryCode(string? text, string region)
    {
        if (PhoneNumber.Meant(text, region) is not { } meant)
        {
            return null;
        }

        var prefix = PhoneMetadata.Main(meant.CallingCode)!.NationalPrefix;
        return RaskStrings.Get(
            RaskString.PhoneNationalPrefixAfterCountryCode, "Leave out the national prefix {1} after +{0}: {2}.",
            meant.CallingCode, prefix, meant.International);
    }
}
