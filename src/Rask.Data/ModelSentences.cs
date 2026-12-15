using System.Globalization;
using System.Text;

namespace Rask.Data;

/// <summary>
///     The sentences a refusal says when the model wrote none, made of the [Display] names of the types and members it is
///     about: one template per kind, the names in the nominative, lowered as they read mid-sentence.
/// </summary>
/// <remarks>
///     The templates are the strings catalog's (<c>ValidationNameTaken</c>, <c>ValidationValueTaken</c>,
///     <c>ValidationTakenByAnother</c>, <c>ValidationInUseBy</c>, <c>ValidationOverlaps</c>, <c>ValidationOverlapsWith</c>), which the host puts here — Rask.Data's server build does
///     not reference Rask.Core — so a reader is told them in their language; the English without a host.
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

    private static readonly CompositeFormat NameTakenEnglish = CompositeFormat.Parse(NameTakenMessage);
    private static readonly CompositeFormat ValueTakenEnglish = CompositeFormat.Parse(ValueTakenMessage);
    private static readonly CompositeFormat TakenByAnotherEnglish = CompositeFormat.Parse(TakenByAnotherMessage);
    private static readonly CompositeFormat InUseByEnglish = CompositeFormat.Parse(InUseByMessage);
    private static readonly CompositeFormat OverlapsWithEnglish = CompositeFormat.Parse(OverlapsWithMessage);

    /// <summary>"A tank with this name already exists." — set by the host, the English without one.</summary>
    internal static Func<string, string> NameTaken { get; set; } =
        static type => string.Format(CultureInfo.InvariantCulture, NameTakenEnglish, type);

    /// <summary>"A supplier with this tax number already exists." — set by the host, the English without one.</summary>
    internal static Func<string, string, string> ValueTaken { get; set; } =
        static (member, type) => string.Format(CultureInfo.InvariantCulture, ValueTakenEnglish, member, type);

    /// <summary>"The pistol already belongs to another tank." — set by the host, the English without one.</summary>
    internal static Func<string, string, string> TakenByAnother { get; set; } =
        static (referenced, holder) => string.Format(CultureInfo.InvariantCulture, TakenByAnotherEnglish, referenced, holder);

    /// <summary>"The driver cannot be deleted: a delivery note refers to it. Delete or change that delivery note first." — set by the host, the English without one.</summary>
    internal static Func<string, string, string> InUseBy { get; set; } =
        static (deleted, referencing) => string.Format(CultureInfo.InvariantCulture, InUseByEnglish, deleted, referencing);

    /// <summary>"This is still in use, so it cannot be deleted. Delete or change what refers to it first." — set by the host, the English without one.</summary>
    internal static Func<string> InUse { get; set; } = static () => InUseMessage;

    /// <summary>"This period overlaps another one." — set by the host, the English without one.</summary>
    internal static Func<string> Overlaps { get; set; } = static () => OverlapsMessage;

    /// <summary>"This period overlaps Ada, 3/1/2026 – open-ended." — set by the host, the English without one.</summary>
    internal static Func<string, string, string> OverlapsWith { get; set; } =
        static (row, period) => string.Format(CultureInfo.InvariantCulture, OverlapsWithEnglish, row, period);
}
