using Rask.Data;
using Rask.Values;

namespace Rask.Jobs;

/// <summary>
/// Durable bookkeeping for an interval-recurring job, keyed by its registered name, so a restart never
/// double-enqueues within an interval (and enqueues a single catch-up run if the app was down past the due time).
/// </summary>
/// <remarks>
/// The table carries a surrogate <c>Id</c> and keeps <see cref="Name"/> as a UNIQUE index. The uniqueness is
/// what the create race relies on — the instance that loses gets a constraint violation either way — so
/// nothing about the scheduling changes; the surrogate is only what lets the row have a read face.
/// </remarks>
public sealed class RecurringJobState : Aggregate<Guid>, IInfrastructure
{
    /// <summary>When the row was added: stamped by Rask on save, through its backing field.</summary>
    public Timestamp CreatedAt { get; } = TimestampColumn.Unset;

    /// <summary>When the row last changed: stamped by Rask on every save that changes it.</summary>
    public Timestamp UpdatedAt { get; } = TimestampColumn.Unset;

    private RecurringJobState()
    {
    }

    /// <summary>The recurring job's registered name (see <see cref="RecurringJob.Name"/>).</summary>
    public string Name { get; private set; } = "";

    /// <summary>When this recurring job was last enqueued (UTC), or <c>null</c> if it never has been.</summary>
#pragma warning disable S1144 // EF materializes the column through the setter; code only moves it with ExecuteUpdate
    public Timestamp? LastEnqueuedAt { get; private set; }
#pragma warning restore S1144

    /// <summary>Starts the bookkeeping for <paramref name="name" />, never yet enqueued.</summary>
    /// <param name="name">The recurring job's registered name.</param>
    public static RecurringJobState For(string name) =>
        new() { Name = name };

    // Started as if it had just run at lastEnqueuedAt: a new schedule then waits for its next occurrence.
    internal static RecurringJobState For(string name, Timestamp? lastEnqueuedAt) =>
        new() { Name = name, LastEnqueuedAt = lastEnqueuedAt };
}
