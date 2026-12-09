using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;
using Rask.Data;
using Rask.Values;

namespace Rask.Outbox;

/// <summary>
/// Before each save, writes one <see cref="OutboxMessage"/> per <see cref="IDurableHandler{TEvent}"/> of every event the
/// tracked entities raised, on the same <see cref="DbContext"/> — so the rows commit in the same transaction as the
/// change that raised them (atomic; a rolled-back change writes none). Once they commit, the
/// <see cref="OutboxProcessor{TContext}"/> is woken to run them.
/// </summary>
/// <remarks>
/// It leaves the events on the entities: Rask.Data's <see cref="DomainEventInterceptor"/> publishes the same events to
/// their in-memory handlers after the commit and clears them then, so the two read the same list whichever runs first.
/// Each event it stored is marked, so that publish does not store it a second time.
/// </remarks>
public sealed class OutboxInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly TimeProvider _timeProvider;
    private readonly OutboxSignal _signal;
    private readonly IServiceScopeFactory _scopes;

    // The contexts whose save wrote rows, and the rows, until they are committed and the processor woken.
    private readonly ConditionalWeakTable<DbContext, List<OutboxMessage>> _wrote = new();

    // A test's fake stands for the rows: what each context's save raised, kept back until it commits, as the rows are.
    private readonly ConditionalWeakTable<DbContext, List<(OutboxFake Fake, OutboxFake.Held Held)>> _held = new();

    internal OutboxInterceptor(TimeProvider timeProvider, OutboxSignal signal, IServiceScopeFactory scopes)
    {
        _timeProvider = timeProvider;
        _signal = signal;
        _scopes = scopes;
    }

    /// <inheritdoc/>
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Enqueue(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    /// <inheritdoc/>
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Enqueue(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc/>
    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        WakeIfCommitted(eventData.Context);
        return base.SavedChanges(eventData, result);
    }

    /// <inheritdoc/>
    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        WakeIfCommitted(eventData.Context);
        return base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    /// <inheritdoc/>
    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Withdraw(eventData.Context);

    /// <inheritdoc/>
    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Withdraw(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    // A save inside the caller's own transaction commits later than SavedChanges: wake then, not before, or the
    // processor looks, finds rows it cannot see yet, and waits a whole poll.
    void IDbTransactionInterceptor.TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
        Wake(eventData.Context);

    Task IDbTransactionInterceptor.TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        Wake(eventData.Context);
        return Task.CompletedTask;
    }

    void IDbTransactionInterceptor.TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
        Forget(eventData.Context);

    Task IDbTransactionInterceptor.TransactionRolledBackAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken)
    {
        Forget(eventData.Context);
        return Task.CompletedTask;
    }

    private void Enqueue(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        var now = Timestamp.At(_timeProvider.GetUtcNow());
        var rows = new List<OutboxMessage>();
        var held = new List<(OutboxFake Fake, OutboxFake.Held Held)>();
        List<(IEvent Event, List<OutboxMessage> Rows, EntityEntry Entry)>? beforeKey = null;
        foreach (var entry in context.ChangeTracker.Entries<IHasDomainEvents>())
        {
            var entity = entry.Entity;
            string? stream = null;
            Guid? tenant = null;
            foreach (var e in entity.DomainEvents)
            {
                var handlers = CqrsRegistry.DurableHandlersOf(e.GetType());
                if (handlers.Count > 0)
                {
                    stream ??= StreamOf(entry);

                    // The tenant of the aggregate that raised it — even under Tenant.Across() — else the tenant in flight.
                    tenant ??= EventTenant.Of(entry);

                    // A test's fake takes the event in place of the rows — once the save commits, as the rows would.
                    if (Outbox.Faked.Value is { } fake)
                    {
                        held.Add((fake, OutboxFake.Hold(e, handlers, _scopes, tenant)));
                    }
                    else
                    {
                        var stored = Rows(e, handlers, stream, now, tenant);
                        rows.AddRange(stored);
                        if (LifecycleEvents.IsBeforeKey(e))
                        {
                            (beforeKey ??= []).Add((e, stored, entry));
                        }
                    }

                    // So the publish after the commit runs only the in-memory handlers.
                    DurableEvents.MarkStored(e);
                }
            }
        }

        // Added after the walk: adding rows mutates the ChangeTracker being enumerated.
        if (rows.Count > 0)
        {
            context.AddRange(rows);
            _wrote.AddOrUpdate(context, rows);
        }

        if (held.Count > 0)
        {
            _held.AddOrUpdate(context, held);
        }

        if (beforeKey is not null)
        {
            // Made before the store keyed its aggregate: written again with the key, in the save's transaction.
            SaveFollowUps.Add(context, ct => StoreKeyed(context, beforeKey, ct));
        }
    }

    private static async Task StoreKeyed(
        DbContext context, List<(IEvent Event, List<OutboxMessage> Rows, EntityEntry Entry)> beforeKey, CancellationToken cancellationToken)
    {
        foreach (var (e, rows, entry) in beforeKey)
        {
            var keyed = LifecycleEvents.Keyed(e);
            DurableEvents.MarkStored(keyed);
            var (_, payload) = OutboxSerializerRegistry.Serialize(keyed);
            var stream = StreamOf(entry);
            var ids = rows.Select(static r => r.Id).ToList();
            await context.Set<OutboxMessage>()
                .Where(m => ids.Contains(m.Id))
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.Payload, payload).SetProperty(m => m.Stream, stream), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>
    ///     One row per durable handler of <paramref name="e"/>, in the order of <paramref name="stream"/>, each run in
    ///     <paramref name="tenant"/> — or, when that is null, in the tenant in flight now.
    /// </summary>
    internal static List<OutboxMessage> Rows(IEvent e, IReadOnlyList<string> handlers, string? stream, Timestamp now, Guid? tenant = null)
    {
        var (type, payload) = OutboxSerializerRegistry.Serialize(e);
        return [.. handlers.Select(handler => OutboxMessage.For(type, payload, handler, stream, now, tenant))];
    }

    // The aggregate that raised the events: its type and its key, so each of its handlers takes them in the order raised.
    private static string StreamOf(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        var key = entry.Metadata.FindPrimaryKey()?.Properties
            .Select(property => Convert.ToString(entry.Property(property.Name).CurrentValue, System.Globalization.CultureInfo.InvariantCulture))
            ?? [];
        return $"{CqrsRegistry.NameOf(entry.Metadata.ClrType)}:{string.Join(',', key)}";
    }

    private void WakeIfCommitted(DbContext? context)
    {
        // Joined to a Db.Transaction: the rows are durable once its owner commits.
        if (AmbientTransaction.Of(context) is { } ambient)
        {
            if (context is not null && _wrote.Remove(context))
            {
                ambient.AfterCommit(_signal.Wake);
            }

            if (context is not null && _held.TryGetValue(context, out var held))
            {
                _held.Remove(context);
                ambient.AfterCommit(() => Keep(held));
            }

            return;
        }

        if (context?.Database.CurrentTransaction is null)
        {
            Wake(context);
        }
    }

    private void Wake(DbContext? context)
    {
        if (context is null)
        {
            return;
        }

        if (_wrote.Remove(context))
        {
            _signal.Wake();
        }

        if (_held.TryGetValue(context, out var held))
        {
            _held.Remove(context);
            Keep(held);
        }
    }

    private static void Keep(List<(OutboxFake Fake, OutboxFake.Held Held)> held)
    {
        foreach (var (fake, one) in held)
        {
            fake.Keep(one);
        }
    }

    // A save that failed takes its rows back out of the context: left Added, the context's next save — of anything — would
    // write them for a change that never committed, and a retry of the same save would write them beside the ones it adds
    // again. The events stay on their entities (as DomainEventInterceptor leaves them), so that retry stores them once.
    private void Withdraw(DbContext? context)
    {
        if (context is not null)
        {
            _held.Remove(context);
        }

        if (context is not null && _wrote.TryGetValue(context, out var rows))
        {
            _wrote.Remove(context);
            foreach (var row in rows)
            {
                context.Entry(row).State = EntityState.Detached;
            }
        }
    }

    private void Forget(DbContext? context)
    {
        if (context is not null)
        {
            _wrote.Remove(context);
            _held.Remove(context);
        }
    }
}
