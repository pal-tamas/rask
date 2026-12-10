using Rask.Core.Phones;

namespace Rask.Core.Tests.Phones;

/// <summary>One example number of the metadata: its region, its kind, and how a person in that region would type it.</summary>
internal sealed record PhoneExample(PhoneRegion Region, PhoneNumberType Type, string NationalNumber)
{
    // The ten kinds a metadata line carries an example of.
    private static readonly PhoneNumberType[] Kinds = Enum.GetValues<PhoneNumberType>()[..10];

    /// <summary>A calling code of no region has no home to type it in: it is typed with its "+" in Hungary.</summary>
    public bool IsGeographic => !string.Equals(Region.Id, "001", StringComparison.Ordinal);

    /// <summary>The region a person types it in.</summary>
    public string Home => IsGeographic ? Region.Id : "HU";

    /// <summary>As that person types it: the national digits, or after "+" for a calling code of no region.</summary>
    public string Typed => IsGeographic ? NationalNumber : $"+{Region.CallingCode}{NationalNumber}";

    /// <summary>Every example of every region and kind.</summary>
    public static IReadOnlyList<PhoneExample> All() =>
        [.. PhoneMetadata.All().SelectMany(region => Kinds
            .Select(type => (type, example: region.Example(type)))
            .Where(pair => pair.example is not null)
            .Select(pair => new PhoneExample(region, pair.type, pair.example!)))];

    /// <summary>Whether <paramref name="found" /> is this example's kind; a landline or mobile one the region does not tell apart is both.</summary>
    public bool IsKind(PhoneNumberType found) =>
        found == Type || (found == PhoneNumberType.FixedLineOrMobile && Type is PhoneNumberType.FixedLine or PhoneNumberType.Mobile);

    public override string ToString() => $"{Region.Id} {Type} {NationalNumber}";
}
