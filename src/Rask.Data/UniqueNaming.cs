using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What a refused unique value says: the sentence made of the [Display] names of the property and its type —
///     "Ilyen néven már létezik tartály.", "Ilyen rendszám már létezik: jármű." (<see cref="ModelSentences" />) — in the
///     reader's language; a fixed sentence an index was declared with; and the neutral sentence of a row it cannot name.
/// </summary>
/// <remarks>
///     The index carries the property's display name (<see cref="UniqueViolation.Annotation" />), never a sentence: the
///     sentence is said when the save is refused, through the strings catalog (<see cref="ModelSentences" />), in the
///     app's language. A unique value's sentence is kept beside the model rather than in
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

    private static readonly ConcurrentDictionary<(Type Entity, string Columns), UniqueHolderSentence> Holders = new();

    /// <summary>
    ///     Records that <paramref name="index" /> says <paramref name="holder" />'s sentence of the row that holds the value
    ///     (<c>UniqueRefused&lt;THolder&gt;</c>), asked as each violation is told.
    /// </summary>
    internal static void RememberHolder(IReadOnlyIndex index, UniqueHolderSentence holder) => Holders[KeyOf(index)] = holder;

    /// <summary>The sentence of the holding row <paramref name="index" /> says, or null for one that names no row.</summary>
    internal static UniqueHolderSentence? HolderOf(IReadOnlyIndex index) =>
        !Holders.IsEmpty && Holders.TryGetValue(KeyOf(index), out var holder) ? holder : null;

    /// <summary>Records that <paramref name="index" /> says <paramref name="sentence" />, asked as each violation is told.</summary>
    internal static void RememberDefault(IReadOnlyIndex index, Func<string> sentence) => Defaults[KeyOf(index)] = sentence;

    /// <summary>Whether a sentence was remembered for <paramref name="index" /> (<c>.Refused(() =&gt; …)</c>).</summary>
    internal static bool HasDefault(IReadOnlyIndex index) => !Defaults.IsEmpty && Defaults.ContainsKey(KeyOf(index));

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

        if (index.FindAnnotation(UniqueViolation.Annotation)?.Value is string display)
        {
            return TakenOf(index.DeclaringEntityType.ClrType, index.Properties[^1].Name, display)();
        }

        return UniqueViolation.KeptAsEfIndex(index) ? OfFields(index) : Sentence();
    }

    // An index no unique value says, kept as EF Core's own: a one-to-one reference is "The tank already belongs to another
    // pump."; any other names its fields — "A vehicle with this license plate, name already exists." — the tenant aside.
    private static string OfFields(IReadOnlyIndex index)
    {
        var entity = index.DeclaringEntityType;
        var holder = DisplayNames.Lowered(DisplayNames.Of(entity.ClrType));
        var properties = index.Properties
            .Where(static p => !string.Equals(p.Name, Columns.TenantId, StringComparison.Ordinal))
            .ToList();
        if (properties.Count == 1 && Referenced(entity, properties[0]) is { } referenced)
        {
            return ModelSentences.TakenByAnother(DisplayNames.Lowered(DisplayNames.Of(referenced)), holder);
        }

        var named = string.Join(", ", properties.Select(p => DisplayNames.Lowered(DisplayOf(entity, p))));
        return properties.Count == 0 ? Sentence() : ModelSentences.ValueTaken(named, holder);
    }

    // The row a key property refers to: the principal of the one foreign key over it alone.
    private static Type? Referenced(IReadOnlyEntityType entity, IReadOnlyPropertyBase property) =>
        entity.GetForeignKeys().FirstOrDefault(k => k.Properties.Count == 1 && ReferenceEquals(k.Properties[0], property))?.PrincipalEntityType.ClrType;

    // What a property is called on the form: its [Display] name, a BelongsTo key by its reference's, a value
    // object's member by the property holding it, and a key that names neither by the row it refers to — never a raw member
    // name where the model says a better one.
    private static string DisplayOf(IReadOnlyEntityType entity, IReadOnlyPropertyBase property)
    {
        if (property.DeclaringType is IReadOnlyComplexType { ComplexProperty: { PropertyInfo: { } holder } complex })
        {
            return DisplayNames.Named(holder) ?? DisplayNames.Words(complex.Name);
        }

        var field = BelongsToRelationships.FieldOf(property);
        MemberInfo? member = string.Equals(field, property.Name, StringComparison.Ordinal)
            ? property.PropertyInfo
            : entity.FindNavigation(field)?.PropertyInfo ?? entity.FindProperty(field)?.PropertyInfo;
        if (member is not null && DisplayNames.Named(member) is { } named)
        {
            return named;
        }

        return string.Equals(field, property.Name, StringComparison.Ordinal) && Referenced(entity, property) is { } referenced
            ? DisplayNames.Of(referenced)
            : DisplayNames.Words(field);
    }

    private static (Type, string) KeyOf(IReadOnlyIndex index) =>
        (index.DeclaringEntityType.ClrType, string.Join('+', index.Properties.Select(static p => p.Name)));
}
