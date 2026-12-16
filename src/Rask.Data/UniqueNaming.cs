using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What a refused unique value says: the sentence made of the [Display] names of the property and its type —
///     "Ilyen néven már létezik tartály.", "Ilyen rendszám már létezik: jármű." (<see cref="ModelSentences" />) — in the
///     reader's language; a fixed sentence an index was declared with; and the neutral sentence of a row it cannot name.
/// </summary>
/// <remarks>
///     The index carries the property's display name (<see cref="UniqueViolation.Annotation" />), never a sentence: the
///     sentence is said when the save is refused, through the strings catalog the host puts in <see cref="ModelSentences" />,
///     so each reader hears it in their own language. A unique value's sentence is kept beside the model rather than in
///     it, as <see cref="FilteredRows" /> keeps a filter's C#: a delegate is no value a migration's snapshot can write.
/// </remarks>
internal static class UniqueNaming
{
    /// <summary>The neutral sentence, in English: the strings catalog's <c>ValidationTaken</c>.</summary>
    internal const string Message = "This is already taken.";

    private static readonly ConcurrentDictionary<(Type Entity, string Columns), Func<string>> Defaults = new();

    /// <summary>
    ///     The neutral sentence in the reader's language — <c>RaskString.ValidationTaken</c> through the strings catalog,
    ///     which the host puts here; the English without one.
    /// </summary>
    internal static Func<string> Sentence { get; set; } = static () => Message;

    /// <summary>Records that <paramref name="index" /> says <paramref name="sentence" />, asked as each violation is told.</summary>
    internal static void RememberDefault(IReadOnlyIndex index, Func<string> sentence) => Defaults[KeyOf(index)] = sentence;

    /// <summary>
    ///     The sentence of a unique value over <paramref name="member" /> of <paramref name="holder" />: a <c>Name</c>'s
    ///     "A tank with this name already exists.", any other's "A vehicle with this plate already exists." — the names
    ///     read once, the sentence in the reader's language each time.
    /// </summary>
    private static Func<string> TakenOf(Type holder, string member, string display)
    {
        var type = DisplayNames.Lowered(DisplayNames.Of(holder));
        if (string.Equals(member, "Name", StringComparison.Ordinal))
        {
            return () => ModelSentences.NameTaken(type);
        }

        var named = DisplayNames.Lowered(display);
        return () => ModelSentences.ValueTaken(named, type);
    }

    /// <summary>
    ///     What a violation of <paramref name="index" /> says: its fixed sentence, the one remembered for it, the sentence of
    ///     its property's display name and its type's — the property the last of its columns — or the neutral one.
    /// </summary>
    internal static string MessageOf(IReadOnlyIndex index)
    {
        if (index.FindAnnotation(UniqueViolation.MessageAnnotation)?.Value is string message)
        {
            return message;
        }

        if (!Defaults.IsEmpty && Defaults.TryGetValue(KeyOf(index), out var said))
        {
            return said();
        }

        return index.FindAnnotation(UniqueViolation.Annotation)?.Value is string display
            ? TakenOf(index.DeclaringEntityType.ClrType, MemberOf(index), display)()
            : Sentence();
    }

    // What the index is over: the first field it is shown under (a value object's member read as the value: `Km.Start` is `Km`),
    // else its last column.
    private static string MemberOf(IReadOnlyIndex index) =>
        index.FindAnnotation(UniqueViolation.FieldAnnotation)?.Value is string { Length: > 0 } fields
            ? fields.Split(',')[0].Split('.')[0]
            : index.Properties[^1].Name;

    private static (Type, string) KeyOf(IReadOnlyIndex index) =>
        (index.DeclaringEntityType.ClrType, string.Join('+', index.Properties.Select(static p => p.Name)));
}
