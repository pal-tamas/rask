using System.ComponentModel;
using System.Runtime.CompilerServices;
using Rask.Data;

namespace Rask.Jobs;

/// <summary>
///     An <c>Enqueue</c> still being worded: <c>await Jobs.Enqueue(job).In(24.Hours)</c>. Nothing is
///     written until it is awaited, and the await says whether a row was written.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public readonly struct Enqueuing
{
    private readonly IJobs? _jobs;
    private readonly IJob _job;
    private readonly DateTimeOffset? _runAt;
    private readonly TimeSpan? _delay;
    private readonly string? _lane;
    private readonly bool _unlessWaiting;
    private readonly string? _sameWork;
    private readonly string? _notice;
    private readonly bool _shared;
    private readonly bool _uninterruptible;
    private readonly Guid? _tenant;
    private readonly CancellationToken _cancellationToken;

    internal Enqueuing(IJobs? jobs, IJob job, DateTimeOffset? runAt, TimeSpan? delay, string? lane, CancellationToken cancellationToken)
        : this(jobs, job, runAt, delay, lane, unlessWaiting: false, sameWork: null, notice: null, shared: false, uninterruptible: false, tenant: null, cancellationToken)
    {
    }

    private Enqueuing(
        IJobs? jobs,
        IJob job,
        DateTimeOffset? runAt,
        TimeSpan? delay,
        string? lane,
        bool unlessWaiting,
        string? sameWork,
        string? notice,
        bool shared,
        bool uninterruptible,
        Guid? tenant,
        CancellationToken cancellationToken)
    {
        _jobs = jobs;
        _job = job ?? throw new ArgumentNullException(nameof(job));
        _runAt = runAt;
        _delay = delay;
        _lane = lane;
        _unlessWaiting = unlessWaiting;
        _sameWork = sameWork;
        _notice = notice;
        _shared = shared;
        _uninterruptible = uninterruptible;
        _tenant = tenant;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Runs it no earlier than <paramref name="delay"/> from now: <c>.In(24.Hours)</c>.</summary>
    public Enqueuing In(TimeSpan delay)
    {
        if (delay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(delay), delay, "In cannot be negative — a job cannot run in the past.");
        }

        return new Enqueuing(_jobs, _job, null, delay, _lane, _unlessWaiting, _sameWork, _notice, _shared, _uninterruptible, _tenant, _cancellationToken);
    }

    /// <summary>Runs it no earlier than <paramref name="moment"/>: <c>.At(midnight)</c>.</summary>
    public Enqueuing At(DateTimeOffset moment) => new(_jobs, _job, moment, null, _lane, _unlessWaiting, _sameWork, _notice, _shared, _uninterruptible, _tenant, _cancellationToken);

    /// <summary>
    ///     Runs the job in a lane: jobs of one lane run one at a time, in the order they are due,
    ///     while different lanes run side by side - a lane per pump, per customer, per mailbox.
    /// </summary>
    public Enqueuing InLane(string lane)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(lane);
        return new Enqueuing(_jobs, _job, _runAt, _delay, lane, _unlessWaiting, _sameWork, _notice, _shared, _uninterruptible, _tenant, _cancellationToken);
    }

    /// <summary>
    ///     Writes nothing when the same work already waits in this lane and has not been claimed yet:
    ///     <c>var asked = await Jobs.Enqueue(new AskStatus(pump.Id)).InLane(pump.Id).UnlessWaiting();</c> is
    ///     <see langword="false" /> when it was skipped.
    /// </summary>
    /// <remarks>
    ///     "The same work" is the same lane, tenant, job kind and serialized payload. A copy that has been claimed —
    ///     running, or waiting for a retry — does not count, so a new round can wait behind a running one. The job
    ///     table decides, through a unique index, so two hosts enqueueing at once still leave one waiting row.
    /// </remarks>
    public Enqueuing UnlessWaiting() => new(_jobs, _job, _runAt, _delay, _lane, unlessWaiting: true, sameWork: null, _notice, _shared, _uninterruptible, _tenant, _cancellationToken);

    /// <summary>
    ///     Writes nothing when work of the same <paramref name="key" /> already waits in this lane, unclaimed:
    ///     <c>await Jobs.Enqueue(new Redistribute(company, User.Current?.Id)).UnlessWaiting(company.ToString());</c> — what
    ///     <see cref="UnlessWaiting()" /> does, with the key naming the work in place of the whole payload.
    /// </summary>
    /// <remarks>
    ///     "The same work" is then the same lane, tenant, job kind and key: a job that carries who asked, or when, is still
    ///     the same as the one already waiting for the same company. Two kinds of job never share a key.
    /// </remarks>
    /// <param name="key">What names the work — at most 1,024 characters.</param>
    public Enqueuing UnlessWaiting(string key) =>
        new(_jobs, _job, _runAt, _delay, _lane, unlessWaiting: true, JobSameWork.Checked(key), _notice, _shared, _uninterruptible, _tenant, _cancellationToken);

    /// <summary>
    ///     Runs the job in its tenant's lane: one at a time with the tenant's other work of <paramref name="lane" />, while
    ///     every other tenant's runs beside it — <c>await Jobs.Enqueue(new ImportFile(file.Id)).InTenantLane("loads");</c>.
    ///     <c>Jobs.Lane(Jobs.TenantLane("loads"))</c> reads it.
    /// </summary>
    /// <param name="lane">Which of the tenant's lanes, or null for its one lane.</param>
    /// <exception cref="InvalidOperationException">No tenant is in flight.</exception>
    public Enqueuing InTenantLane(string? lane = null)
    {
        string tenantLane;
        using (InItsTenant())
        {
            tenantLane = TenantLanes.Of(lane, "Jobs.Enqueue(job).InTenantLane()");
        }

        return new(_jobs, _job, _runAt, _delay, tenantLane, _unlessWaiting, _sameWork, _notice, _shared, _uninterruptible, _tenant, _cancellationToken);
    }

    /// <summary>
    ///     Shows the job to whoever enqueues it, under <paramref name="title" />:
    ///     <c>await Jobs.Enqueue(new ImportPrices(file.Id)).Shown($"Import of {file.Name}");</c>. A
    ///     <see cref="WorkReported" /> says it waits and runs — with the count its <c>Jobs.Report(done, of)</c> moves — and when
    ///     it is done, warned, failed or stopped. Nobody else sees it — unless <see cref="ByTenant" /> shares it
    ///     — in no other tenant; a job enqueued by nobody signed in is shown to nobody.
    /// </summary>
    /// <param name="title">What the work is, in words for the person who started it — at most 256 characters.</param>
    public Enqueuing Shown(string title) =>
        new(_jobs, _job, _runAt, _delay, _lane, _unlessWaiting, _sameWork, JobNotice.Checked(title), _shared, _uninterruptible, _tenant, _cancellationToken);

    /// <summary>
    ///     Shows the noticed job to its tenant's other users too — <c>.Shown($"Import of {file.Name}").ByTenant()</c> — those who
    ///     may run it themselves: who passes its handler's <c>[Authorize]</c>. Never to another tenant, nor to nobody signed in.
    ///     Unmarked, a job is its enqueuer's alone.
    /// </summary>
    /// <remarks>
    ///     Awaiting it throws when there is nothing to share or nobody to share it with: no <c>.Shown(…)</c>, or no tenant in
    ///     flight where it is enqueued.
    /// </remarks>
    public Enqueuing ByTenant() => new(_jobs, _job, _runAt, _delay, _lane, _unlessWaiting, _sameWork, _notice, shared: true, _uninterruptible, _tenant, _cancellationToken);

    /// <summary>
    ///     Marks the job as work a deploy must not cut while it runs — programming a device, a long download from it:
    ///     <c>await Jobs.Enqueue(new ProgramPump(pump.Id)).InLane(pump.Id).Uninterruptible();</c>. <c>rask deploy</c>
    ///     asks the running version for such work (<c>dotnet App.dll rask jobs busy</c>) before it stops or replaces it, and
    ///     waits until none runs — up to <c>--wait-for-work</c>, 30 minutes unless it says otherwise.
    /// </summary>
    /// <remarks>
    ///     Only a job at run counts: one waiting its turn is simply run by the new version. Unmarked, a job is cut by a deploy
    ///     that outlasts its stop budget, and run again on the new version.
    /// </remarks>
    public Enqueuing Uninterruptible() =>
        new(_jobs, _job, _runAt, _delay, _lane, _unlessWaiting, _sameWork, _notice, _shared, uninterruptible: true, _tenant, _cancellationToken);

    /// <summary>The same enqueue, for the tenant <paramref name="tenant" /> instead of the one in flight.</summary>
    internal Enqueuing ForTenant(Guid tenant) =>
        new(_jobs, _job, _runAt, _delay, _lane, _unlessWaiting, _sameWork, _notice, _shared, _uninterruptible, tenant, _cancellationToken);

    /// <summary>Runs it: <see langword="true" /> when a row was written, <see langword="false" /> when <c>UnlessWaiting</c> skipped it.</summary>
    public TaskAwaiter<bool> GetAwaiter() => AsTask().GetAwaiter();

    /// <summary>Runs it, choosing whether the continuation returns to the captured context.</summary>
    public ConfiguredTaskAwaitable<bool> ConfigureAwait(bool continueOnCapturedContext) =>
        AsTask().ConfigureAwait(continueOnCapturedContext);

    /// <summary>
    ///     Runs it, as a step a walk awaits: <c>await Tenant.Where(…).ForEach(t =&gt; Jobs.Enqueue(job, tenant: t.Id))</c>
    ///     writes one row per tenant, as <c>async t =&gt; await Jobs.Enqueue(…)</c> would.
    /// </summary>
    /// <param name="enqueuing">The enqueue to run.</param>
#pragma warning disable CA2225 // AsTask() is the named alternate; this is what lets a lambda that only enqueues be a step a walk awaits
    public static implicit operator Task(Enqueuing enqueuing) => enqueuing.AsTask();
#pragma warning restore CA2225

    /// <summary>Runs it, as a <see cref="Task{TResult}"/> of whether a row was written.</summary>
    public Task<bool> AsTask()
    {
        if (_shared)
        {
            JobNotice.RefuseUnshareable("Jobs.Enqueue(job)", noticed: _notice is not null);
        }

        var jobs = _jobs ?? Jobs.Resolve();
        var cancellationToken = Ambient.Or(_cancellationToken);

        // The tenant it was enqueued for (Jobs.Enqueue(job, tenant:)): asked for first, then ambient while the row is written.
        return _tenant is { } tenant ? InTenant(jobs, tenant, cancellationToken) : Write(jobs, cancellationToken);
    }

    // A tenant no row is keyed by is refused here, where the mistake is, rather than as a job that fails in a tenant
    // nobody has. An archived one is a row like any other: which tenants still get work is the app's own loop's call.
    private async Task<bool> InTenant(IJobs jobs, Guid tenant, CancellationToken cancellationToken)
    {
        if (await CurrentRows.TenantExists(tenant, cancellationToken).ConfigureAwait(false) == false)
        {
            throw new ArgumentException(
                $"No tenant is keyed {tenant}: Jobs.Enqueue(job, tenant:) names a tenant the app has no row for.",
                nameof(tenant));
        }

        using (TenantInFlight.Use(tenant))
        {
            return await Write(jobs, cancellationToken).ConfigureAwait(false);
        }
    }

    private Task<bool> Write(IJobs jobs, CancellationToken cancellationToken)
    {
        // Ambient while the write starts: the write's own awaits carry it on to where the row is built, and it ends here.
        var notice = JobNotice.Use(_notice, _shared);
        var sameWork = JobSameWork.Use(_sameWork);
        var uninterruptible = JobUninterruptible.Use(_uninterruptible);
        try
        {
            return _unlessWaiting
                ? jobs.EnqueueUnlessWaiting(_job, _runAt, _delay, _lane, cancellationToken)
                : Added(jobs.Enqueue(_job, _runAt, _delay, _lane, cancellationToken));
        }
        finally
        {
            uninterruptible.Dispose();
            sameWork.Dispose();
            notice.Dispose();
        }
    }

    // The tenant it was enqueued for (Jobs.Enqueue(job, tenant:)) while the row is built, or nothing: the one in flight.
    private IDisposable? InItsTenant() => _tenant is { } tenant ? TenantInFlight.Use(tenant) : null;

    private static async Task<bool> Added(Task add)
    {
        await add.ConfigureAwait(false);
        return true;
    }
}
