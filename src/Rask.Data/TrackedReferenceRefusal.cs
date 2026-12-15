using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Stages a delete, and says the declared sentence when EF Core refuses it before the database is asked.
/// </summary>
/// <remarks>
///     A context that is already tracking a row which references the one being deleted, through a required
///     relationship that does not cascade, refuses in <c>Remove</c> itself — an
///     <see cref="InvalidOperationException" /> with no code to recognise it by. It is the same refusal the
///     database would have made, so it is answered with the same sentence, found from the rows that were
///     tracked rather than from the exception's text. An optional one EF Core does not refuse: it nulls the tracked
///     row's key, and the save would write it — so that row is refused here too, as the database refuses the rows it
///     does not track. A reference declared <c>ClearsOnDelete()</c> is the exception: the save clears it
///     (<see cref="ReferenceClearing" />).
/// </remarks>
internal static class TrackedReferenceRefusal
{
    /// <summary>Marks <paramref name="entity" /> deleted in <paramref name="context" />.</summary>
    /// <exception cref="UnprocessableContent">
    ///     A tracked row still references it, and the model says what that means.
    /// </exception>
    internal static void Remove(DbContext context, object entity)
    {
        // Looked up first: a refused Remove leaves the tracker part-way through the change. The aggregate's parts go with
        // it, so a row that names one of them is asked about as one that names the root is.
        var deleted = context.Entry(entity);
        var parts = WithParts(context, deleted, 0).ToList();
        var tracked = TrackedReferences(context, parts, Severs);

        // An optional reference EF Core would clear on its own, writing a row of another aggregate behind its back: the
        // database's refusal, said before it is asked. One declared ClearsOnDelete() is cleared by the save instead.
        // A soft delete keeps the row, and nothing names a row that is gone.
        if (deleted.Metadata.FindProperty(Columns.DeletedAt) is null &&
            TrackedReferences(context, parts, Held) is { Count: > 0 } held && Sentence(deleted.Metadata, held) is { } refusal)
        {
            throw new InUse([refusal]);
        }

        try
        {
            context.Remove(entity);
        }
        catch (InvalidOperationException refused) when (tracked.Count > 0)
        {
            if (Sentence(context.Entry(entity).Metadata, tracked) is { } failure)
            {
                throw new InUse([failure], refused);
            }

            throw;
        }
    }

    private static Wire.FieldFailure? Sentence(IEntityType deleted, List<IForeignKey> tracked)
    {
        var source = tracked is [var only] ? only.GetConstraintName() : deleted.ShortName();

        return tracked.Select(ReferencedDelete.SentenceFor).FirstOrDefault() is { } message
            ? ReferencedDelete.About(message, source)
            : null;
    }

    // The relationships of `which` kind that have a tracked row — one that is no part of the deleted aggregate — on the
    // other end of the root or of one of its parts. Not scanned at all for an aggregate nothing refers to that way.
    private static List<IForeignKey> TrackedReferences(DbContext context, List<EntityEntry> parts, Func<IForeignKey, bool> which)
    {
        var keyed = parts
            .SelectMany(part => part.Metadata.GetReferencingForeignKeys().Where(which).Select(key => (Key: key, Part: part)))
            .ToList();
        if (keyed.Count == 0)
        {
            return [];
        }

        var own = new HashSet<object>(parts.Select(static p => p.Entity), ReferenceEqualityComparer.Instance);
        var entries = context.ChangeTracker.Entries()
            .Where(entry => entry.State != EntityState.Deleted && !own.Contains(entry.Entity))
            .ToList();
        return [.. keyed.Where(k => entries.Exists(entry => References(entry, k.Key, k.Part))).Select(static k => k.Key).Distinct()];
    }

    // The root and every part it holds as the context tracks them now, as deep as an aggregate nests.
    private static IEnumerable<EntityEntry> WithParts(DbContext context, EntityEntry entry, int depth)
    {
        yield return entry;
        if (depth >= 4)
        {
            yield break;
        }

        foreach (var navigation in entry.Metadata.GetNavigations()
                     .Where(static n => n.IsCollection && AggregateChildren.IsChild(n.TargetEntityType.ClrType)))
        {
            if (entry.Collection(navigation.Name).CurrentValue is not { } children)
            {
                continue;
            }

            foreach (var child in children)
            {
                foreach (var part in WithParts(context, context.Entry(child), depth + 1))
                {
                    yield return part;
                }
            }
        }
    }

    private static bool Severs(IForeignKey key) =>
        key is { IsRequired: true, IsOwnership: false } &&
        key.DeleteBehavior is DeleteBehavior.Restrict or DeleteBehavior.NoAction
            or DeleteBehavior.ClientSetNull or DeleteBehavior.SetNull;

    // An optional key that refuses in the database — NoAction, Restrict — and that EF Core nulls on a tracked row instead.
    private static bool Held(IForeignKey key) =>
        key is { IsRequired: false, IsOwnership: false } &&
        key.DeleteBehavior is DeleteBehavior.Restrict or DeleteBehavior.NoAction &&
        !ReferenceClearing.Clears(key);

    private static bool References(EntityEntry dependent, IForeignKey key, EntityEntry principal)
    {
        if (!key.DeclaringEntityType.IsAssignableFrom(dependent.Metadata))
        {
            return false;
        }

        for (var i = 0; i < key.Properties.Count; i++)
        {
            var value = dependent.Property(key.Properties[i].Name).CurrentValue;
            if (!Equals(value, principal.Property(key.PrincipalKey.Properties[i].Name).CurrentValue))
            {
                return false;
            }
        }

        return true;
    }
}
