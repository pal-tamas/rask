using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;
using Rask.Jobs;
using Rask.Outbox;
using Rask.Values;

namespace Rask.Dashboard.Panels;

/// <summary>
///     The event catalogue: every handler the build registered (<see cref="CqrsRegistry.Subscribers" />), and for each
///     durable one the outbox's rows of it — pending, backing off, dead — read in one grouped query.
/// </summary>
internal sealed class EventsPanel<TContext>(
    IDbContextFactory<TContext> contextFactory,
    TimeProvider timeProvider,
    IServiceProvider services) : IEventsPanelReader
    where TContext : DbContext
{
    private readonly OutboxOptions? _outbox = services.GetService<OutboxOptions>();

    public async Task<IReadOnlyList<EventHandlerRow>> Rows(CancellationToken cancellationToken)
    {
        var subscribers = CqrsRegistry.Subscribers();
        var backlog = await Backlog(cancellationToken).ConfigureAwait(false);
        var now = timeProvider.GetUtcNow();
        return
        [
            .. subscribers.Select(s =>
            {
                var counts = s.Stored is { } stored && backlog.TryGetValue(stored, out var found) ? found : default;
                return new EventHandlerRow(
                    s.Event.Name,
                    RaisedBy(s.Event),
                    s.Handler.Name,
                    JobRegistry.JobOf(s.Handler, s.Event) is null ? s.Kind : "job",
                    counts.Pending,
                    counts.Retrying,
                    counts.Dead,
                    counts.Oldest is { } oldest ? now - oldest : null);
            }),
        ];
    }

    // A lifecycle event is raised by every save of its aggregate; any other by the code that raises or publishes it.
    private static string RaisedBy(Type e) =>
        Data.LifecycleEvents.AggregateOf(e) is { } aggregate ? $"every save of {aggregate.Name}" : "Raise / Publish";

    private async Task<Dictionary<string, (int Pending, int Retrying, int Dead, DateTimeOffset? Oldest)>> Backlog(CancellationToken cancellationToken)
    {
        if (_outbox is null)
        {
            return new(StringComparer.Ordinal);
        }

        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        if (db.Model.FindEntityType(typeof(OutboxMessage)) is null)
        {
            return new(StringComparer.Ordinal);
        }

        var max = _outbox.MaxAttempts;
        var rows = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedAt == null && m.Handler != null)
            .GroupBy(m => m.Handler!)
            .Select(g => new
            {
                Handler = g.Key,
                Pending = g.Count(m => m.Attempts < max),
                Retrying = g.Count(m => m.Attempts < max && m.Error != null),
                Dead = g.Count(m => m.Attempts >= max),
                Oldest = g.Where(m => m.Attempts < max).Min(m => (Timestamp?)m.OccurredAt),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.ToDictionary(
            static r => r.Handler,
            static r => (r.Pending, r.Retrying, r.Dead, r.Oldest is { } oldest ? oldest.Utc : (DateTimeOffset?)null),
            StringComparer.Ordinal);
    }
}
