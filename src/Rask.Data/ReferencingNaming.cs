using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The sentence of a refused delete declared with <c>WhenReferenced&lt;TReferencing&gt;(refs =&gt; …)</c>: how many rows
///     of <c>TReferencing</c> still point at the deleted one, and the first of them as its read face — read AFTER the database
///     refused the delete, and worded by the app.
/// </summary>
/// <remarks>
///     <para>
///         The database still decides; only a refusal pays for the read — a count and the first row by the face's key, over
///         the foreign key's columns, on a fresh read context once EF Core has rolled the failed save back. Through the
///         tenant in flight, with the soft delete's filter lifted (a row only marked deleted still points): a row of
///         another tenant is neither counted nor named. When none is left to name — or the read fails, or the app's sentence
///         throws — the relationship's own sentence answers, else the entity's <c>WhenReferenced("…")</c>, else the strings
///         catalog's <c>ValidationInUse</c>.
///     </para>
///     <para>Kept beside the model, as <see cref="UniqueNaming" /> keeps its own: a delegate is no value for a migration's snapshot.</para>
/// </remarks>
internal static class ReferencingNaming
{
    /// <summary>The neutral sentence, in English: the strings catalog's <c>ValidationInUse</c>.</summary>
    internal const string Message = "This is still in use, so it cannot be deleted.";

    private static readonly MethodInfo ReadMethod =
        ((MethodCallExpression)((Expression<Func<(int, object?)>>)(() => Read<object>(null!, null!))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly MethodInfo ReadAsyncMethod =
        ((MethodCallExpression)((Expression<Func<Task<(int, object?)>>>)(() => ReadAsync<object>(null!, null!, default))).Body)
        .Method.GetGenericMethodDefinition();

    private static readonly ConcurrentDictionary<(Type Principal, Type Referencing), IReferencingNamer> Namers = new();

    /// <summary>
    ///     The neutral sentence in the reader's language — <c>RaskString.ValidationInUse</c> through the strings catalog,
    ///     which the host puts here; the English without one.
    /// </summary>
    internal static Func<string> Sentence { get; set; } = static () => Message;

    /// <summary>Records that a refused delete of <paramref name="principal" /> words its referencing rows through <paramref name="namer" />.</summary>
    internal static void Remember(Type principal, IReferencingNamer namer) => Namers[(principal, namer.Referencing)] = namer;

    /// <summary>The namer of the rows <paramref name="key" /> holds onto its principal, or null.</summary>
    internal static IReferencingNamer? Of(IReadOnlyForeignKey key)
    {
        if (Namers.IsEmpty)
        {
            return null;
        }

        for (var principal = key.PrincipalEntityType; principal is not null; principal = principal.BaseType)
        {
            for (var referencing = key.DeclaringEntityType.ClrType; referencing is not null; referencing = referencing.BaseType)
            {
                if (Namers.TryGetValue((principal.ClrType, referencing), out var namer))
                {
                    return namer;
                }
            }
        }

        return null;
    }

    /// <summary>What a delete refused by <paramref name="key" /> says when no row is named.</summary>
    internal static string NeutralOf(IReadOnlyForeignKey key) =>
        ReferencedDelete.SentenceOf(key) ?? ReferencedDelete.GeneralSentenceOf(key.PrincipalEntityType) ?? Sentence();

    /// <summary>
    ///     What the refused delete of the rows keyed <paramref name="deleted" /> says of the rows <paramref name="key" /> holds
    ///     onto them, through its namer; null when it has none.
    /// </summary>
    /// <param name="key">The relationship the database refused the delete by.</param>
    /// <param name="deleted">The principal key's values of each row being deleted.</param>
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is a read face the generated registry roots, mapped by the read context.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a read face, always a reference type.")]
    internal static string? Named(IForeignKey key, IReadOnlyList<object?[]> deleted)
    {
        if (Of(key) is not { } namer)
        {
            return null;
        }

        try
        {
            using var ended = AmbientTransaction.LeaveIfEnded();
            using var read = ReadDb.CreateContext();
            if (Where(read, key, deleted) is not var (face, where))
            {
                return NeutralOf(key);
            }

            var (count, first) = ((int, object?))ReadMethod.MakeGenericMethod(face).Invoke(null, [read, where])!;
            return Said(namer, key, count, first);
        }
        catch (Exception unread) when (StoreSentence.Unsaid(Unwrapped(unread)))
        {
            return NeutralOf(key);
        }
    }

    /// <inheritdoc cref="Named" />
    [UnconditionalSuppressMessage("Trimming", "IL2060",
        Justification = "The type argument is a read face the generated registry roots, mapped by the read context.")]
    [UnconditionalSuppressMessage("AOT", "IL3050",
        Justification = "As above: a read face, always a reference type.")]
    internal static async Task<string?> NamedAsync(IForeignKey key, IReadOnlyList<object?[]> deleted, CancellationToken cancellationToken)
    {
        if (Of(key) is not { } namer)
        {
            return null;
        }

        try
        {
            using var ended = AmbientTransaction.LeaveIfEnded();
            var read = ReadDb.CreateContext();
            await using (read.ConfigureAwait(false))
            {
                if (Where(read, key, deleted) is not var (face, where))
                {
                    return NeutralOf(key);
                }

                var (count, first) = await ((Task<(int, object?)>)ReadAsyncMethod.MakeGenericMethod(face)
                    .Invoke(null, [read, where, cancellationToken])!).ConfigureAwait(false);
                return Said(namer, key, count, first);
            }
        }
        catch (Exception unread) when (StoreSentence.Unsaid(Unwrapped(unread)))
        {
            return NeutralOf(key);
        }
    }

    private static string Said(IReferencingNamer namer, IReadOnlyForeignKey key, int count, object? first) =>
        count > 0 && first is not null && namer.Say(count, first) is { Length: > 0 } said ? said : NeutralOf(key);

    private static Exception Unwrapped(Exception failure) =>
        failure is TargetInvocationException { InnerException: { } inner } ? inner : failure;

    // The read face of the referencing rows, and the condition that they point at one of the deleted rows.
    [return: DynamicallyAccessedMembers(DataTrimming.Entity)]
    private static Type? FaceOf(IReadOnlyForeignKey key) => ReadModelRegistry.ReadTypeOf(key.DeclaringEntityType.ClrType);

    private static (Type Face, LambdaExpression Where)? Where(DbContext read, IForeignKey key, IReadOnlyList<object?[]> deleted)
    {
        if (deleted.Count == 0 || FaceOf(key) is not { } face || read.Model.FindEntityType(face) is not { } entity)
        {
            return null;
        }

        var anyOf = deleted
            .Select(values => (IReadOnlyList<(IReadOnlyProperty, object?)>)[.. key.Properties.Select((p, i) => ((IReadOnlyProperty)p, values[i]))])
            .ToList();

        return ReadFaceRows.Where(entity, anyOf) is { } where ? (face, where) : null;
    }

    private static (int Count, object? First) Read<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(DbContext read, LambdaExpression where)
        where TRead : class
    {
        var count = ReadFaceRows.Rows<TRead>(read, where).Count();
        return count == 0 ? (0, null) : (count, ReadFaceRows.Ordered<TRead>(read, where).FirstOrDefault());
    }

    private static async Task<(int Count, object? First)> ReadAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        DbContext read, LambdaExpression where, CancellationToken cancellationToken)
        where TRead : class
    {
        var count = await ReadFaceRows.Rows<TRead>(read, where).CountAsync(cancellationToken).ConfigureAwait(false);
        return count == 0
            ? (0, null)
            : (count, await ReadFaceRows.Ordered<TRead>(read, where).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false));
    }
}
