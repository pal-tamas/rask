using Rask.Core.Globalization;

namespace Rask.Values;

/// <summary>
///     How the rules of <see cref="Text" />, <see cref="Number" />, <see cref="Integer" />, <see cref="Day" />, <see cref="Moment" />,
///     <see cref="Range" /> and <see cref="FileValue" /> are worded: from Rask's strings catalog, so they are said in the reader's language, and in
///     English where the catalog says nothing.
/// </summary>
internal static class ValueWords
{
    /// <summary>
    ///     The problems a base found, with the value object's own message said once: a text both too long and of the
    ///     wrong form is told <c>Message</c> one time, not twice.
    /// </summary>
    public static List<Problem>? Once(List<Problem>? problems, string? message) =>
        message is null || problems is not { Count: > 1 } ? problems : [.. problems.DistinctBy(static p => (p.Field, p.Message))];

    /// <summary>What <paramref name="problem" /> says: its own message, else the catalog's words, else the English.</summary>
    public static string Say(ValueProblem problem) =>
        problem.Message ?? problem.Kind switch
        {
            ValueProblemKind.Required => RaskStrings.Get(RaskString.ValidationRequired, problem.Template),
            ValueProblemKind.TooShort => RaskStrings.Get(RaskString.ValidationTooShort, problem.Template, problem.Limit),
            ValueProblemKind.TooLong => RaskStrings.Get(RaskString.ValidationTooLong, problem.Template, problem.Limit),
            ValueProblemKind.Email => RaskStrings.Get(RaskString.ValidationEmail, problem.Template),
            ValueProblemKind.Phone => RaskStrings.Get(RaskString.ValidationPhone, problem.Template),
            ValueProblemKind.Url => RaskStrings.Get(RaskString.ValidationWebAddress, problem.Template),
            ValueProblemKind.TaxNumber => RaskStrings.Get(RaskString.ValidationTaxNumber, problem.Template, problem.Limit),
            ValueProblemKind.Iban => RaskStrings.Get(RaskString.ValidationIban, problem.Template, problem.Limit),
            ValueProblemKind.Pattern => RaskStrings.Get(RaskString.ValidationPattern, problem.Template),
            ValueProblemKind.BelowMin => RaskStrings.Get(RaskString.ValidationNumberMin, problem.Template, problem.Limit),
            ValueProblemKind.AboveMax => RaskStrings.Get(RaskString.ValidationNumberMax, problem.Template, problem.Limit),
            ValueProblemKind.TooManyDecimals => RaskStrings.Get(RaskString.ValidationDecimals, problem.Template, problem.Limit),
            ValueProblemKind.TooManyDigits => RaskStrings.Get(RaskString.ValidationNumberRange, problem.Template),
            ValueProblemKind.BeforeEarliest => RaskStrings.Get(RaskString.ValidationDateMin, problem.Template, problem.Limit),
            ValueProblemKind.AfterLatest => RaskStrings.Get(RaskString.ValidationDateMax, problem.Template, problem.Limit),
            ValueProblemKind.EndBeforeStart => RaskStrings.Get(RaskString.ValidationRangeNotBefore, problem.Template, problem.Limit),
            ValueProblemKind.EndNotAfterStart => RaskStrings.Get(RaskString.ValidationRangeAfter, problem.Template, problem.Limit),
            ValueProblemKind.FileEmpty => RaskStrings.Get(RaskString.ValidationFileEmpty, problem.Template),
            ValueProblemKind.FileTooLarge => RaskStrings.Get(RaskString.ValidationFileTooLarge, problem.Template, problem.Limit),
            ValueProblemKind.FileType => RaskStrings.Get(RaskString.ValidationFileType, problem.Template, problem.Limit),
            ValueProblemKind.FileContent => RaskStrings.Get(RaskString.ValidationFileContent, problem.Template, problem.Limit),
            _ => problem.English,
        };
}
