using System.Globalization;

namespace Rask.Values;

/// <summary>
///     One rule a value broke: which, and the limit it broke. <see cref="ValueWords" /> words it in the reader's
///     language; this carries no sentence of its own beyond the English that stands in for one.
/// </summary>
/// <param name="Kind">The rule that was broken.</param>
/// <param name="Limit">The limit it broke — the most characters, the least number, the latest day — or null.</param>
/// <param name="Message">The value object's own words for it (<c>Message: …</c> on its base), which win over any.</param>
internal readonly record struct ValueProblem(ValueProblemKind Kind, object? Limit = null, string? Message = null)
{
    /// <summary>The framework's English for the rule, with <c>{0}</c> where the limit goes.</summary>
    public string Template =>
        Kind switch
        {
            ValueProblemKind.Required => "This field is required.",
            ValueProblemKind.TooShort => "Enter at least {0} characters.",
            ValueProblemKind.TooLong => "Enter at most {0} characters.",
            ValueProblemKind.Pattern => "Enter a value in the expected format.",
            ValueProblemKind.Email => "Enter a valid email address.",
            ValueProblemKind.Phone => "Enter a valid phone number.",
            ValueProblemKind.Url => "Enter a valid http or https address.",
            ValueProblemKind.TaxNumber => "Enter a valid tax number, e.g. {0}.",
            ValueProblemKind.Iban => "Enter a valid IBAN, e.g. {0}.",
            ValueProblemKind.BelowMin => "Enter {0} or more.",
            ValueProblemKind.AboveMax => "Enter {0} or less.",
            ValueProblemKind.TooManyDecimals => "Enter at most {0} decimal places.",
            ValueProblemKind.TooManyDigits => "The number is out of range.",
            ValueProblemKind.BeforeEarliest => "Choose a date on or after {0}.",
            ValueProblemKind.AfterLatest => "Choose a date on or before {0}.",
            ValueProblemKind.EndBeforeStart => "It cannot be before the start, {0}.",
            ValueProblemKind.FileEmpty => "The file is empty.",
            ValueProblemKind.FileTooLarge => "The file may be at most {0}.",
            ValueProblemKind.FileType => "Choose a file of type {0}.",
            ValueProblemKind.FileContent => "The file's content is not a {0} file.",
            _ => "It must be after the start, {0}.",
        };

    /// <summary>What is said: the value object's own message, else the English with the limit written in.</summary>
    public string English => Message ?? string.Format(CultureInfo.CurrentCulture, Template, Limit);
}
