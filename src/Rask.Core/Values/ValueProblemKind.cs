namespace Rask.Values;

/// <summary>Which rule of a value object's base record a value broke: what <see cref="ValueWords" /> words.</summary>
internal enum ValueProblemKind
{
    /// <summary>Nothing was given, or only blanks.</summary>
    Required,

    /// <summary>A text shorter than its fewest characters, the <see cref="ValueProblem.Limit" />.</summary>
    TooShort,

    /// <summary>A text longer than its most characters, the <see cref="ValueProblem.Limit" />.</summary>
    TooLong,

    /// <summary>A text that does not match its pattern.</summary>
    Pattern,

    /// <summary>A text of an <see cref="Values.Email" /> that is no email address.</summary>
    Email,

    /// <summary>A text of a <see cref="Values.Phone" /> that is no phone number.</summary>
    Phone,

    /// <summary>A text of a <see cref="Values.Url" /> that is no absolute http or https address.</summary>
    Url,

    /// <summary>A text of a <see cref="Values.TaxNumber" /> that is no tax number; the <see cref="ValueProblem.Limit" /> an example of one.</summary>
    TaxNumber,

    /// <summary>A text of a <see cref="Values.Iban" /> that is no IBAN; the <see cref="ValueProblem.Limit" /> an example of one.</summary>
    Iban,

    /// <summary>A number below its least, the <see cref="ValueProblem.Limit" />.</summary>
    BelowMin,

    /// <summary>A number above its greatest, the <see cref="ValueProblem.Limit" />.</summary>
    AboveMax,

    /// <summary>A number with more decimal places than its scale, the <see cref="ValueProblem.Limit" />.</summary>
    TooManyDecimals,

    /// <summary>A number with more digits before the point than its precision leaves room for.</summary>
    TooManyDigits,

    /// <summary>A day before its earliest, the <see cref="ValueProblem.Limit" />.</summary>
    BeforeEarliest,

    /// <summary>A day after its latest, the <see cref="ValueProblem.Limit" />.</summary>
    AfterLatest,

    /// <summary>A range's end before its start, the <see cref="ValueProblem.Limit" />.</summary>
    EndBeforeStart,

    /// <summary>A strict range's end not after its start, the <see cref="ValueProblem.Limit" />.</summary>
    EndNotAfterStart,

    /// <summary>A file of no bytes.</summary>
    FileEmpty,

    /// <summary>A file larger than its most, the <see cref="ValueProblem.Limit" /> (written as <c>10 MB</c>).</summary>
    FileTooLarge,

    /// <summary>A file whose extension is none of its types, the <see cref="ValueProblem.Limit" /> (<c>.pdf, .jpg</c>).</summary>
    FileType,

    /// <summary>A file whose bytes are not of the type its extension says, the <see cref="ValueProblem.Limit" /> (<c>.pdf</c>).</summary>
    FileContent,
}
