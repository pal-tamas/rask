namespace Rask.Outbox;

/// <summary>Options for the <see cref="OutboxProcessor{TContext}"/>.</summary>
/// <settings section="Rask:Outbox" page="outbox" says="the delivery of stored events" />
public sealed class OutboxOptions
{
    /// <summary>How often the processor polls the outbox table as a safety net; a save that wrote rows wakes it at once. Default 5s.</summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How many messages to claim and publish per poll. Default 100, maximum 1000.</summary>
    public int BatchSize { get; set; } = 100;

    /// <summary>
    /// How long a claimed message stays invisible to other processor instances. Default 5 minutes.
    /// </summary>
    /// <remarks>
    /// This is the recovery window, not a timeout: nothing cancels a dispatch that overruns it. A processor
    /// that dies mid-dispatch makes its work claimable again after this long, so it must comfortably exceed
    /// the slowest handler you run — set it too low and a slow handler's message is picked up by a second
    /// instance while the first is still running it, which is the duplicate the lease exists to prevent.
    /// </remarks>
    public TimeSpan LeaseDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How many times to retry a failing message before it is left for inspection. Default 10.</summary>
    public int MaxAttempts { get; set; } = 10;

    /// <summary>
    ///     How long a row waits after its first failed attempt: doubled after every further one, up to <see cref="MaxRetryDelay" />, and
    ///     moved by up to a fifth so that rows do not come back all together. Default 1 second.
    /// </summary>
    public TimeSpan RetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>The longest a failed row waits for its next attempt. Default 5 minutes.</summary>
    public TimeSpan MaxRetryDelay { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    ///     Whether a durable handler runs in one transaction with the mark that says it is done, so a retry never applies what it wrote
    ///     twice. Default <c>true</c>.
    /// </summary>
    public bool HandlerInTransaction { get; set; } = true;

    /// <summary>The ceiling on <see cref="BatchSize"/> — see <see cref="OutboxOptionsValidator"/> for why there is one.</summary>
    internal const int MaxBatchSize = 1000;

    /// <summary>
    ///     How long an event being handled may go on once the host is asked to stop; no new one is started. One that is cancelled runs
    ///     again from its beginning on the next start, and the attempt is not counted. At most <c>HostOptions.ShutdownTimeout</c>;
    ///     <see cref="TimeSpan.Zero" /> cancels at once.
    /// </summary>
    public TimeSpan ShutdownGracePeriod { get; set; } = TimeSpan.FromSeconds(5);
}
