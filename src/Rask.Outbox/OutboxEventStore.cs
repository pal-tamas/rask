using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;
using Rask.Values;

namespace Rask.Outbox;

/// <summary>
/// Stores an event published straight through the dispatcher — not raised on an aggregate, so there is no save to ride
/// in — for its durable handlers: its rows are written in a small transaction of their own, then the processor is woken.
/// Crash-safe and retried from that moment, just not atomic with any other change, since there is none.
/// </summary>
internal sealed class OutboxEventStore<TContext>(
    IDbContextFactory<TContext> contexts, TimeProvider timeProvider, OutboxSignal signal, IServiceScopeFactory scopes)
    : IDurableEventStore
    where TContext : DbContext
{
    public async Task Store(IEvent e, IReadOnlyList<string> handlers, CancellationToken cancellationToken)
    {
        // A test's fake takes the event in place of the rows.
        if (Cqrs.Outbox.Faked.Value is { } fake)
        {
            fake.Record(e, handlers, scopes);
            return;
        }

        var db = await contexts.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using (db.ConfigureAwait(false))
        {
            // No aggregate raised it, so no stream: it waits for nothing older.
            db.AddRange(OutboxInterceptor.Rows(e, handlers, stream: null, Timestamp.At(timeProvider.GetUtcNow())));
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        signal.Wake();
    }
}
