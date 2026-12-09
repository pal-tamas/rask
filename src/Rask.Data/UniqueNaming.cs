using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What a refused unique value says: the sentence a <c>Unique&lt;T&gt;</c> property's index is built with, from the
///     property's display name — "Ilyen név már szerepel." — in the reader's language; and the neutral sentence a
///     <c>NoOverlap</c> rule says of a row it cannot name.
/// </summary>
/// <remarks>
///     The index carries the display name (<see cref="UniqueViolation.Annotation" />), never a sentence: the sentence is
///     said when the save is refused, through the strings catalog the host puts here (Rask.Data's server build reads it
///     through these seams), so each reader hears it in their own language.
/// </remarks>
internal static class UniqueNaming
{
    /// <summary>The neutral sentence, in English: the strings catalog's <c>ValidationTaken</c>.</summary>
    internal const string Message = "This is already taken.";

    /// <summary>
    ///     The neutral sentence in the reader's language — <c>RaskString.ValidationTaken</c> through the strings catalog,
    ///     which the host puts here; the English without one.
    /// </summary>
    internal static Func<string> Sentence { get; set; } = static () => Message;

    /// <summary>
    ///     What a value a unique property already holds in another row says, given the property's display name in small
    ///     letters — <c>RaskString.ValidationUniqueTaken</c> through the strings catalog, which the host puts here; the
    ///     English without one.
    /// </summary>
    internal static Func<string, string> Taken { get; set; } = static display => English(display);

    /// <summary>The English sentence, the catalog's fallback: <c>{0}</c> is the display name, in small letters.</summary>
    internal const string TakenTemplate = "This {0} is already taken.";

    /// <summary>The English sentence: "This name is already taken."</summary>
    /// <param name="display">The display name, in small letters.</param>
    internal static string English(string display) => TakenTemplate.Replace("{0}", display, StringComparison.Ordinal);

    /// <summary>What a violation of <paramref name="index" /> says: the sentence of its property's display name.</summary>
    internal static string MessageOf(IReadOnlyIndex index) =>
        index.FindAnnotation(UniqueViolation.MessageAnnotation)?.Value is string message ? message
        : index.FindAnnotation(UniqueViolation.Annotation)?.Value is string display ? Taken(Lower(display))
        : Sentence();

    /// <summary>
    ///     The display name as it stands inside a sentence: its first letter small — "Név" → "név" — unless the word is an
    ///     abbreviation in capitals ("VIN", "IBAN"), which stays as it is.
    /// </summary>
    /// <param name="display">The display name.</param>
    internal static string Lower(string display) =>
        display.Length == 0 || (display.Length > 1 && char.IsUpper(display[1]))
            ? display
            : string.Create(display.Length, display, static (lowered, given) =>
            {
                given.AsSpan().CopyTo(lowered);
                lowered[0] = char.ToLowerInvariant(lowered[0]);
            });
}
