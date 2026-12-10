using System.Collections.Concurrent;
using Rask.Cqrs;
using Rask.Data;

namespace Rask.Jobs;

/// <summary>
///     The jobs that run once per tenant (<see cref="EachTenantAttribute" />), and the hand-out that enqueues one per
///     tenant for a job of them enqueued with no tenant.
/// </summary>
internal static class EachTenantJobs
{
    private static readonly ConcurrentDictionary<Type, bool> Marked = new();

    /// <summary>
    ///     Whether a job of <paramref name="job" />, found with no tenant, is handed out to every tenant instead of run:
    ///     its type or its handler says <see cref="EachTenantAttribute" />.
    /// </summary>
    /// <param name="job">The job's type.</param>
    internal static bool Marks(Type job) =>
        Marked.GetOrAdd(job, static type =>
            type.IsDefined(typeof(EachTenantAttribute), inherit: false)
            || CqrsRegistry.HandlerTypesOf(type).Any(static handler => handler.IsDefined(typeof(EachTenantAttribute), inherit: false)));

    /// <summary>
    ///     Enqueues <paramref name="job" /> once in every tenant, in <paramref name="lane" />, each skipped when the same work
    ///     already waits there — so a hand-out that runs again after a crash adds none twice.
    /// </summary>
    /// <param name="job">The job, enqueued as it is.</param>
    /// <param name="lane">The lane it was enqueued in, or null.</param>
    /// <param name="uninterruptible">Whether a deploy must not cut it.</param>
    /// <param name="cancellationToken">Cancels the hand-out.</param>
    /// <returns>How many tenants it was handed to.</returns>
    internal static async Task<int> HandOut(IJob job, string? lane, bool uninterruptible, CancellationToken cancellationToken)
    {
        var tenants = await CurrentRows.TenantKeys(cancellationToken).ConfigureAwait(false);
        foreach (var tenant in tenants)
        {
            using var inTenant = TenantInFlight.Use(tenant);
            var enqueuing = Jobs.Enqueue(job, cancellationToken);
            if (lane is not null)
            {
                enqueuing = enqueuing.InLane(lane);
            }

            if (uninterruptible)
            {
                enqueuing = enqueuing.Uninterruptible();
            }

            await enqueuing.UnlessWaiting().AsTask().ConfigureAwait(false);
        }

        return tenants.Count;
    }
}
