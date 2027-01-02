using System.Globalization;

namespace Rask.Core.Phones;

/// <summary>
///     One region's numbers, read from its line of <see cref="PhoneMetadata" /> the first time a number of it is: how
///     they are dialled from abroad and at home, which kind each is, and how each is written.
/// </summary>
internal sealed class PhoneRegion
{
    // The fields of a line, cut on ';' (scripts/upstream/phonenumbers.py writes them in this order).
    private const int IdField = 0;
    private const int CallingCodeField = 1;
    private const int InternationalPrefixField = 2;
    private const int NationalPrefixField = 3;
    private const int NationalPrefixForParsingField = 4;
    private const int TransformField = 5;
    private const int LeadingDigitsField = 6;
    private const int GeneralField = 8;
    private const int TypesField = 10;
    private const int TypeCount = 10;
    private const int FormatsField = TypesField + (3 * TypeCount);
    private const int FormatFields = 4;

    // libphonenumber's order of asking: the special-rate kinds before the landline and the mobile they would match too.
    private static readonly PhoneNumberType[] Special =
    [
        PhoneNumberType.PremiumRate, PhoneNumberType.TollFree, PhoneNumberType.SharedCost, PhoneNumberType.Voip,
        PhoneNumberType.PersonalNumber, PhoneNumberType.Pager, PhoneNumberType.Uan, PhoneNumberType.Voicemail,
    ];

    private readonly PhoneNumberDescription?[] _types;
    private readonly PhoneFormat[] _formats;
    private readonly string _transform;
    private readonly bool _sameFixedLineAndMobile;

    private PhoneRegion(string[] fields)
    {
        Id = fields[IdField];
        CallingCode = int.Parse(fields[CallingCodeField], NumberStyles.None, CultureInfo.InvariantCulture);
        InternationalPrefix = PhonePattern.Of(fields[InternationalPrefixField]);
        NationalPrefix = fields[NationalPrefixField];
        NationalPrefixForParsing = PhonePattern.Of(fields[NationalPrefixForParsingField]);
        _transform = PhoneTemplate.Braced(fields[TransformField]);
        LeadingDigits = PhonePattern.Of(fields[LeadingDigitsField]);
        General = new PhoneNumberDescription(new PhonePattern(fields[GeneralField]), Lengths(fields[GeneralField + 1]), string.Empty);
        _types = new PhoneNumberDescription?[TypeCount];
        for (var type = 0; type < TypeCount; type++)
        {
            var at = TypesField + (3 * type);
            _types[type] = fields[at].Length == 0
                ? null
                : new PhoneNumberDescription(new PhonePattern(fields[at]), Lengths(fields[at + 1]), fields[at + 2]);
        }

        _sameFixedLineAndMobile = string.Equals(fields[TypesField], fields[TypesField + 3], StringComparison.Ordinal);
        _formats = new PhoneFormat[(fields.Length - FormatsField) / FormatFields];
        for (var format = 0; format < _formats.Length; format++)
        {
            var at = FormatsField + (FormatFields * format);
            _formats[format] = new PhoneFormat(fields[at], fields[at + 1], fields[at + 2], fields[at + 3]);
        }
    }

    /// <summary>The CLDR region code (<c>HU</c>), or <c>001</c> for a calling code of no region (+800, +882).</summary>
    public string Id { get; }

    /// <summary>The calling code: 36.</summary>
    public int CallingCode { get; }

    /// <summary>What is dialled before a calling code from here (<c>00</c>), or null where there is no such prefix.</summary>
    public PhonePattern? InternationalPrefix { get; }

    /// <summary>What is dialled before a national number at home (<c>06</c>), or empty for none.</summary>
    public string NationalPrefix { get; }

    /// <summary>The national prefix as a typed number may carry it, or null for none.</summary>
    public PhonePattern? NationalPrefixForParsing { get; }

    /// <summary>The digits that pick this region out of the regions sharing its calling code, or null.</summary>
    public PhonePattern? LeadingDigits { get; }

    /// <summary>Every national number of the region, of whichever kind, and all their lengths.</summary>
    public PhoneNumberDescription General { get; }

    /// <summary>The region of a metadata line.</summary>
    public static PhoneRegion Read(string line)
    {
        var fields = line.Split(';');
        return fields.Length >= FormatsField && (fields.Length - FormatsField) % FormatFields == 0
            ? new PhoneRegion(fields)
            : throw new InvalidOperationException($"A phone metadata line has {fields.Length} fields: {line}");
    }

    /// <summary>The kind <paramref name="nationalNumber" /> is here; <see cref="PhoneNumberType.Unknown" /> for none.</summary>
    public PhoneNumberType TypeOf(string nationalNumber)
    {
        if (!General.Matches(nationalNumber))
        {
            return PhoneNumberType.Unknown;
        }

        var special = Array.FindIndex(Special, type => Is(type, nationalNumber));
        if (special >= 0)
        {
            return Special[special];
        }

        if (Is(PhoneNumberType.FixedLine, nationalNumber))
        {
            return _sameFixedLineAndMobile || Is(PhoneNumberType.Mobile, nationalNumber)
                ? PhoneNumberType.FixedLineOrMobile
                : PhoneNumberType.FixedLine;
        }

        return !_sameFixedLineAndMobile && Is(PhoneNumberType.Mobile, nationalNumber) ? PhoneNumberType.Mobile : PhoneNumberType.Unknown;
    }

    /// <summary>The metadata's example of a <paramref name="type" /> number here, national digits only; null for none.</summary>
    public string? Example(PhoneNumberType type) =>
        type switch
        {
            PhoneNumberType.Unknown => null,
            PhoneNumberType.FixedLineOrMobile => Example(PhoneNumberType.FixedLine) ?? Example(PhoneNumberType.Mobile),
            _ => _types[(int)type]?.Example,
        };

    /// <summary>
    ///     <paramref name="number" /> without the national prefix it was typed with (<c>06</c>), transformed where the region
    ///     says so; as it was when it has none, or when cutting it would leave no number of the region. After a calling
    ///     code a national prefix is a mistake (<c>+36 06 30…</c>), so <paramref name="international" /> keeps it.
    /// </summary>
    public string StripNationalPrefix(string number, bool international)
    {
        var match = NationalPrefixForParsing?.Start.Match(number);
        if (match is not { Success: true }
            || (international && NationalPrefix.Length > 0 && match.Value.StartsWith(NationalPrefix, StringComparison.Ordinal)))
        {
            return number;
        }

        var last = match.Groups.Count - 1;
        var stripped = _transform.Length == 0 || (last > 0 && !match.Groups[last].Success)
            ? number[match.Length..]
            : match.Result(_transform) + number[match.Length..];
        return General.Pattern.Matches(number) && !General.Pattern.Matches(stripped) ? number : stripped;
    }

    /// <summary>
    ///     <paramref name="nationalNumber" /> written as the region writes it at home (<c>06 30 123 4567</c>) or after its
    ///     calling code (<c>30 123 4567</c>); its digits as they are when no format of the region fits.
    /// </summary>
    public string Write(string nationalNumber, bool international)
    {
        foreach (var format in _formats)
        {
            if (format.Write(nationalNumber, international) is { } written)
            {
                return written;
            }
        }

        return nationalNumber;
    }

    private bool Is(PhoneNumberType type, string nationalNumber) => _types[(int)type]?.Matches(nationalNumber) == true;

    private static int[] Lengths(string field) =>
        field.Length == 0
            ? []
            : Array.ConvertAll(field.Split(','), length => int.Parse(length, NumberStyles.None, CultureInfo.InvariantCulture));
}
