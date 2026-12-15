namespace Rask.Core.Phones;

/// <summary>Why a text is no phone number: each is its own message to the person who typed it.</summary>
internal enum PhoneRefusal
{
    /// <summary>Nothing refused: the text is a number.</summary>
    None,

    /// <summary>Not a number the region has: letters, a misplaced <c>+</c>, or digits no number type matches.</summary>
    Invalid,

    /// <summary>Fewer digits than any number of its region.</summary>
    TooShort,

    /// <summary>More digits than any number of its region.</summary>
    TooLong,

    /// <summary>The <c>+</c> or the international prefix is followed by no calling code there is.</summary>
    CountryCode,

    /// <summary>
    ///     The national prefix written after the calling code (<c>+36 06 30 123 4567</c>): the number without it is valid,
    ///     so the person is told to leave the prefix out (<see cref="PhoneMessages.NationalPrefixAfterCountryCode" />).
    /// </summary>
    NationalPrefixAfterCountryCode,

    /// <summary>An extension (<c>x12</c>, <c>ext. 12</c>, <c>#12</c>): a number of its own line is asked for.</summary>
    Extension,
}
