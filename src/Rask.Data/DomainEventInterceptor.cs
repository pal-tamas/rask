using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Data;

/// <summary>
/// Publishes each entity's <see cref="IHasDomainEvents.DomainEvents"/> <b>after</b> the change commits, through
/// <c>Rask.Cqrs</c>' <see cref="IDispatcher.Publish{TEvent}"/>: every <see cref="IEventHandler{TEvent}"/> runs in
/// memory, in a fresh DI scope. A durable handler (<see cref="IDurableHandler{TEvent}"/>) is not run here — the
/// outbox wrote its row in the save's own transaction, and runs it from there.
/// </summary>
/// <remarks>
/// <para>
/// Each handler runs in the tenant the event was raised in — the raising aggregate's own tenant when its table is
/// partitioned by one (<see cref="EventTenant" />), so an event raised under <c>Tenant.Across()</c> or committed after the
/// scope that saved it closed is still handled as that tenant; otherwise the tenant the publish finds in flight.
/// </para>
/// <para>
/// Events are read off the tracked entities in <c>SavingChanges</c> (before a delete detaches its entity) and
/// published in <c>SavedChanges</c> (after the change commits). They are cleared only then, so the outbox's
/// interceptor, reading the same events in the same <c>SavingChanges</c>, sees them whichever of the two runs
/// first. A failed save publishes none of them and leaves them on their entities, so a rolled-back change never fires
/// its events and a retry of that save fires them once. A save inside
/// <c>Db.Transaction</c> publishes when that transaction commits, and not at all when it rolls back — and so does a
/// save inside any other transaction open on its context (<c>Database.BeginTransaction</c>, or the one a declared
/// rule's check opens): its events wait for that transaction's commit.
/// </para>
/// </remarks>
public sealed class DomainEventInterceptor(IServiceScopeFactory scopeFactory) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;

    // What each context's in-flight save raised, keyed by that context (one save at a time per context, so one slot
    // is safe; the weak table never keeps a context alive). The entities are kept too, because a deleted one is
    // detached by the time SavedChanges runs and could no longer be found to clear.
    private readonly ConditionalWeakTable<DbContext, Pending> _pending = new();

    // What saves inside a transaction of the context's own raised, waiting for its commit. Dropped with it on a rollback,
    // or when it is disposed uncommitted and collected.
    private readonly ConditionalWeakTable<DbTransaction, List<RaisedEvent>> _awaitingCommit = new();

    // The same saves, so a rollback gives each aggregate its events back and a retry saves (and stores) them again.
    private readonly ConditionalWeakTable<DbTransaction, List<Pending>> _givenBackOnRollback = new();

    /// <inheritdoc/>
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Collect(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc/>
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Collect(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc/>
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        PublishAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc/>
    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await PublishAsync(eventData.Context, cancellationToken).ConfigureAwait(false);
        return await base.SavedChangesAsync(eventData, result, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Discard(eventData.Context);

    /// <inheritdoc/>
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Discard(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void Collect(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var pending = new Pending();
        foreach (var entry in context.ChangeTracker.Entries<IHasDomainEvents>())
        {
            var entity = entry.Entity;
            if (entity.DomainEvents.Count == 0)
            {
                continue;
            }

            pending.Entities.Add(entity);
            pending.Raised.Add([.. entity.DomainEvents]);
            var tenant = EventTenant.Own(entry);
            pending.Events.AddRange(entity.DomainEvents.Select(e => new RaisedEvent(e, tenant)));
        }

        if (pending.Events.Count > 0)
        {
            _pending.AddOrUpdate(context, pending);
        }
    }

    private async Task PublishAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context is null || !_pending.TryGetValue(context, out var pending))
        {
            return;
        }

        _pending.Remove(context);
        pending.Clear();

        // Joined to a Db.Transaction: written, not committed — published once its owner commits, never on a rollback.
        if (AmbientTransaction.Of(context) is { } ambient)
        {
            ambient.AfterCommit(() => PublishAsync(pending.Events, CancellationToken.None));

            // A rolled-back attempt gives the events back to their aggregates, so a retry saves (and stores) them again.
            ambient.OnRollback(() =>
            {
                pending.PutBack();
                return Task.CompletedTask;
            });
            return;
        }

        // Inside a transaction of the context's own: written, not committed — published from TransactionCommitted.
        if (context.Database.CurrentTransaction?.GetDbTransaction() is { } transaction)
        {
            _awaitingCommit.GetValue(transaction, static _ => []).AddRange(pending.Events);
            _givenBackOnRollback.GetValue(transaction, static _ => []).Add(pending);
            return;
        }

        await PublishAsync(pending.Events, cancellationToken).ConfigureAwait(false);
    }

    private async Task PublishAsync(List<RaisedEvent> events, CancellationToken cancellationToken)
    {
        var scope = _scopeFactory.CreateAsyncScope();
        await using var scopeScope = scope.ConfigureAwait(false);

        // No AddRaskCqrs, no handlers: there is nothing an event could reach.
        if (scope.ServiceProvider.GetService<IDispatcher>() is not { } dispatcher)
        {
            return;
        }

        foreach (var (e, tenant) in events)
        {
            // In the tenant it was raised in, which the publish's own scope may no longer be in.
            using var raisedIn = tenant is { } owner ? TenantInFlight.Use(owner) : null;

            // Publish resolves handlers by the event's concrete runtime type, so the IEvent static type is fine.
            // A lifecycle event made before the store keyed its aggregate goes out with the key it has now.
            await dispatcher.Publish(LifecycleEvents.Keyed(e), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        PublishCommittedAsync(transaction, CancellationToken.None).GetAwaiter().GetResult();

    /// <inheritdoc/>
    Task IDbTransactionInterceptor.TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken) =>
        PublishCommittedAsync(transaction, cancellationToken);

    /// <inheritdoc/>
    void IDbTransactionInterceptor.TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        RolledBack(transaction);

    /// <inheritdoc/>
    Task IDbTransactionInterceptor.TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        RolledBack(transaction);
        return Task.CompletedTask;
    }

    private void RolledBack(DbTransaction transaction)
    {
        _awaitingCommit.Remove(transaction);
        if (_givenBackOnRollback.TryGetValue(transaction, out var saves))
        {
            _givenBackOnRollback.Remove(transaction);
            foreach (var pending in saves)
            {
                pending.PutBack();
            }
        }
    }

    private Task PublishCommittedAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        _givenBackOnRollback.Remove(transaction);
        if (!_awaitingCommit.TryGetValue(transaction, out var events))
        {
            return Task.CompletedTask;
        }

        _awaitingCommit.Remove(transaction);
        return PublishAsync(events, cancellationToken);
    }

    // A failed save publishes nothing, and leaves the events on their entities: the change has not happened, and a retry of
    // the same save on the same context raises them again, once. An entity the caller gives up on (detached, or the context
    // disposed) takes them with it.
    private void Discard(DbContext? context)
    {
        if (context is not null)
        {
            _pending.Remove(context);
        }
    }

    // An event, and the tenant of the aggregate that raised it — null when its table is not partitioned by one.
    private readonly record struct RaisedEvent(IEvent Event, Guid? Tenant);

    private sealed class Pending
    {
        public List<IHasDomainEvents> Entities { get; } = [];

        public List<RaisedEvent> Events { get; } = [];

        // What each of Entities held, in the same order, so a rolled-back attempt can give each its own back.
        public List<IEvent[]> Raised { get; } = [];

        public void Clear()
        {
            foreach (var entity in Entities)
            {
                entity.ClearDomainEvents();
            }
        }

        public void PutBack()
        {
            for (var i = 0; i < Entities.Count; i++)
            {
                if (Entities[i] is IAttemptState state)
                {
                    state.PutBack(Raised[i]);
                }
            }
        }
    }
}
