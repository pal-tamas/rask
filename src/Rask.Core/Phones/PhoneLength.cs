namespace Rask.Core.Phones;

/// <summary>How a national number's length stands against the lengths its region's numbers have.</summary>
internal enum PhoneLength
{
    /// <summary>A length some number of the region has.</summary>
    Possible,

    /// <summary>Shorter than every number of the region.</summary>
    TooShort,

    /// <summary>Longer than every number of the region.</summary>
    TooLong,

    /// <summary>Between two lengths the region has, or a region with no lengths at all.</summary>
    Invalid,
}
