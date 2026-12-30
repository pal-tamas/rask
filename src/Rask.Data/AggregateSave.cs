using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Saving an aggregate the caller holds — <c>await order.Save()</c> — whether it came from
///     <c>Order.Find(id)</c> or was just built.
/// </summary>
/// <remarks>
///     <para>
///         The aggregate is not tracked between <c>Find</c> and <c>Save</c>: no context is held open while a
///         page or a handler works on it. <c>Find</c> remembers the values it read instead, beside the
///         aggregate and for exactly as long as it lives, and the save writes only what differs from them —
///         so a column somebody else changed meanwhile, and this code did not touch, keeps their value. A
///         child that is new is inserted, and a child no longer held is deleted. Every successful save remembers
///         what it wrote the same way, so the row is read once however many times it is saved.
///     </para>
///     <para>
///         Nothing is read again to write it. The <c>Version</c> compared is the one the caller READ, so a save built
///         on a stale copy is refused with the whole-form <c>UnprocessableContent</c> of <see cref="StaleWrite" />, and so
///         is one whose row (or a changed child's) is gone.
///     </para>
/// </remarks>
internal static class AggregateSave
{
    // What each aggregate looked like when it was read or last saved: the values of every entity in it, by the name of its
    // type in the model and its key, shadow columns included.
    private static readonly ConditionalWeakTable<object, Dictionary<(string, string), PropertyValues>> AsRead = new();

    // The aggregates staged on a context, remembered once that context's save succeeds.
    private static readonly ConditionalWeakTable<DbContext, List<object>> Staged = new();

    /// <summary>Remembers <paramref name="aggregate" /> as <paramref name="context" /> tracks it now.</summary>
    internal static void Remember(DbContext context, object aggregate)
    {
        AsRead.AddOrUpdate(aggregate, ValuesOf(context, aggregate));
        StoredAggregates.Mark(aggregate);
    }

    // Copies of the values of every entity in the aggregate as the context tracks it: every column, declared or not.
    private static Dictionary<(string, string), PropertyValues> ValuesOf(DbContext context, object aggregate)
    {
        var copies = new Dictionary<(string, string), PropertyValues>();

        foreach (var (type, key, entity) in Walk(context.Entry(aggregate).Metadata, aggregate))
        {
            copies[(type.Name, key)] = ISharedRow.Of(context, entity, type).CurrentValues.Clone();
        }

        return copies;
    }

    /// <summary>What is remembered of <paramref name="aggregate" />, or <see langword="null" /> when nothing is.</summary>
    internal static object? ReadOf(object aggregate) => AsRead.TryGetValue(aggregate, out var read) ? read : null;

    // What is remembered of the aggregate, when it was remembered through the model this context has. EF Core keeps the
    // models of every context sharing its internal services in one cache of bounded size, and builds one again of the
    // same shape once the cache has let it go: the values read through the first instance are refused by the second ("the property 'Id'
    // belongs to the type 'Shop', but is being used with an instance of type 'Shop'"). Such an aggregate is saved as one
    // whose read was never seen — over the row as it is now, its Version still the one it was read at.
    private static Dictionary<(string, string), PropertyValues>? RememberedFor(DbContext context, object aggregate)
    {
        if (!AsRead.TryGetValue(aggregate, out var read))
        {
            return null;
        }

        var model = context.Model;
        return read.Values.Any(remembered => !ReferenceEquals(remembered.StructuralType.Model, model)) ? null : read;
    }

    /// <summary>Puts back what <see cref="ReadOf" /> gave, after a <c>Db.Transaction</c> attempt rolled back (AttemptUndo).</summary>
    internal static void ResetRead(object aggregate, object? read)
    {
        if (read is Dictionary<(string, string), PropertyValues> copies)
        {
            AsRead.AddOrUpdate(aggregate, copies);
        }
        else
        {
            AsRead.Remove(aggregate);
        }
    }

    /// <summary>
    ///     Remembers what a save of <paramref name="context" /> wrote for each aggregate staged on it — the caller's
    ///     <c>SaveChangesAsync</c> after <c>Save(db)</c> included — so its next save reads nothing.
    /// </summary>
    internal static void RememberSaved(DbContext context)
    {
        if (!Staged.TryGetValue(context, out var staged) || staged.Exists(a => IsUnaccepted(context, a)))
        {
            // Saved with its changes not accepted yet — an attempt of SaveUnit's under a retrying strategy, which may
            // still roll back: SaveUnit asks again once it committed and accepted them.
            return;
        }

        Staged.Remove(context);

        foreach (var aggregate in staged)
        {
            if (context.Entry(aggregate).State == EntityState.Unchanged)
            {
                Remember(context, aggregate);
            }
        }
    }

    private static bool IsUnaccepted(DbContext context, object aggregate) =>
        context.Entry(aggregate).State is EntityState.Added or EntityState.Modified or EntityState.Deleted;

    /// <summary>Saves through a context of its own, and remembers what was written for the next save.</summary>
    internal static async Task SaveAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        TEntity aggregate, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);

        await StageAsync(context, aggregate, cancellationToken).ConfigureAwait(false);
        await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);

        RememberUnlessKnown(context, aggregate);
    }

    /// <summary>
    ///     Remembers what <paramref name="context" /> has just saved of <paramref name="aggregate" />: done already by the
    ///     interceptor of a context that has Rask's; the caller's own may not.
    /// </summary>
    internal static void RememberUnlessKnown(DbContext context, object aggregate)
    {
        if (!AsRead.TryGetValue(aggregate, out _))
        {
            Remember(context, aggregate);
        }
    }

    /// <summary>Stages the save on <paramref name="context" />, for its owner to commit.</summary>
    internal static async Task StageAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, TEntity aggregate, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        // Before the row is looked for: with no tenant resolved it would only be reported as deleted.
        TenantInFlight.DemandForWrite(typeof(TEntity));

        // What every write of it asks, before any read — an insert or a save over a stored one alike. A step's rule or
        // Create's guards the generated entry a user calls, which asked it already; a new aggregate the app's own code
        // built and saves is not asked Create's.
        await DemandSave(aggregate, cancellationToken).ConfigureAwait(false);

        var entry = context.Entry(aggregate);
        Staged.GetOrCreateValue(context).Add(aggregate);

        // Loaded through this very context: its own change tracking already knows what to write.
        if (entry.State != EntityState.Detached)
        {
            return;
        }

        // A key the database generates and has not yet, or one code made and nothing has read or saved: it was never
        // saved, so there is no row to look for.
        if (!entry.IsKeySet || StoredAggregates.IsNew(context, aggregate))
        {
            context.Add(aggregate);
            return;
        }

        var keyValues = KeyOf(entry.Metadata, aggregate);

        // What was read or last saved is what the save is compared with, and the row is not read again.
        if (RememberedFor(context, aggregate) is { } read)
        {
            StageOver(context, entry, aggregate, read);
            return;
        }

        // Stored, but nothing remembered of it — staged on a context of the caller's whose save was never seen, or
        // remembered through a model EF Core has since built again (RememberedFor).
        if (await StoredNow<TEntity>(context, keyValues, cancellationToken).ConfigureAwait(false) is not { } stored)
        {
            if (await AggregateLoad.ExistsIgnoringFiltersAsync<TEntity>(context, keyValues, cancellationToken)
                    .ConfigureAwait(false))
            {
                throw DeletedSinceRead<TEntity>(keyValues);
            }

            // No row after all — one whose first save was refused after it was marked, say: an insert.
            context.Add(aggregate);
            return;
        }

        StageOver(context, entry, aggregate, stored);
    }

    // The values of the row as it is stored now, null for none: read through the context the save goes through, which may be
    // in a transaction that wrote it, and tracked while they are copied — a column the class does not declare is on no
    // object. What the read brought is let go of, for the aggregate in hand to be attached; what was tracked before stays.
    private static async Task<Dictionary<(string, string), PropertyValues>?> StoredNow<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, object?[] keyValues, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        var tracker = context.ChangeTracker;
        var detecting = tracker.AutoDetectChangesEnabled;
        tracker.AutoDetectChangesEnabled = false;
        try
        {
            var before = tracker.Entries().Select(static e => e.Entity).ToHashSet(ReferenceEqualityComparer.Instance);
            var stored = await AggregateLoad.FindAsync<TEntity>(context, keyValues, cancellationToken, tracked: true).ConfigureAwait(false);
            var values = stored is null ? null : ValuesOf(context, stored);
            foreach (var brought in tracker.Entries().Where(e => !before.Contains(e.Entity)).ToList())
            {
                brought.State = EntityState.Detached;
            }

            return values;
        }
        finally
        {
            tracker.AutoDetectChangesEnabled = detecting;
        }
    }

    // The save's roles before anything else, then its policy, asked of the aggregate being saved.
    private static ValueTask DemandSave<TEntity>(TEntity aggregate, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        WriteAuthorization.DemandNow(typeof(TEntity), aggregate, WriteAuthorization.Save);
        return WriteAuthorization.Demand(typeof(TEntity), aggregate, WriteAuthorization.Save, cancellationToken);
    }

    /// <summary>
    ///     Stages the delete of the aggregate the caller holds — <c>await file.Delete()</c> — from what was read: the row
    ///     and its children, with no read first.
    /// </summary>
    /// <exception cref="InvalidOperationException">It was never saved, so there is no row to delete.</exception>
    /// <exception cref="NotFound">Its row is gone and no Version can say so at the commit.</exception>
    internal static async Task StageDeleteAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        DbContext context, TEntity aggregate, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        TenantInFlight.DemandForWrite(typeof(TEntity));

        var entry = context.Entry(aggregate);

        if (entry.State == EntityState.Detached)
        {
            if (!entry.IsKeySet || StoredAggregates.IsNew(context, aggregate))
            {
                throw new InvalidOperationException(
                    $"This {typeof(TEntity).Name} has never been saved, so there is no row to delete. Let it go instead.");
            }

            var keyValues = KeyOf(entry.Metadata, aggregate);

            if (RememberedFor(context, aggregate) is { } read)
            {
                StageOver(context, entry, aggregate, read);
            }
            else
            {
                var stored = await StoredNow<TEntity>(context, keyValues, cancellationToken).ConfigureAwait(false)
                             ?? throw DeletedSinceRead<TEntity>(keyValues);
                StageOver(context, entry, aggregate, stored);
            }
        }

        // The Version stays the one read: a row changed or deleted since is refused at the commit.
        TrackedReferenceRefusal.Remove(context, aggregate);
    }

    // Deleted since it was read, so there is nothing to save it over: not there, as Find would say.
    private static NotFound DeletedSinceRead<TEntity>(object?[] keyValues) =>
        MissingSentence.NotFound(typeof(TEntity), keyValues is [{ } one] ? one : string.Join(", ", keyValues));

    // Attaches the aggregate over the row it replaces, so only what this code changed is written. `read` is what every
    // entity of the aggregate looked like when it was read or last saved — or, with nothing remembered, as it is stored.
    private static void StageOver(
        DbContext context,
        EntityEntry entry,
        object aggregate,
        Dictionary<(string, string), PropertyValues> read)
    {
        var rootType = entry.Metadata;

        // A context the caller commits may never commit, so what it writes is remembered only once it does.
        AsRead.Remove(aggregate);

        var version = rootType.FindProperty(Columns.Version) is { } token
            ? entry.Property(token.Name).CurrentValue
            : null;

        Attach(context, rootType, aggregate);

        var held = new HashSet<(string, string)>();

        foreach (var (type, key, entity) in Walk(rootType, aggregate))
        {
            held.Add((type.Name, key));
            var tracked = ISharedRow.Of(context, entity, type);

            if (!read.TryGetValue((type.Name, key), out var original))
            {
                // Its key was assigned in its constructor, so Attach took it for an existing row.
                tracked.State = EntityState.Added;
            }
            else
            {
                // A row keyed by its parent's key and its own parts was built anew with a key of a stored row: Attach
                // took the parent part it had not been given yet for a new row, but the key names the stored one.
                if (tracked.State == EntityState.Added)
                {
                    tracked.State = EntityState.Unchanged;
                }

                // Original = as read, so only what this code changed is written.
                Restore(tracked, original);
            }
        }

        foreach (var (key, asRead) in read)
        {
            // Only what was read and let go: a child somebody added since was never this code's to delete.
            if (!held.Contains(key))
            {
                // Entry, not Remove: Remove would attach a whole graph beside the live one. The child is rebuilt from its
                // values, to be deleted by its key.
                var removed = asRead.ToObject();
                var gone = ISharedRow.Of(context, removed, (IReadOnlyEntityType)asRead.StructuralType);
                gone.State = EntityState.Deleted;
                Restore(gone, asRead);
                TakeOut(context, gone);
                ChildWrites.LetGoByItsRoot(removed, aggregate);
            }
        }

        if (version is not null)
        {
            entry.Property(Columns.Version).OriginalValue = version;
        }
    }

    // A link names its owner itself, so EF Core puts even a deleted one back into the owner's list: out again, as the rules of the
    // save, and whoever holds the aggregate after it, read the list as the aggregate left it.
    private static void TakeOut(DbContext context, EntityEntry link)
    {
        if (link.Entity is not ISharedRow ||
            link.Metadata.GetForeignKeys().FirstOrDefault(static key => key.PrincipalToDependent is not null) is not { Properties: [var owner] } held ||
            TrackedPrincipals.Find(context, held, [link.Property(owner.Name).OriginalValue]) is not { } holder)
        {
            return;
        }

        held.PrincipalToDependent!.GetCollectionAccessor()!.Remove(holder.Entity, link.Entity);
    }

    // A column the type does not declare — the TenantId of a root that belongs to a numbered tenant, a child's foreign key — is not on the
    // object attached, so it is put back as read: the tenant check reads it, and a save must not null it.
    private static void Restore(EntityEntry tracked, PropertyValues read)
    {
        tracked.OriginalValues.SetValues(read);

        if (tracked.State == EntityState.Deleted)
        {
            return;
        }

        foreach (var shadow in tracked.Metadata.GetProperties()
                     .Where(static p => p.IsShadowProperty() && !p.IsKey()))
        {
            var column = tracked.Property(shadow);

            // The key to the parent it hangs under: given by the attach, and another one for a child that moved. A foreign
            // key nothing in the aggregate gives — its tenant, a table no navigation leads to — is as undeclared as any column.
            if (shadow.IsForeignKey() && !Equals(column.CurrentValue, shadow.Sentinel))
            {
                continue;
            }

            column.CurrentValue = read[shadow];
            column.IsModified = false;
        }
    }

    // Attaching fixes each child up into its holder's collection, so a read-only one is swapped first.
    private static void Attach(DbContext context, IEntityType rootType, object aggregate)
    {
        var walked = Walk(rootType, aggregate).ToList();
        foreach (var (type, _, entity) in walked)
        {
            WritableChildren.Ensure(type, entity);
        }

        context.Attach(aggregate);

        // An aggregate in hand was loaded whole: an empty list of it is empty, not one that was never read.
        foreach (var (type, _, entity) in walked)
        {
            OneOrManyCheck.MarkLoaded(context, type, entity);
        }
    }

    // The root and every child entity it holds, at any depth — not value collections, which are columns.
    private static IEnumerable<(IEntityType Type, string Key, object Entity)> Walk(IEntityType rootType, object root)
    {
        var pending = new Stack<(IEntityType, object)>();
        pending.Push((rootType, root));

        while (pending.Count > 0)
        {
            var (type, entity) = pending.Pop();

            yield return (type, string.Join('\u001f', KeyOf(type, entity)), entity);

            foreach (var navigation in type.GetNavigations())
            {
                var target = navigation.TargetEntityType;

                if (target.IsOwned() || !AggregateChildren.IsChild(target.ClrType))
                {
                    continue;
                }

                switch (navigation.GetGetter().GetClrValue(entity))
                {
                    case IEnumerable children when navigation.IsCollection:
                        foreach (var child in children)
                        {
                            pending.Push((target, child));
                        }

                        break;
                    case { } child:
                        pending.Push((target, child));
                        break;
                }
            }
        }
    }

    private static object?[] KeyOf(IEntityType type, object entity) =>
        [.. type.FindPrimaryKey()!.Properties.Select(p => p.GetGetter().GetClrValue(entity))];
}
