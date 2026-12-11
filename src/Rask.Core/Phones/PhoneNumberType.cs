namespace Rask.Core.Phones;

/// <summary>
///     The kinds of number libphonenumber tells apart. The first ten are in the order each line of
///     <see cref="PhoneMetadata" /> carries them.
/// </summary>
internal enum PhoneNumberType
{
    /// <summary>A landline.</summary>
    FixedLine,

    /// <summary>A mobile.</summary>
    Mobile,

    /// <summary>Free to the caller.</summary>
    TollFree,

    /// <summary>Charged above the usual rate.</summary>
    PremiumRate,

    /// <summary>Its cost shared between caller and called.</summary>
    SharedCost,

    /// <summary>A number that follows its person to whichever line they are on.</summary>
    PersonalNumber,

    /// <summary>Voice over IP (Hungary's 21).</summary>
    Voip,

    /// <summary>A pager.</summary>
    Pager,

    /// <summary>A universal access number: one number for a company's several offices.</summary>
    Uan,

    /// <summary>A voicemail box.</summary>
    Voicemail,

    /// <summary>A number its region does not tell apart as landline or mobile (the US, Canada).</summary>
    FixedLineOrMobile,

    /// <summary>No kind the region has: not a valid number.</summary>
    Unknown,
}
