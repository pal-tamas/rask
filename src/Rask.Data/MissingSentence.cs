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
///         typed-id key, the entry's parameter: the label the reader picked the row under, so the form and the sentence
///         say one word — else the aggregate's type name in words (<c>VehicleCategory</c> → "vehicle category"). The
///         aggregate itself names nothing: one aggregate is referenced under many names. It is written into the running
///         sentence with its first letter lowered, unless it opens with an abbreviation (<c>VIN</c>).
///     </para>
///     <para>
///         The sentence is the strings catalog's <c>ValidationNoSuch</c>, which the host puts here (Rask.Data's server
///         build does not reference Rask.Core), so a reader is told it in their language; the English without a host.
///     </para>
/// </remarks>
internal static class MissingSentence
{
    /// <summary>The strings catalog's English, its <c>{0}</c> the name.</summary>
    internal const string Message = "No such {0}.";

    private static readonly CompositeFormat English = CompositeFormat.Parse(Message);

    /// <summary>The strings catalog's English for a key no row has, its <c>{0}</c> the name and <c>{1}</c> the key.</summary>
    internal const string KeyMessage = "No such {0}: {1}.";

    private const string ReadSuffix = "Read";

    private static readonly CompositeFormat EnglishKey = CompositeFormat.Parse(KeyMessage);

    /// <summary>The sentence for a name, in the reader's language: set by the host, the English without one.</summary>
    internal static Func<string, string> Say { get; set; } = static name => string.Format(CultureInfo.InvariantCulture, English, name);

    /// <summary>The sentence for a name and a key no row has, in the reader's language: set by the host, the English without one.</summary>
    internal static Func<string, object, string> SayKey { get; set; } =
        static (name, key) => string.Format(CultureInfo.InvariantCulture, EnglishKey, name, key);

    /// <summary>
    ///     What <c>Find(id)</c> throws for an id no row of <paramref name="aggregate" /> has, and <c>First()</c> for a
    ///     query that matched none (<paramref name="key" /> null): "No such order: 42.", "No such order." An id the
    ///     aggregate words itself (<c>entity.WhenMissing(id =&gt; …)</c>) is said in its own sentence.
    /// </summary>
    internal static NotFoundException NotFound(Type aggregate, object? key)
    {
        // A query over the read face (WidgetRead) is about the aggregate it reads (Widget).
        var subject = aggregate.Name is { Length: > ReadSuffix.Length } read && read.EndsWith(ReadSuffix, StringComparison.Ordinal)
            ? read[..^ReadSuffix.Length]
            : aggregate.Name;
        var name = Lowered(Words(subject));
        var sentence = key is null ? Say(name) : MissingNaming.OfType(aggregate, key) ?? SayKey(name, key);
        return new NotFoundException(sentence) { Subject = subject, Key = key };
    }

    /// <summary>What a reference over <paramref name="key" /> says when its row is not there.</summary>
    internal static string Of(IReadOnlyForeignKey key) =>
        Say(NameOf(key.PrincipalEntityType.ClrType, MemberOf(key)));

    /// <summary>
    ///     What an id of <paramref name="aggregate" /> handed to an operation says when its row is not there, called
    ///     <paramref name="name" /> — the parameter's <c>[Display]</c> name — where it has one.
    /// </summary>
    internal static string Of(Type aggregate, string? name) => Say(Lowered(name is { Length: > 0 } ? name : Words(aggregate.Name)));

    /// <summary>The name a sentence calls a row of <paramref name="aggregate" /> by, as it reads mid-sentence.</summary>
    internal static string NameOf(Type aggregate, MemberInfo? member) =>
        Lowered(member?.GetCustomAttribute<DisplayAttribute>(inherit: true)?.GetName() is { Length: > 0 } label ? label : Words(aggregate.Name));

    // The member a reading of one column stands for: the BelongsTo<T> property, or the hand-written id itself. Public, as
    // an entity's members are; one the trimmer took leaves the name to the aggregate's.
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A mapped entity's public properties, which EF Core roots; a member trimmed away falls back to the aggregate's name.")]
    private static PropertyInfo? MemberOf(IReadOnlyForeignKey key) =>
        key.Properties is [var only]
            ? key.DeclaringEntityType.ClrType.GetProperty(BelongsToRelationships.FieldOf(only), BindingFlags.Public | BindingFlags.Instance)
            : null;

    // VehicleCategory → "Vehicle category": a word at every capital that starts one.
    private static string Words(string name)
    {
        var words = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var letter = name[i];
            if (i > 0 && char.IsUpper(letter) && (char.IsLower(name[i - 1]) || (i + 1 < name.Length && char.IsLower(name[i + 1]))))
            {
                words.Append(' ').Append(char.ToLowerInvariant(letter));
                continue;
            }

            words.Append(letter);
        }

        return words.ToString();
    }

    // "Jármű" → "jármű", "VIN" and "VIN number" kept: a name read inside a sentence.
    private static string Lowered(string name) =>
        name.Length > 1 && char.IsUpper(name[0]) && !char.IsUpper(name[1])
            ? char.ToLower(name[0], CultureInfo.InvariantCulture) + name[1..]
            : name;
}
