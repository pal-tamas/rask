namespace Rask.Core.Phones;

/// <summary>One number type of a region: its pattern, the lengths its numbers have, and an example of one.</summary>
/// <param name="pattern">The national numbers of the type.</param>
/// <param name="lengths">Their lengths, ascending; empty for no length rule of its own.</param>
/// <param name="example">A number of the type, national digits only; empty when the metadata gives none.</param>
internal sealed class PhoneNumberDescription(PhonePattern pattern, int[] lengths, string example)
{
    /// <summary>The national numbers of the type.</summary>
    public PhonePattern Pattern => pattern;

    /// <summary>A number of the type, national digits only; null when the metadata gives none.</summary>
    public string? Example => example.Length == 0 ? null : example;

    /// <summary>Whether <paramref name="nationalNumber" /> is one of the type: one of its lengths, then its pattern.</summary>
    public bool Matches(string nationalNumber) =>
        (lengths.Length == 0 || Array.IndexOf(lengths, nationalNumber.Length) >= 0) && pattern.Matches(nationalNumber);

    /// <summary>How <paramref name="nationalNumber" />'s length stands against the type's lengths.</summary>
    public PhoneLength LengthOf(string nationalNumber)
    {
        var length = nationalNumber.Length;
        if (lengths.Length == 0)
        {
            return PhoneLength.Invalid;
        }

        if (Array.IndexOf(lengths, length) >= 0)
        {
            return PhoneLength.Possible;
        }

        if (length < lengths[0])
        {
            return PhoneLength.TooShort;
        }

        return length > lengths[^1] ? PhoneLength.TooLong : PhoneLength.Invalid;
    }
}
