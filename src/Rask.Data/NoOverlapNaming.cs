using System.Collections.Concurrent;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The sentence of a <c>NoOverlap(…, held =&gt; …)</c> rule: the row a refused one overlaps, read AFTER the rule's
///     check or the database said there is one, and named in the app's words — or, when no such row is the reader's to
///     see, the catalog's neutral sentence.
/// </summary>
/// <remarks>
///     <para>
///         One read, as <see cref="UniqueNaming" /> makes for a unique rule: the read face's first row of the same key
///         whose range overlaps the refused row's, among the rows the rule holds (its <c>Where(…)</c>, and not a
///         soft-deleted one), never the refused row itself nor a row the same save changes — on a fresh read context,
///         after EF Core has rolled the failed save back, so it never runs in an aborted transaction.
///     </para>
///     <para>
///         Through the tenant in flight: a row of another tenant's is never named. A key part the face does not carry —
///         the tenant copy a child keeps (<c>WithinRootTenant()</c>) — is left to the face's tenant filter.
///     </para>
///     <para>
///         The function is kept beside the model rather than in it, by entity and rule name, as
///         <see cref="NoOverlapRows" /> keeps a filter's C#: a delegate is no value a migration's snapshot can write. The
///         rule carries the neutral English as its message.
///     </para>
/// </remarks>
internal static class NoOverlapNaming
{
    private static readonly ConcurrentDictionary<(Type Entity, string Rule), IUniqueNamer> Namers = new();

    /// <summary>Records that the rule <paramref name="rule" /> of <paramref name="entity" /> names the row it overlaps.</summary>
    internal static void Remember(Type entity, string rule, IUniqueNamer namer) => Namers[(entity, rule)] = namer;

    /// <summary>The namer of the rule, declared on <paramref name="type" /> or a type it derives from; null for a constant message.</summary>
    internal static IUniqueNamer? Of(IReadOnlyEntityType type, string rule)
    {
        for (IReadOnlyEntityType? at = type; at is not null; at = at.BaseType)
        {
            if (Namers.TryGetValue((at.ClrType, rule), out var namer))
            {
                return namer;
            }
        }

        return null;
    }

    /// <summary>What a refused row is told when no row is named: the rule's constant, or the neutral sentence.</summary>
    internal static string Unnamed(IReadOnlyEntityType type, NoOverlapRule rule) =>
        Of(type, rule.Name) is null ? rule.Message : UniqueNaming.Sentence();

    /// <summary>
    ///     The app's sentence about the row <paramref name="held" /> overlaps, read now — or null when the rule names no
    ///     row, or none is the reader's to see.
    /// </summary>
    /// <param name="type">The refused row's entity.</param>
    /// <param name="rule">The rule it breaks.</param>
    /// <param name="held">What the refused row holds for the rule.</param>
    /// <param name="apart">The keys of the rows that may not be named: the refused row's own, and those the save changes.</param>
    internal static string? Named(
        IReadOnlyEntityType type, NoOverlapRule rule, NoOverlapRulesOfSave.Span held, IReadOnlyList<IReadOnlyList<(IReadOnlyProperty Property, object? Value)>> apart)
    {
        if (Of(type, rule.Name) is not { } namer)
        {
            return null;
        }

        try
        {
            using var ended = AmbientTransaction.LeaveIfEnded();
            using var read = ReadDb.CreateContext();
            return Where(read, namer, type, rule, held, apart) is { } where && namer.Say(read, where) is { Length: > 0 } said ? said : null;
        }
        catch (Exception unread) when (StoreSentence.Unsaid(unread))
        {
            return null;
        }
    }

    /// <inheritdoc cref="Named" />
    internal static async Task<string?> NamedAsync(
        IReadOnlyEntityType type,
        NoOverlapRule rule,
        NoOverlapRulesOfSave.Span held,
        IReadOnlyList<IReadOnlyList<(IReadOnlyProperty Property, object? Value)>> apart,
        CancellationToken cancellationToken)
    {
        if (Of(type, rule.Name) is not { } namer)
        {
            return null;
        }

        try
        {
            using var ended = AmbientTransaction.LeaveIfEnded();
            var read = ReadDb.CreateContext();
            await using (read.ConfigureAwait(false))
            {
                return Where(read, namer, type, rule, held, apart) is { } where &&
                       await namer.SayAsync(read, where, cancellationToken).ConfigureAwait(false) is { Length: > 0 } said
                    ? said
                    : null;
            }
        }
        catch (Exception unread) when (StoreSentence.Unsaid(unread))
        {
            return null;
        }
    }

    // The face's row of the same key whose range overlaps the held one, kept by the rule — or null when the face lacks a
    // column the question needs.
    private static LambdaExpression? Where(
        DbContext read,
        IUniqueNamer namer,
        IReadOnlyEntityType write,
        NoOverlapRule rule,
        NoOverlapRulesOfSave.Span held,
        IReadOnlyList<IReadOnlyList<(IReadOnlyProperty Property, object? Value)>> apart)
    {
        if (read.Model.FindEntityType(namer.ReadType) is not { } face)
        {
            return null;
        }

        var row = Expression.Parameter(face.ClrType, "row");
        Expression where = Expression.Constant(true);
        for (var i = 0; i < rule.KeyPaths.Count; i++)
        {
            if (ReadFaceRows.At(face, row, PropertyAt(write, rule.KeyPaths[i])) is { } key)
            {
                where = Expression.AndAlso(where, Expression.Equal(key, QueryParameter.Of(held.Keys[i], key.Type)));
            }
            else if (!string.Equals(rule.KeyPaths[i], Columns.TenantId, StringComparison.Ordinal))
            {
                return null;
            }
        }

        if (ReadFaceRows.At(face, row, PropertyAt(write, rule.FromPath)) is not { } from ||
            ReadFaceRows.At(face, row, PropertyAt(write, rule.ToPath)) is not { } to)
        {
            return null;
        }

        where = Expression.AndAlso(where, NoOverlapRulesOfSave.Overlapping(from, to, held));

        // The read lifts the soft delete's filter, as a unique rule's does; a deleted row frees its range here.
        if (ConventionRegistry.Has(write.ClrType, TraitSet.SoftDelete) && write.FindProperty(Columns.DeletedAt) is { } deletedAt &&
            ReadFaceRows.At(face, row, deletedAt) is { } deleted)
        {
            where = Expression.AndAlso(where, Expression.Equal(deleted, Expression.Constant(null, deleted.Type)));
        }

        if (NoOverlapRows.Of(write.ClrType, rule.Name) is { } kept)
        {
            where = Expression.AndAlso(where, ReadFaceRows.Rebind(kept, row));
        }

        foreach (var other in apart)
        {
            if (Same(face, row, other) is not { } same)
            {
                return null;
            }

            where = Expression.AndAlso(where, Expression.Not(same));
        }

        return Expression.Lambda(where, row);
    }

    private static Expression? Same(IEntityType face, ParameterExpression row, IReadOnlyList<(IReadOnlyProperty Property, object? Value)> key)
    {
        Expression? same = null;
        foreach (var (property, value) in key)
        {
            if (ReadFaceRows.At(face, row, property) is not { } at)
            {
                return null;
            }

            var equal = Expression.Equal(at, QueryParameter.Of(value, at.Type));
            same = same is null ? equal : Expression.AndAlso(same, equal);
        }

        return same;
    }

    // A property of the entity, or a member of one of its value objects (Period.From).
    private static IReadOnlyProperty PropertyAt(IReadOnlyEntityType type, string path)
    {
        var dot = path.IndexOf('.', StringComparison.Ordinal);
        return dot < 0
            ? type.FindProperty(path)!
            : type.FindComplexProperty(path[..dot])!.ComplexType.FindProperty(path[(dot + 1)..])!;
    }
}
