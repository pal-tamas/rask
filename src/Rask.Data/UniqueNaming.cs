using System.Collections.Concurrent;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The sentence of a unique rule declared with <c>IsUnique(taken =&gt; …)</c>: the row the value collided with, read
///     AFTER the database (or the rule's query) said it is taken, and named in the app's words — or, when no such row is
///     the reader's to see, the catalog's neutral sentence.
/// </summary>
/// <remarks>
///     <para>
///         The database still decides: nothing is read before the save, so there is no race to lose. Only a violation
///         pays for the one read — by the index's columns, as the database's index holds them (a filtered index's
///         <c>Where(…)</c> too), never the row that collided with itself — on a fresh read context, after EF Core has
///         rolled the failed save back (to its savepoint, inside a caller's transaction), so the read never runs in an
///         aborted transaction.
///     </para>
///     <para>
///         Through the tenant in flight: on an index that holds across tenants the row may be another tenant's, and that
///         row is never named — the neutral sentence is said instead, as it is when the read finds nothing, fails, or the
///         app's sentence throws.
///     </para>
///     <para>
///         The function is kept beside the model rather than in it, as <see cref="FilteredRows" /> keeps a filter's C#: a
///         delegate is no value a migration's snapshot can write. The index carries the neutral English as its message.
///     </para>
/// </remarks>
internal static class UniqueNaming
{
    /// <summary>The neutral sentence, in English: the strings catalog's <c>ValidationTaken</c>.</summary>
    internal const string Message = "This is already taken.";

    private static readonly ConcurrentDictionary<(Type Entity, string Columns), IUniqueNamer> Namers = new();

    // A [Unique] with no sentence of its own: the one made of the [Display] names, in the reader's language when said.
    private static readonly ConcurrentDictionary<(Type Entity, string Columns), Func<string>> Defaults = new();

    /// <summary>
    ///     The neutral sentence in the reader's language — <c>RaskString.ValidationTaken</c> through the strings catalog,
    ///     which the host puts here (Rask.Data's server build does not reference Rask.Core); the English without one.
    /// </summary>
    internal static Func<string> Sentence { get; set; } = static () => Message;

    /// <summary>Records that <paramref name="index" /> names the row a value collided with through <paramref name="namer" />.</summary>
    internal static void Remember(IReadOnlyIndex index, IUniqueNamer namer) => Namers[KeyOf(index)] = namer;

    /// <summary>Records that <paramref name="index" /> says <paramref name="sentence" />, asked as each violation is told.</summary>
    internal static void RememberDefault(IReadOnlyIndex index, Func<string> sentence) => Defaults[KeyOf(index)] = sentence;

    /// <summary>The namer of <paramref name="index" />, or null for an index whose message is a constant.</summary>
    internal static IUniqueNamer? Of(IReadOnlyIndex index) => Namers.GetValueOrDefault(KeyOf(index));

    /// <summary>
    ///     What a violation of <paramref name="index" /> says when no row is named: its constant, the sentence a
    ///     <c>[Unique]</c> makes of the names, or the neutral sentence.
    /// </summary>
    internal static string MessageOf(IReadOnlyIndex index)
    {
        if (Of(index) is not null)
        {
            return Sentence();
        }

        // The neutral English is what a [Unique] with no sentence leaves on the index; a Configure that said one wins.
        var message = (string)index.FindAnnotation(UniqueViolation.Annotation)!.Value!;
        return string.Equals(message, Message, StringComparison.Ordinal) && !Defaults.IsEmpty &&
               Defaults.TryGetValue(KeyOf(index), out var said)
            ? said()
            : message;
    }

    /// <summary>
    ///     What a violation of <paramref name="index" /> by a row holding <paramref name="valueOf" /> says: the app's sentence
    ///     about the row it collided with, read now, or <see cref="MessageOf" />.
    /// </summary>
    /// <param name="index">The violated index.</param>
    /// <param name="valueOf">The colliding row's value of one of the index's properties, as it was written.</param>
    /// <param name="self">The colliding row's own key, so it is never the row it is said to collide with; null when unknown.</param>
    internal static string Named(
        IReadOnlyIndex index, Func<IReadOnlyProperty, object?> valueOf, IReadOnlyList<(IReadOnlyProperty, object?)>? self)
    {
        if (Of(index) is not { } namer)
        {
            return MessageOf(index);
        }

        try
        {
            using var ended = AmbientTransaction.LeaveIfEnded();
            using var read = ReadDb.CreateContext();
            return Where(read, namer, index, valueOf, self) is { } where && namer.Say(read, where) is { Length: > 0 } said
                ? said
                : Sentence();
        }
        catch (Exception unread) when (StoreSentence.Unsaid(unread))
        {
            return Sentence();
        }
    }

    /// <inheritdoc cref="Named" />
    internal static async Task<string> NamedAsync(
        IReadOnlyIndex index,
        Func<IReadOnlyProperty, object?> valueOf,
        IReadOnlyList<(IReadOnlyProperty, object?)>? self,
        CancellationToken cancellationToken)
    {
        if (Of(index) is not { } namer)
        {
            return MessageOf(index);
        }

        try
        {
            using var ended = AmbientTransaction.LeaveIfEnded();
            var read = ReadDb.CreateContext();
            await using (read.ConfigureAwait(false))
            {
                return Where(read, namer, index, valueOf, self) is { } where &&
                       await namer.SayAsync(read, where, cancellationToken).ConfigureAwait(false) is { Length: > 0 } said
                    ? said
                    : Sentence();
            }
        }
        catch (Exception unread) when (StoreSentence.Unsaid(unread))
        {
            return Sentence();
        }
    }

    /// <summary>The key of a row of <paramref name="type" />, read through <paramref name="valueOf" />, for <see cref="Named" />'s <c>self</c>.</summary>
    internal static List<(IReadOnlyProperty, object?)>? SelfOf(IReadOnlyEntityType type, Func<IReadOnlyProperty, object?> valueOf) =>
        type.FindPrimaryKey() is { } key ? [.. key.Properties.Select(p => (p, valueOf(p)))] : null;

    // The face's row holding the index's values — a NULL among them collides with nothing — kept by its filter.
    private static LambdaExpression? Where(
        DbContext read,
        IUniqueNamer namer,
        IReadOnlyIndex index,
        Func<IReadOnlyProperty, object?> valueOf,
        IReadOnlyList<(IReadOnlyProperty, object?)>? self)
    {
        if (read.Model.FindEntityType(namer.ReadType) is not { } face ||
            IndexProperties.Scalars<IReadOnlyProperty>(index.Properties) is not { } properties)
        {
            return null;
        }

        var values = properties.Select(p => (p, valueOf(p))).ToList();
        return values.Exists(static v => v.Item2 is null)
            ? null
            : ReadFaceRows.Where(face, [values], self, FilteredRows.Of(index));
    }

    private static (Type, string) KeyOf(IReadOnlyIndex index) =>
        (index.DeclaringEntityType.ClrType, string.Join('+', index.Properties.Select(static p => p.Name)));
}
