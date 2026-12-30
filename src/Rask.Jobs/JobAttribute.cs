namespace Rask.Jobs;

/// <summary>
///     Runs a <c>static Task On(E e, …)</c> as a job: the outbox's row for it only enqueues the job, and the job runs the
///     handler — with a job's lane, lease, progress and dead letter. For a handler that runs long (an import, a pull from a
///     partner), or that one lane must run one at a time:
///     <c>[Job(Lane = "nav")] static Task On(SupplyDeleted e, INav nav) =&gt; nav.Revoke(e.Id);</c>.
/// </summary>
/// <remarks>Needs Rask.Jobs' processor in the app (a <c>RaskApp</c> has it); without it nothing runs the job.</remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
public sealed class JobAttribute : Attribute
{
    /// <summary>The lane the job runs in, one at a time with the lane's other jobs; none by default.</summary>
    public string? Lane { get; set; }

    /// <summary>
    ///     Whether the job runs in a lane of the tenant the event was raised for — <see cref="Lane" />, or the tenant's one
    ///     lane: one at a time with that tenant's other work of the lane, while every other tenant's runs beside it.
    /// </summary>
    public bool TenantLane { get; set; }

    /// <summary>The event's member whose value names the lane — <c>LaneOf = nameof(PrinterAsked.Printer)</c>.</summary>
    public string? LaneOf { get; set; }

    /// <summary>
    ///     The event's member whose value names the work — <c>UnlessWaiting = nameof(FileQueued.File)</c>: nothing is
    ///     enqueued while work of the same key already waits in its lane.
    /// </summary>
    public string? UnlessWaiting { get; set; }

    /// <summary>Whether <c>rask deploy</c> waits for a running one to end before it stops the version running it.</summary>
    public bool Uninterruptible { get; set; }
}
