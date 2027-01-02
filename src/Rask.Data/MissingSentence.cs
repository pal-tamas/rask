using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What a reference to no row says when nobody wrote a sentence for it: "No such vehicle." — "Nincs ilyen jármű." in
///     Hungarian — named as the member that holds the reference is named.
/// </summary>
/// <remarks>
///     <para>
///         The name is the referencing member's <c>[Display(Name = "…")]</c> — the <c>BelongsTo&lt;Vehicle&gt;</c>, the
///         typed-id key, the entry's parameter: the label the reader picked the row
///         under, so the form and the sentence say one word — else the aggregate's type name in words (<c>VehicleCategory</c> → "vehicle category"). The
///         aggregate itself names nothing: one aggregate is referenced under many names. A row of a list is the exception, for
///         the list's label is a plural: its aggregate's <c>[DisplayName]</c> comes first, then the label. The name is written into the running
///         sentence with its first letter lowered, unless it opens with an abbreviation (<c>VIN</c>).
///     </para>
///     <para>
///         The sentence is the strings catalog's <c>ValidationNoSuch</c>, read in the app's language wherever the reference
///         is refused — in a host, a job, or an app's tests with no host — as <see cref="ModelSentences" /> are.
///     </para>
/// </remarks>
internal static class MissingSentence
{
    /// <summary>The strings catalog's English, its <c>{0}</c> the name.</summary>
    internal const string Message = "No such {0}.";

    /// <summary>The strings catalog's English for a key no row has, its <c>{0}</c> the name and <c>{1}</c> the key.</summary>
    internal const string KeyMessage = "No such {0}: {1}.";

    private const string ReadSuffix = "Read";

    /// <summary>The sentence for a name, in the app's language: "Nincs ilyen jármű." in a Hungarian app, the English otherwise.</summary>
    internal static Func<string, string> Say { get; } =
        static name => Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.ValidationNoSuch, Message, name);

    /// <summary>What the log says of a name and a key no row has, in the app's language.</summary>
    internal static Func<string, object, string> SayKey { get; } =
        static (name, key) => Rask.Core.Globalization.RaskStrings.InAppLanguage(Rask.Core.Globalization.RaskString.NoSuchKey, KeyMessage, name, key);

    /// <summary>
    ///     What <c>Find(id)</c> throws for an id no row of <paramref name="aggregate" /> has, and <c>First()</c> for a
    ///     query that matched none (<paramref name="key" /> null): "No such order." — "Nincs ilyen rendelés." where the class says
    ///     <c>[DisplayName("Rendelés")]</c>. The key is the log's: "No such order: 42."
    /// </summary>
    internal static NotFound NotFound(Type aggregate, object? key)
    {
        // A query over the read face (WidgetRead) is about the aggregate it reads (Widget).
        var read = ReadModelRegistry.MappingOf(aggregate)?.WriteType ?? aggregate;
        var subject = read.Name.Length > ReadSuffix.Length && read.Name.EndsWith(ReadSuffix, StringComparison.Ordinal)
            ? read.Name[..^ReadSuffix.Length]
            : read.Name;
        var name = Lowered(DisplayNames.Named(read) ?? Words(subject));
        return new RowMissing(Say(name)) { Subject = subject, Key = key, Logged = key is null ? null : SayKey(name, key) };
    }

    /// <summary>What a reference over <paramref name="key" /> says when its row is not there.</summary>
    internal static string Of(IReadOnlyForeignKey key)
    {
        var aggregate = key.PrincipalEntityType.ClrType;
        var member = MemberOf(key);

        if (!IsOfAList(key))
        {
            return Say(NameOf(aggregate, member));
        }

        // A row of a list of references has no member of its own: the list is what the reader knows it by.
        return OfList(aggregate, member is null ? null : DisplayNames.Named(member));
    }

    /// <summary>
    ///     What an id of <paramref name="aggregate" /> handed to an operation says when its row is not there, called
    ///     <paramref name="name" /> — the parameter's <c>[Display]</c> name — where it has one.
    /// </summary>
    internal static string Of(Type aggregate, string? name) => Say(Lowered(name is { Length: > 0 } ? name : Words(aggregate.Name)));

    /// <summary>
    ///     What one id of a list of <paramref name="aggregate" /> says when its row is not there: the class's own name first,
    ///     since the list's, <paramref name="list" />, is the plural of it.
    /// </summary>
    internal static string OfList(Type aggregate, string? list) => Of(aggregate, DisplayNames.Named(aggregate) ?? list);

    /// <summary>The name a sentence calls a row of <paramref name="aggregate" /> by, as it reads mid-sentence.</summary>
    internal static string NameOf(Type aggregate, MemberInfo? member) =>
        Lowered(member?.GetCustomAttribute<DisplayAttribute>(inherit: true)?.GetName() is { Length: > 0 } label ? label : Words(aggregate.Name));

    // The member a reading of one column stands for: the BelongsTo<T> property, the BelongsToMany<T>, or the hand-written id
    // itself. Public, as an entity's members are; one the trimmer took leaves the name to the aggregate's.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A mapped entity's public properties, which EF Core roots; a member trimmed away falls back to the aggregate's name.")]
    private static PropertyInfo? MemberOf(IReadOnlyForeignKey key)
    {
        if (IsOfAList(key))
        {
            return BelongsToLinks.ListOf(key.DeclaringEntityType)?.PropertyInfo;
        }

        return key.Properties is [var only]
            ? key.DeclaringEntityType.ClrType.GetProperty(BelongsToRelationships.FieldOf(only), BindingFlags.Public | BindingFlags.Instance)
            : null;
    }

    private static bool IsOfAList(IReadOnlyForeignKey key) => typeof(ISharedRow).IsAssignableFrom(key.DeclaringEntityType.ClrType);

    private static string Words(string name) => DisplayNames.Words(name);

    private static string Lowered(string name) => DisplayNames.Lowered(name);
}
