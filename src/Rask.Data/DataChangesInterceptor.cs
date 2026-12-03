using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <summary>
///     Tells the current session's <see cref="IDataChanges" /> which aggregate types a save wrote, once the
///     save is durable.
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

    private readonly ConditionalWeakTable<DbContext, HashSet<Type>> _collected = new();
    private readonly ConditionalWeakTable<DbContext, HashSet<Type>> _deferred = new();
    private readonly ISavedTypeWatcher[] _watchers;

    /// <summary>An interceptor that tells the session and the tenant and user rows, and no host watcher.</summary>
    public DataChangesInterceptor()
        : this([])
    {
    }

    /// <summary>An interceptor that also tells <paramref name="watchers" /> of the saves they watch, whoever saved.</summary>
    /// <param name="watchers">The host's watchers — the container's, as it builds this singleton.</param>
    public DataChangesInterceptor(IEnumerable<ISavedTypeWatcher> watchers) => _watchers = [.. watchers];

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
        // Nobody to tell outside a session, so nothing is worth walking the tracker for — except for the app's tenant
        // and user rows, which a background job's save drops from what Current.Tenant holds as surely as a page's —
        // and for what a host watcher watches, which is told whoever saved.
        var inSession = Db.ScopeServices is not null;
        if (context is null || (!inSession && !CurrentRows.IsOn && _watchers.Length == 0))
        {
            return;
        }

        HashSet<Type>? types = null;
        // A shared row whose tenant's own values (BelongsToTenant) are all the save changes is written too: on its sharing row.
        foreach (var entry in context.ChangeTracker.Entries()
                     .Where(static e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted ||
                                        TenantValues.ChangedMembers(e).Any()))
        {
            foreach (var root in Touched(entry).Where(root => inSession || CurrentRows.Watches(root) || IsWatched(root)))
            {
                (types ??= []).Add(root);
            }
        }

        if (types is not null)
        {
            _collected.AddOrUpdate(context, types);
        }
    }

    // The aggregates a written row touches: its own root, and — when it is deleted — the dependents its delete cascades to.
    private static IEnumerable<Type> Touched(EntityEntry entry) =>
        entry.State == EntityState.Deleted && DeclaredDependents.Any
            ? RootsOf(entry).Concat(DeclaredDependents.Cascaded(entry.Metadata.ClrType))
            : RootsOf(entry);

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
    ///     Tells what a set write (<c>UpdateWhere</c>, <c>DeleteWhere</c>) of <paramref name="type" /> wrote on
    ///     <paramref name="context" />, as a save's are told: once its <c>Db.Transaction</c> commits.
    /// </summary>
    internal void SetWritten(DbContext context, IEntityType type)
    {
        HashSet<Type> types = [.. RootsOf(type).All];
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

    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "The save has committed. An observer that throws must not surface as a failed save, "
                        + "or the caller retries a write that already happened.")]
    private void Notify(HashSet<Type> types)
    {
        // What Current.Tenant and Current.User hold, before anybody can read it again as it was.
        CurrentRows.Saved(types);

        // What the host keeps across sessions, as surely.
        TellWatchers(types);

        // One number for this save, carried both ways its own session hears of it — the announcement below and the
        // session's observers after it — so a query refetched by whichever arrives first is not refetched by the other.
        var change = Cqrs.SavedChange.Next(Clock.Now);

        // Process-wide next, and deliberately outside the scope check below: an entity that announces itself is
        // telling every open page, and a background job's save has no session of its own to tell.
        Announce(types, change);

        if (Db.ScopeServices is not { } scope)
        {
            return;
        }

        // Asked for, not required: the ambient scope is whatever the work opened with Db.UseScope — a test's hand-rolled
        // provider that knows one service answers null for the list, and has nobody to tell.
        if (scope.GetService(typeof(IEnumerable<IDataChanges>)) is not IEnumerable<IDataChanges> observers)
        {
            return;
        }

        using var telling = change.Tell();
        foreach (var observer in observers)
        {
            try
            {
                observer.Saved(types);
            }
#pragma warning disable RCS1075 // deliberate swallow: a stale screen is recoverable, a duplicated write is not
            catch (Exception)
            {
                // See the justification: a stale screen is recoverable, a duplicated write is not.
            }
#pragma warning restore RCS1075
        }
    }

    // In a scope of its own, whatever work the save ran in: nobody awaits this publish, so it must not ride a
    // request's scope, which is disposed the moment the response is written.
    private static Task Announced(Cqrs.DataChanged changed)
    {
        // Only the call itself needs to see no work in progress: that is when the dispatcher picks its scope.
        var alone = Ambient.Enter((IServiceProvider?)null);
        try
        {
            return Cqrs.Dispatcher.Publish(changed);
        }
        finally
        {
            alone.Dispose();
        }
    }

    /// <summary>
    ///     Publishes a <c>DataChanged</c> for each written entity a live page's query reads, which is what that query
    ///     listens for to refetch.
    /// </summary>
    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Same reason as Notify above: the save has committed, and a feed that refused the announcement "
                        + "must not surface as a failed save.")]
    private static void Announce(HashSet<Type> types, Cqrs.SavedChange change)
    {
        if (!Cqrs.Dispatcher.IsOn)
        {
            return;
        }

        foreach (var type in types)
        {
            // Announced while a live page reads it: nothing is published for a table no page is watching.
            if (!Cqrs.LiveQueries.IsWatched(type.FullName ?? type.Name))
            {
                continue;
            }

            try
            {
                // Not awaited: the save is done and its caller is not waiting on anyone's screen. Subscribers are
                // told inside the publish itself, before any handler runs, so nothing is lost by letting go here.
                _ = Announced(new Cqrs.DataChanged(type.FullName ?? type.Name, change.At) { Change = change.Id })
                    .ContinueWith(
                        static completed => _ = completed.Exception,
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
            }
#pragma warning disable RCS1075 // deliberate swallow: a committed save must not surface as a failed one
            catch (Exception)
            {
                // See the justification above.
            }
#pragma warning restore RCS1075
        }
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
        Justification = "Same reason as Notify: the save has committed, and a watcher that throws must not surface as "
                        + "a failed save.")]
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
