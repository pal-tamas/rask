using Rask.Batteries;
using Rask.Data;
using Rask.Values;

namespace Rask.Jobs;

/// <summary>
/// A persisted background job awaiting (or having completed) execution. Written by <see cref="IJobs"/>
/// and drained by the <see cref="JobProcessor{TContext}"/>.
/// </summary>
/// <remarks>
/// Names neither <see cref="ISoftDeletes"/> nor <see cref="IVersioned"/>: a soft-delete query filter would hide rows
/// from the claim query and turn the dashboard's purge into a stamp, and a <c>Version</c> would be a second
/// concurrency token beside <see cref="ClaimToken"/> that the processor's <c>ExecuteUpdate</c> never maintains.
/// </remarks>
public sealed class Job : Aggregate<Guid>, IHasTimestamps, IInfrastructure
{
    private Job()
    {
    }

    /// <summary>The job's registered type name (see <see cref="JobSerializerRegistry"/>).</summary>
    public string Type { get; private set; } = "";

    /// <summary>The JSON-serialized job payload.</summary>
    public string Payload { get; private set; } = "";

    /// <summary>The earliest time (UTC) the job is eligible to run — enqueue time, or later for a delayed job or a backed-off retry.</summary>
    public Timestamp RunAt { get; private set; }

    /// <summary>When the job completed successfully (UTC), or <c>null</c> while it is pending.</summary>
    public Timestamp? ProcessedAt { get; private set; }

    /// <summary>How many times the job has been attempted.</summary>
    public int Attempts { get; private set; }

    /// <summary>The last failure message, if any.</summary>
    public string? Error { get; private set; }

    /// <summary>
    /// The processor instance currently holding this job, or <c>null</c> when nobody does.
    /// </summary>
    /// <remarks>
    /// Also the optimistic-concurrency token, which is what stops an instance whose lease expired
    /// mid-run from stamping its outcome over the row another instance has since taken.
    /// </remarks>
    public Guid? ClaimToken { get; private set; }

    /// <summary>
    /// When the current claim expires (UTC). Null or in the past means the job is claimable — which is
    /// also how a processor that died mid-job releases its work: the lease simply runs out.
    /// </summary>
    public Timestamp? ClaimedUntil { get; private set; }

    /// <summary>
    /// The user the job was enqueued for — the user in flight at the time — or <c>null</c> when it
    /// was enqueued for nobody.
    /// </summary>
    /// <remarks>
    /// The runner re-enters it with <c>Current.UseUser</c> before invoking the handler, so a handler
    /// reads <c>User.Current</c> exactly as the page that enqueued it would have. Recorded, like the tenant,
    /// because the work runs later, on another thread, with nobody signed in.
    /// </remarks>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// The tenant the job was enqueued for — the tenant in flight at the time — or <c>null</c> when it
    /// belongs to nobody.
    /// </summary>
    /// <remarks>
    /// Recorded as data, not as a partition: the drain sees every tenant's work, and the runner
    /// re-enters this one with <c>Tenant.Use</c> before invoking the handler.
    /// </remarks>
    public Guid? TenantId { get; private set; }

    /// <summary>
    /// The rights the enqueuing user had at the time — their roles and every claim that is not who they are — as
    /// JSON, or <c>null</c> when they had none or nobody enqueued it.
    /// </summary>
    /// <remarks>
    /// The runner rebuilds the user's principal from their account and keeps only the rights present both here
    /// and there, so a job never runs with a right its enqueuer did not have, or has lost since.
    /// </remarks>
    public string? UserClaims { get; private set; }

    /// <summary>
    ///     The lane the job runs in: jobs of one lane run one at a time, in the order they are due, while
    ///     different lanes run side by side. Null is the default lane, which every job without one shares.
    /// </summary>
    public string? Lane { get; private set; }

    /// <summary>
    ///     What makes this job "the same work" while it waits, for <c>.UnlessWaiting()</c>: a hash of its lane, its
    ///     tenant, its kind and its payload. Null for a job enqueued without that step, and cleared by the claim, so
    ///     only a job that is waiting and has never been claimed blocks another copy of itself.
    /// </summary>
    /// <remarks>
    ///     A unique index on this column is what refuses the second copy — in the database, so two hosts enqueueing
    ///     at the same moment still leave one row.
    /// </remarks>
    public string? WaitingKey { get; private set; }

    /// <summary>
    ///     Whether a caller awaits this job — it was started with <c>Jobs.Run(job)</c>, not enqueued. An awaited job is tried
    ///     once: a failure is a dead letter at once and reaches the caller as a <see cref="JobFailedException"/>, rather than
    ///     a retry later, behind the back of a caller who has already been told it failed.
    /// </summary>
    public bool Awaited { get; private set; }

    /// <summary>
    ///     What the job's handler answered, as JSON — for a job of <see cref="IJob{TResult}"/> — once it has run; null before,
    ///     and for a job whose handler answers nothing. What <c>await Jobs.Run(job)</c> reads back, on whichever host it waits.
    /// </summary>
    public string? Result { get; private set; }

    /// <summary>
    ///     Why the job was stopped, or null. Set on a row still running, it is a stop asked (<c>Jobs.Stop(id)</c>) that the host
    ///     running it acts on at its next look; set on a processed row, it is how the job ended — stopped, not done and not
    ///     failed. <see cref="JobStop.DoneElsewhere" /> is never written: that row is whoever ended it's.
    /// </summary>
    public JobStop? Stopped { get; private set; }

    /// <summary>When the job was last claimed to run (UTC), or null while it has never been: what "started 12 minutes ago" reads.</summary>
    public Timestamp? StartedAt { get; private set; }

    /// <summary>
    ///     What the job is, in words for the person who enqueued it — the title of <c>.Shown("Import of prices.csv")</c> — or
    ///     null for a job its enqueuer does not watch. Set, it is reported to its enqueuer (<see cref="WorkReported" />).
    /// </summary>
    public string? Notice { get; private set; }

    /// <summary>What the job last said of itself (<c>Jobs.Report(…)</c>), written at most once a poll; null until it says anything.</summary>
    public string? Progress { get; private set; }

    /// <summary>How much of <see cref="Of" /> the job has done, as it last reported (<c>Jobs.Report(done, of)</c>).</summary>
    public int? Done { get; private set; }

    /// <summary>How much the job has to do, as it last reported; null when it reported no count.</summary>
    public int? Of { get; private set; }

    /// <summary>
    ///     Whether its tenant shares the job's notice (<c>.Shown(…).ByTenant()</c>): the tenant's other users who pass its
    ///     handler's <c>[Authorize]</c> see it in their bell too. False — its enqueuer alone — unless it says so.
    /// </summary>
    public bool Shared { get; private set; }

    /// <summary>
    ///     The batch it was enqueued in — every row one <c>Jobs.Enqueue(jobs)</c> wrote carries the same — or null for a job
    ///     enqueued on its own.
    /// </summary>
    public Guid? Batch { get; private set; }

    /// <summary>
    ///     How its handler said it ended, when it said: <see cref="WorkState.Warned" /> (<c>Jobs.Warn</c>) or
    ///     <see cref="WorkState.Failed" /> (<c>Jobs.Fail</c>, a failure for good that is never retried). Null derives it as
    ///     before — done, stopped, or failed by what it threw.
    /// </summary>
    public WorkState? Outcome { get; private set; }

    /// <summary>
    ///     What its handler said of how it ended, for whoever watches it — <c>Jobs.Warn</c>, <c>Jobs.Fail</c> or
    ///     <c>Jobs.Note</c> — at most 1,024 characters, or null. Shown to them, unlike <see cref="Error" />.
    /// </summary>
    public string? Detail { get; private set; }

    /// <summary>
    ///     Whether a deploy must not cut the job while it runs (<c>Jobs.Enqueue(job).Uninterruptible()</c>): <c>rask deploy</c>
    ///     asks the running version for such work (<c>dotnet App.dll rask jobs busy</c>) and waits until none runs before it
    ///     stops that version. False unless the enqueue says so.
    /// </summary>
    public bool Uninterruptible { get; private set; }

    /// <summary>Enqueues a job.</summary>
    /// <param name="type">The job's registered type name.</param>
    /// <param name="payload">The serialized job.</param>
    /// <param name="runAt">The earliest time (UTC) it may run.</param>
    /// <param name="lane">The lane it runs in, or <c>null</c> for the default one.</param>
    /// <remarks>
    ///     <para>
    ///         The key is made here, before the insert — a version-7 Guid, strictly increasing within the host — and is the
    ///         tiebreak for run order: two jobs due at the same instant run in the order they were enqueued.
    ///     </para>
    ///     <para>
    ///         The row records the tenant and the user it was enqueued for, so the runner can re-enter them
    ///         before invoking the handler. Null when there is none — a job scheduled by the host itself
    ///         belongs to nobody.
    ///     </para>
    /// </remarks>
    public static Job For(string type, string payload, Timestamp runAt, string? lane = null)
    {
        var userId = CurrentUser.Id;
        return new Job
        {
            Type = type,
            Payload = payload,
            RunAt = runAt,
            Lane = lane,
            UserId = userId,
            TenantId = TenantInFlight.Key,
            UserClaims = userId is { } user ? JobPrincipal.Record(Current.Principal, user) : null,
            Notice = JobNotice.Pending,
            Shared = JobNotice.PendingShared,
            Batch = JobNotice.PendingBatch,
            Uninterruptible = JobUninterruptible.Pending,
        };
    }

    /// <summary>
    ///     Enqueues a run of a schedule: for nobody and no tenant, whoever is ambient on the flow that ticks it — a
    ///     schedule belongs to the app, not to a user, and an <c>[EachTenant]</c> one is handed out to every tenant.
    /// </summary>
    /// <param name="type">The job's registered type name.</param>
    /// <param name="payload">The serialized job.</param>
    /// <param name="runAt">The earliest time (UTC) it may run.</param>
    internal static Job Scheduled(string type, string payload, Timestamp runAt)
    {
        var job = For(type, payload, runAt);
        (job.UserId, job.TenantId, job.UserClaims) = (null, null, null);
        return job;
    }

    /// <summary>Enqueues a job that is refused while the same work already waits unclaimed in its lane.</summary>
    /// <param name="type">The job's registered type name.</param>
    /// <param name="payload">The serialized job.</param>
    /// <param name="runAt">The earliest time (UTC) it may run.</param>
    /// <param name="lane">The lane it runs in, or <c>null</c> for the default one.</param>
    internal static Job Waiting(string type, string payload, Timestamp runAt, string? lane)
    {
        var job = For(type, payload, runAt, lane);
        job.WaitingKey = JobWaitingKey.Of(type, payload, JobSameWork.Pending, lane, job.TenantId);
        return job;
    }

    /// <summary>Enqueues a job a caller awaits (<c>Jobs.Run(job)</c>): tried once, and its answer kept on the row.</summary>
    /// <param name="type">The job's registered type name.</param>
    /// <param name="payload">The serialized job.</param>
    /// <param name="runAt">The earliest time (UTC) it may run.</param>
    /// <param name="lane">The lane it runs in, or <c>null</c> for the default one.</param>
    internal static Job ForAwaiting(string type, string payload, Timestamp runAt, string? lane)
    {
        var job = For(type, payload, runAt, lane);
        job.Awaited = true;
        return job;
    }

    /// <summary>Keeps what the handler answered, as JSON, for the caller awaiting it.</summary>
    internal void Answered(string? result) => Result = result;

    /// <summary>Spends every attempt: an awaited job that failed is a dead letter at once, never a retry.</summary>
    internal void GaveUp(int maxAttempts) => Attempts = Math.Max(Attempts, maxAttempts);

    /// <summary>Records a successful run, clearing any error from an earlier attempt.</summary>
    /// <param name="at">When it completed (UTC).</param>
    public void Completed(Timestamp at)
    {
        ProcessedAt = at;
        Error = null;
    }

    /// <summary>Records when its handler started (UTC) — later than the claim for a job that waited behind others of its batch.</summary>
    /// <param name="at">When it started.</param>
    internal void Began(Timestamp at)
    {
        StartedAt = at;
        Reported(null, null, null); // a new attempt starts with nothing said of it
        Concluded(null, null);
    }

    /// <summary>Keeps what the job last reported: what it says of itself, and how far along it is.</summary>
    /// <param name="progress">What it said, if anything.</param>
    /// <param name="done">How much it has done, if it counted.</param>
    /// <param name="of">How much there is to do, if it counted.</param>
    internal void Reported(string? progress, int? done, int? of)
    {
        Progress = progress;
        Done = done;
        Of = of;
    }

    /// <summary>Keeps how its handler said it ended, and what it said of it (<c>Jobs.Warn</c>, <c>Jobs.Fail</c>, <c>Jobs.Note</c>).</summary>
    /// <param name="outcome">Warned or Failed, or null when it only noted something.</param>
    /// <param name="detail">What it said, if anything.</param>
    internal void Concluded(WorkState? outcome, string? detail)
    {
        Outcome = outcome;
        Detail = detail;
    }

    /// <summary>
    ///     Records a job its handler failed (<c>Jobs.Fail</c>): processed — so it is never tried again and is no dead letter —
    ///     and failed, with what it said. The operator's board reads it as the row's error too, so a refusal is not taken there
    ///     for a job that ran to the end.
    /// </summary>
    /// <param name="detail">What its handler said.</param>
    /// <param name="at">When it ended (UTC).</param>
    internal void Refused(string? detail, Timestamp at)
    {
        ProcessedAt = at;
        Error = $"Refused: {detail}";
        Concluded(WorkState.Failed, detail);
    }

    /// <summary>Records a job that was stopped before it finished: processed, with why, and neither done nor failed.</summary>
    /// <param name="why">Why it was stopped.</param>
    /// <param name="at">When it ended (UTC).</param>
    internal void Ended(JobStop why, Timestamp at)
    {
        ProcessedAt = at;
        Stopped = why;
    }

    /// <summary>Records why an attempt failed, and when the job may next be tried.</summary>
    /// <param name="error">The failure message.</param>
    /// <param name="retryAt">The earliest time (UTC) of the next attempt.</param>
    public void Failed(string error, Timestamp retryAt)
    {
        Error = error;
        RunAt = retryAt;
    }

    /// <summary>Drops the claim, so another processor (or this one, later) may take the row.</summary>
    public void Release()
    {
        ClaimToken = null;
        ClaimedUntil = null;
    }
}
