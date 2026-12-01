using Rask.Cqrs;

namespace Rask.Background;

/// <summary>
///     Hands a <c>[Job(…)] static Task On(E e, …)</c> to a job: the outbox's row then only enqueues it — in the lane and
///     under the key the attribute reads off the event — and the job runs the handler, with the job's lease, progress and
///     dead letter.
/// </summary>
internal sealed class AggregateEventJobRoute : IAggregateEventRoute
{
    public bool Takes(Type aggregate, Type eventType) => CqrsRegistry.JobOf(aggregate, eventType) is not null;

    public async Task HandOff(Type aggregate, IEvent e, string handler, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentNullException.ThrowIfNull(e);
        var route = CqrsRegistry.JobOf(aggregate, e.GetType())
            ?? throw new InvalidOperationException($"'{aggregate.Name}' declares no job for '{e.GetType().Name}'.");

        var enqueuing = Jobs.Enqueue(AggregateEventJob.For(handler, e), cancellationToken);
        if (route.TenantLane)
        {
            var lane = route.Lane?.Invoke(e);
            enqueuing = enqueuing.InTenantLane(string.IsNullOrEmpty(lane) ? null : lane);
        }
        else if (route.Lane is { } lane)
        {
            enqueuing = enqueuing.InLane(lane(e));
        }

        if (route.Key is { } key)
        {
            // Every handler is the one job kind, so the key is the handler's: two handlers never share one.
            enqueuing = enqueuing.UnlessWaiting($"{handler}|{key(e)}");
        }

        if (route.Uninterruptible)
        {
            enqueuing = enqueuing.Uninterruptible();
        }

        await enqueuing.AsTask().ConfigureAwait(false);
    }
}
