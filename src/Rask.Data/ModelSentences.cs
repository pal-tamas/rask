using Rask.Core.Globalization;

namespace Rask.Data;

/// <summary>
///     The sentences a refusal says when the model wrote none, made of the [Display] names of the types and members it is
///     about: one template per kind, the names in the nominative, lowered as they read mid-sentence.
/// </summary>
/// <remarks>
///     The templates are the strings catalog's (<c>ValidationNameTaken</c>, <c>ValidationValueTaken</c>,
///     <c>ValidationTakenByAnother</c>, <c>ValidationInUseBy</c>, <c>ValidationOverlaps</c>, <c>ValidationOverlapsWith</c>), read
///     in the app's language (<c>RaskStrings.InAppLanguage</c>) wherever the refusal is made: in a host, in a job or an outbox
///     handler, and in an app's tests with no host, whose culture options name the language (TA, 2026-12-19: a test of a
///     Hungarian app read "A … with this name already exists."). Hungarian when the app's language is hu, the English otherwise.
/// </remarks>
internal static class ModelSentences
{
    /// <summary>The English of a <c>Unique</c> Name's collision, its <c>{0}</c> the type.</summary>
    internal const string NameTakenMessage = "A {0} with this name already exists.";

    /// <summary>The English of any other <c>Unique</c> member's collision, its <c>{0}</c> the member and <c>{1}</c> the type.</summary>
    internal const string ValueTakenMessage = "A {1} with this {0} already exists.";

    /// <summary>The English of a unique reference's collision, its <c>{0}</c> the referenced row and <c>{1}</c> the holder.</summary>
    internal const string TakenByAnotherMessage = "The {0} already belongs to another {1}.";

    /// <summary>The English of a refused delete, its <c>{0}</c> the deleted type and <c>{1}</c> the referring one.</summary>
    internal const string InUseByMessage = "The {0} cannot be deleted: a {1} refers to it. Delete or change that {1} first.";

    /// <summary>The English of a refused delete whose referring table the model does not map.</summary>
    internal const string InUseMessage = "This is still in use, so it cannot be deleted. Delete or change what refers to it first.";

    /// <summary>The English of an exclusive range's overlap.</summary>
    internal const string OverlapsMessage = "This period overlaps another one.";

    /// <summary>The English of an overlap with a row the check can name, its <c>{0}</c> the row's title and <c>{1}</c> its period.</summary>
    internal const string OverlapsWithMessage = "This period overlaps {0}, {1}.";

    /// <summary>"A tank with this name already exists." — "Ilyen néven már létezik tartály." in a Hungarian app.</summary>
    internal static Func<string, string> NameTaken { get; } =
        static type => RaskStrings.InAppLanguage(RaskString.ValidationNameTaken, NameTakenMessage, type);

    /// <summary>"A supplier with this tax number already exists." — in the app's language.</summary>
    internal static Func<string, string, string> ValueTaken { get; } =
        static (member, type) => RaskStrings.InAppLanguage(RaskString.ValidationValueTaken, ValueTakenMessage, member, type);

    /// <summary>"The pistol already belongs to another tank." — in the app's language.</summary>
    internal static Func<string, string, string> TakenByAnother { get; } =
        static (referenced, holder) => RaskStrings.InAppLanguage(RaskString.ValidationTakenByAnother, TakenByAnotherMessage, referenced, holder);

    /// <summary>"The driver cannot be deleted: a delivery note refers to it. Delete or change that delivery note first." — in the app's language.</summary>
    internal static Func<string, string, string> InUseBy { get; } =
        static (deleted, referencing) => RaskStrings.InAppLanguage(RaskString.ValidationInUseBy, InUseByMessage, deleted, referencing);

    /// <summary>"This is still in use, so it cannot be deleted. Delete or change what refers to it first." — in the app's language.</summary>
    internal static Func<string> InUse { get; } = static () => RaskStrings.InAppLanguage(RaskString.ValidationInUse, InUseMessage);

    /// <summary>"This period overlaps another one." — in the app's language.</summary>
    internal static Func<string> Overlaps { get; } = static () => RaskStrings.InAppLanguage(RaskString.ValidationOverlaps, OverlapsMessage);

    /// <summary>"This period overlaps Ada, 3/1/2026 – open-ended." — in the app's language.</summary>
    internal static Func<string, string, string> OverlapsWith { get; } =
        static (row, period) => RaskStrings.InAppLanguage(RaskString.ValidationOverlapsWith, OverlapsWithMessage, row, period);
}
