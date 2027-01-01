using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Tells the queries of every open page which aggregate types a save wrote, once the save is durable — and the
///     tenant and user rows, and the host's watchers.
/// </summary>
/// <remarks>
///     <para>
///         Collected in <c>SavingChanges</c>, because a deleted entity is detached once the save completes.
///         Reported in <c>SavedChanges</c> — or, when the save ran inside a transaction the caller opened, at
///         that transaction's commit, and dropped on its rollback. Reporting before the commit would let a
///         refetch on another connection read the rows as they were, and cache that until the next change.
///     </para>
///     <para>
///         Two sets per context, not one. EF commits the transaction it opens around a plain
///         <c>SaveChanges</c> BEFORE <c>SavedChanges</c> runs, so a commit handler that flushed everything
///         collected would report every ordinary save early and then again. Only a save that found a
///         transaction still open moves its types to the deferred set, and only the deferred set is flushed
///         on commit.
///     </para>
/// </remarks>
internal sealed class DataChangesInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private static readonly ConditionalWeakTable<IEntityType, TypeRoots> Roots = [];

    // The entities under each aggregate of a model. A page may read their rows on their own, `RefundLine.Where(…)`, and is told of a save as one
    // that reads the aggregate is: what it shows beside them may be the aggregate's too.
    private static readonly ConditionalWeakTable<IModel, Dictionary<Type, Type[]>> Under = [];

    private readonly ConditionalWeakTable<DbContext, HashSet<Type>> _collected = new();
    private readonly ConditionalWeakTable<DbContext, HashSet<Type>> _deferred = new();
    private readonly ISavedTypeWatcher[] _watchers;
    private readonly Core.Querying.LiveQueryTable _queries;

    /// <summary>An interceptor that tells the pages holding their queries in <paramref name="queries" />, and <paramref name="watchers" />.</summary>
    /// <param name="watchers">The host's watchers — the container's, as it builds this singleton.</param>
    /// <param name="queries">The container's open pages' queries.</param>
    public DataChangesInterceptor(IEnumerable<ISavedTypeWatcher> watchers, Core.Querying.LiveQueryTable queries)
    {
        _watchers = [.. watchers];
        _queries = queries;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        Saved(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        Saved(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Remove(_collected, eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Remove(_collected, eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        Flush(eventData.Context);

    Task IDbTransactionInterceptor.TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        Flush(eventData.Context);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        Remove(_deferred, eventData.Context);

    Task IDbTransactionInterceptor.TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        Remove(_deferred, eventData.Context);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) =>
        Remove(_deferred, eventData.Context);

    Task IDbTransactionInterceptor.TransactionFailedAsync(
        DbTransaction transaction, TransactionErrorEventData eventData, CancellationToken cancellationToken)
    {
        Remove(_deferred, eventData.Context);
        return Task.CompletedTask;
    }

    private void Collect(DbContext? context)
    {
        // Nothing is worth walking the tracker for unless an open page reads something, a picker has read it, the app's tenant and user rows are
        // held (a background job's save drops them as surely as a page's), or a host watcher watches.
        if (context is null || (!Core.Querying.LiveQueries.Any && !Core.Querying.LastSaves.IsOn && !CurrentRows.IsOn && _watchers.Length == 0))
        {
            return;
        }

        HashSet<Type>? types = null;
        foreach (var entry in context.ChangeTracker.Entries()
                     .Where(static e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            foreach (var root in Touched(entry).Where(root => Core.Querying.LiveQueries.IsRead(root) || Core.Querying.LastSaves.IsKept(root) || CurrentRows.Watches(root) || IsWatched(root)))
            {
                (types ??= []).Add(root);
            }
        }

        if (types is not null)
        {
            _collected.AddOrUpdate(context, types);
        }
    }

    // What a written row touches: the aggregate it belongs to, and the entities under that.
    private static IEnumerable<Type> Touched(EntityEntry entry) => WithEntities(entry.Context.Model, RootsOf(entry));

    private static IEnumerable<Type> WithEntities(IModel model, IEnumerable<Type> roots)
    {
        var under = Under.GetValue(model, static model => model.GetEntityTypes()
            .Where(static type => type.FindOwnership() is null && !typeof(IAggregate).IsAssignableFrom(type.ClrType))
            .SelectMany(static type => RootsOf(type).All.Where(root => root != type.ClrType).Select(root => (Root: root, Entity: type.ClrType)))
            .GroupBy(static held => held.Root)
            .ToDictionary(static held => held.Key, static held => held.Select(static one => one.Entity).Distinct().ToArray()));
        return roots.SelectMany(root => under.TryGetValue(root, out var entities) ? entities.Prepend(root) : [root]);
    }

    private void Saved(DbContext? context)
    {
        if (context is null || !_collected.TryGetValue(context, out var types))
        {
            return;
        }

        _collected.Remove(context);

        // Joined to a Db.Transaction: this context never sees the commit, its owner does.
        if (AmbientTransaction.Of(context) is { } ambient)
        {
            ambient.AfterCommit(() => Notify(types));
            return;
        }

        if (context.Database.CurrentTransaction is null)
        {
            Notify(types);
            return;
        }

        // Written, not yet committed: held until the caller's transaction ends one way or the other.
        _deferred.GetValue(context, static _ => []).UnionWith(types);
    }

    /// <summary>
    ///     Tells what a set write (<c>ExecuteUpdate</c>, <c>ExecuteDelete</c>) of <paramref name="type" /> wrote on
    ///     <paramref name="context" />, as a save's are told: once its <c>Db.Transaction</c> commits.
    /// </summary>
    internal void SetWritten(DbContext context, IEntityType type)
    {
        HashSet<Type> types = [.. WithEntities(context.Model, RootsOf(type).All)];
        if (AmbientTransaction.Of(context) is { } ambient)
        {
            ambient.AfterCommit(() => Notify(types));
            return;
        }

        Notify(types);
    }

    private void Flush(DbContext? context)
    {
        if (context is null || !_deferred.TryGetValue(context, out var types))
        {
            return;
        }

        _deferred.Remove(context);
        Notify(types);
    }

    private void Notify(HashSet<Type> types)
    {
        // What Tenant.Current and User.Current hold, before anybody can read it again as it was.
        CurrentRows.Saved(types);

        // What the host keeps across sessions, as surely: it watches aggregates, and the entities under them are the pages' to know.
        TellWatchers([.. types.Where(static type => typeof(IAggregate).IsAssignableFrom(type) || !typeof(IEntity).IsAssignableFrom(type))]);

        // Every open page of this database reading what the save wrote reads again, in its own session: the one that
        // saved, and every other. Another host in the process, and another test, reads another database.
        Core.Querying.QueryChanges.Saved(types, Core.Querying.QueryChanges.Next(), Clock.Now, _queries);
    }

    // Asked per changed row, so no closure: an app with no watcher pays one length check.
    private bool IsWatched(Type root)
    {
        for (var i = 0; i < _watchers.Length; i++)
        {
            if (_watchers[i].Watches(root))
            {
                return true;
            }
        }

        return false;
    }

    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "The save has committed: a watcher that throws must not surface as a failed save, or the caller "
                        + "retries a write that already happened.")]
    private void TellWatchers(HashSet<Type> types)
    {
        foreach (var watcher in _watchers.Where(watcher => types.Any(watcher.Watches)))
        {
            try
            {
                watcher.Saved(types);
            }
#pragma warning disable RCS1075 // deliberate swallow: a committed save must not surface as a failed one
            catch (Exception)
            {
                // See the justification above.
            }
#pragma warning restore RCS1075
        }
    }

    private static void Remove(ConditionalWeakTable<DbContext, HashSet<Type>> table, DbContext? context)
    {
        if (context is not null)
        {
            table.Remove(context);
        }
    }

    /// <summary>
    ///     The aggregates a row's save wrote: its type's root — or, for a child two aggregates may hold (a Chip under a
    ///     Driver or a Vehicle), the root of each parent the row is held by.
    /// </summary>
    /// <remarks>
    ///     Read off the row only where its type leaves the root open: one holding no parent key names every root its
    ///     type may have.
    /// </remarks>
    private static IEnumerable<Type> RootsOf(EntityEntry entry)
    {
        var roots = RootsOf(entry.Metadata);
        if (roots.Keys.Length == 0)
        {
            return roots.All;
        }

        var held = HeldBy.Of(entry, roots.Keys);
        return held.Count == 0 ? roots.All : held.Select(h => roots.Of(h.Key));
    }

    /// <summary>
    ///     The aggregates a row of <paramref name="entityType" /> may belong to: an owned type or a child entity reports
    ///     its root, found by walking foreign keys up to an <see cref="IAggregate" />; anything else reports itself.
    /// </summary>
    /// <remarks>
    ///     By metadata rather than through tracked entries, so a child saved without its root loaded still
    ///     names the root. Cached per type: the answer is a property of the model, not of the save.
    /// </remarks>
    private static TypeRoots RootsOf(IEntityType entityType) => Roots.GetValue(entityType, static type => TypeRoots.Of(type));
}
