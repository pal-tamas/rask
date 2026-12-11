using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Rask.Core.Phones;

/// <summary>
///     A valid phone number: its calling code, its national number, the region it is of and its kind. Read from what a
///     person typed by <see cref="TryParse" />, written as E.164 (<c>+36301234567</c>), international
///     (<c>+36 30 123 4567</c>) or national (<c>06 30 123 4567</c>).
/// </summary>
/// <param name="CallingCode">The calling code: 36.</param>
/// <param name="NationalNumber">The national significant number, without the national prefix: <c>301234567</c>.</param>
/// <param name="Region">The CLDR region code (<c>HU</c>), or <c>001</c> for a calling code of no region.</param>
/// <param name="Type">Its kind in that region.</param>
internal sealed record PhoneNumber(int CallingCode, string NationalNumber, string Region, PhoneNumberType Type)
{
    /// <summary>E.164: <c>+36301234567</c>.</summary>
    public string E164 => string.Create(CultureInfo.InvariantCulture, $"+{CallingCode}{NationalNumber}");

    /// <summary>As it is dialled from abroad, grouped as its region writes it: <c>+36 30 123 4567</c>.</summary>
    public string International =>
        string.Create(CultureInfo.InvariantCulture, $"+{CallingCode} {Formatter.Write(NationalNumber, international: true)}");

    /// <summary>As it is dialled at home, the national prefix in it: <c>06 30 123 4567</c>.</summary>
    public string National => Formatter.Write(NationalNumber, international: false);

    // libphonenumber formats a calling code's numbers by its main region's formats, whichever region shares it.
    private PhoneRegion Formatter => PhoneMetadata.Main(CallingCode)!;

    /// <summary>
    ///     Reads <paramref name="text" /> as a phone number: international (<c>+36 30 123 4567</c>, or after the region's
    ///     international prefix, <c>0036…</c>), or national to <paramref name="region" /> with or without its national
    ///     prefix (<c>06 30 123 4567</c>, <c>30 123 4567</c>).
    /// </summary>
    /// <param name="text">The number as it was typed.</param>
    /// <param name="region">The CLDR region a number without a calling code is read in: <c>HU</c>.</param>
    /// <param name="number">The number, when it is a valid one.</param>
    /// <param name="refusal">Why it is not, or <see cref="PhoneRefusal.None" />.</param>
    /// <returns>Whether it is a valid number.</returns>
    /// <exception cref="ArgumentException"><paramref name="region" /> is no region the metadata has.</exception>
    public static bool TryParse(string? text, string region, [NotNullWhen(true)] out PhoneNumber? number, out PhoneRefusal refusal)
    {
        var home = Home(region);
        number = null;
        refusal = PhoneRefusal.Invalid;
        return text is not null && PhoneParser.Parse(text, home, out number, out refusal, out _);
    }

    /// <summary>
    ///     The number <paramref name="text" /> means when it is refused for <see cref="PhoneRefusal.NationalPrefixAfterCountryCode" />
    ///     (<c>+36 06 30 123 4567</c> means <c>+36 30 123 4567</c>); null for any other text.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="region" /> is no region the metadata has.</exception>
    public static PhoneNumber? Meant(string? text, string region)
    {
        var home = Home(region);
        PhoneNumber? meant = null;
        return text is not null && !PhoneParser.Parse(text, home, out _, out _, out meant) ? meant : null;
    }

    private static PhoneRegion Home(string region) =>
        PhoneMetadata.Region(region) ?? throw new ArgumentException($"\"{region}\" is no region with phone numbers.", nameof(region));
}
