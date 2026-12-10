namespace Rask.Dashboard.Panels;

/// <summary>
/// One row of a queue table, projected to the shape the outbox, jobs and mail tables share. Keeping the
/// panel generic over this rather than over the three entity types is what lets a single page serve all
/// three — they differ only in which columns exist, not in what an operator needs to see.
/// </summary>
/// <param name="Id">The row's key.</param>
/// <param name="Type">The registered type name (or, for mail, the subject).</param>
/// <param name="Summary">A one-line description — the recipient list for mail, the payload preview otherwise.</param>
/// <param name="CreatedAt">When the row was enqueued (UTC).</param>
/// <param name="RunAt">When it next becomes eligible (UTC): for the outbox, <paramref name="CreatedAt"/> until a failure backs it off.</param>
/// <param name="ProcessedAt">When it completed (UTC), or <c>null</c> while outstanding.</param>
/// <param name="Attempts">How many times it has been tried.</param>
/// <param name="Error">The last failure message.</param>
/// <param name="Payload">The stored payload, for the drill-down.</param>
public sealed record QueueRow(
    Guid Id,
    string Type,
    string Summary,
    DateTime CreatedAt,
    DateTime RunAt,
    DateTime? ProcessedAt,
    int Attempts,
    string? Error,
    string Payload)
{
    /// <summary>The lane a job runs in, or null — the default lane, and every row of mail and the outbox.</summary>
    public string? Lane { get; init; }

    /// <summary>When a job was last claimed to run (UTC), or null.</summary>
    public DateTime? StartedAt { get; init; }

    /// <summary>When a job's claim runs out (UTC): while it is ahead, the job runs. Null when nobody holds it.</summary>
    public DateTime? ClaimedUntil { get; init; }

    /// <summary>Why a job was stopped — on a running row, that it is stopping. Null for one that was not.</summary>
    public Rask.Jobs.JobStop? Stopped { get; init; }

    /// <summary>Whether the row says who it runs for — a job's or an event's; mail's does not.</summary>
    public bool Attributed { get; init; }

    /// <summary>The user it was enqueued for, or null: a job or an event nobody enqueued is the system's.</summary>
    public Guid? UserId { get; init; }

    /// <summary>
    ///     Who it runs as, for the table: <c>system</c> for a job or an event nobody enqueued — a recurring job, work at
    ///     startup, a data step's — the user's id otherwise, and null for mail.
    /// </summary>
    public string? Actor => (Attributed, UserId) switch
    {
        (false, _) => null,
        (true, { } user) => user.ToString("D", System.Globalization.CultureInfo.InvariantCulture),
        _ => "system",
    };

    /// <summary>Whether the row is in a handler at <paramref name="now"/>: claimed, and not yet ended.</summary>
    /// <param name="now">The moment asked about (UTC).</param>
    public bool IsRunning(DateTime now) => ProcessedAt is null && ClaimedUntil > now;
}
