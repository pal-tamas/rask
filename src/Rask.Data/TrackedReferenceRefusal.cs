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
        // Looked up first: a refused Remove leaves the tracker part-way through the change.
        var deleted = context.Entry(entity);
        var tracked = TrackedReferences(context, deleted);

        // An optional reference EF Core would clear on its own, writing a row of another aggregate behind its back: the
        // database's refusal, said before it is asked. One declared ClearsOnDelete() is cleared by the save instead.
        // A soft delete keeps the row, and nothing names a row that is gone.
        if (deleted.Metadata.FindProperty(Columns.DeletedAt) is null &&
            TrackedReferences(context, deleted, Held) is { Count: > 0 } held && Sentence(deleted.Metadata, held) is { } refusal)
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

    // The relationships EF Core severs on a delete and cannot — required, and not cascading — that have a
    // tracked row on the other end. Not scanned at all for an entity nothing refers to that way.
    private static List<IForeignKey> TrackedReferences(DbContext context, EntityEntry deleted) =>
        TrackedReferences(context, deleted, Severs);

    private static List<IForeignKey> TrackedReferences(DbContext context, EntityEntry deleted, Func<IForeignKey, bool> which)
    {
        var severed = deleted.Metadata.GetReferencingForeignKeys().Where(which).ToList();
        if (severed.Count == 0)
        {
            return [];
        }

        var entries = context.ChangeTracker.Entries().Where(static entry => entry.State != EntityState.Deleted).ToList();
        return severed.FindAll(key => entries.Exists(entry => References(entry, key, deleted)));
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
