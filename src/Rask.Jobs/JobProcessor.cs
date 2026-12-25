using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Data;
using Rask.Hosting.Shared;
using Rask.Values;

namespace Rask.Jobs;

/// <summary>
/// Polls the <see cref="Job"/> table on a schedule and runs each due job by handing it to its
/// <see cref="IJobHandler{TJob}"/>, as the build registered it. At-least-once:
/// a job runs at least once and, on failure, is retried with exponential backoff up to
/// <see cref="JobsOptions.MaxAttempts"/> (after which it is left as a dead letter). Also enqueues due
/// interval-recurring jobs; completed ones are pruned by <c>Job</c>'s own <c>b.Prune(…)</c> (<c>Prune:Job</c>). A failing
/// job never crashes the app. Each processor <b>leases</b> the batch it claims, so several instances is
/// safe; see <c>docs/scaling.md</c> for what a lease does and does not guarantee.
/// </summary>
/// <typeparam name="TContext">The application's <see cref="DbContext"/> that owns the jobs tables.</typeparam>
public sealed partial class JobProcessor<TContext>(
    IDbContextFactory<TContext> contextFactory,
    IServiceScopeFactory scopeFactory,
    JobsOptions options,
    TimeProvider timeProvider,
    JobMetrics metrics,
    ILogger<JobProcessor<TContext>> logger) : BackgroundService, IAsyncDisposable
    where TContext : DbContext
{

    private static TimeSpan SweepInterval => TimeSpan.FromMinutes(1);
    private DateTime _lastSweep;
    private readonly JobSweep<TContext> _sweep = new(contextFactory, timeProvider, options);

    /// <summary>Identifies this instance in logs — not persisted; the per-batch token is what rows carry.</summary>
    private readonly Guid _instanceId = Guid.NewGuid();

    /// <summary>The token on the batch currently in flight, so shutdown can hand it back.</summary>
    // The claims this instance still holds: StopAsync gives back what a shutdown cut short.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, byte> _leases = new();

    // The lanes at work: each is one task, and the poll loop goes on while they run.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Task, byte> _running = new();

    // The jobs in a handler right now, by id: what a stopping instance says it is waiting for, and what the watch looks at.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, JobRun> _inFlight = new();

    private readonly JobWatch<TContext> _watch = new(contextFactory, timeProvider, logger);

    // What watched jobs say (.Shown): published in order, off the jobs' own flows.
    private readonly JobWorkFeed _feed = new(scopeFactory, logger);

    // Whether the database has its schema yet: a host can start before it does (StoreSchema).
    private readonly StoreSchema _schema = new();

    private int _looks;

    /// <summary>How many times the watch has looked at the running jobs: what a test waits on after it moves the clock.</summary>
    internal int Looks => Volatile.Read(ref _looks);

    private CancellationTokenSource _grace = new();

    /// <summary>How often a stopping instance says which jobs it still waits for. Shortened in tests.</summary>
    internal TimeSpan DrainReportInterval { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>How long stopping waits for the lanes to give up once the host's budget has ended.</summary>
    private static TimeSpan CancelledLaneWait => TimeSpan.FromSeconds(2);

    // Whether this instance has a batch of jobs without a lane at work: it takes one at a time.
    private int _defaultLaneRunning;

    private sealed class ClaimRun(Guid token, int lanes)
    {
        public Guid Token { get; } = token;

        public int Open = lanes;

        public bool Cut;
    }

    /// <summary>
    /// Atomically takes a batch of due jobs for this instance, so a second processor cannot run them too.
    /// </summary>
    /// <remarks>
    /// Three steps, and the middle one is the whole design: a single <c>UPDATE … WHERE</c> whose predicate
    /// re-tests claimability, re-evaluated against the row version the winner committed — on SQLite by
    /// having one writer, and on a client-server provider you bring yourself by its own concurrent-update
    /// semantics — so a row can be claimed by exactly one instance, with no <c>SKIP LOCKED</c> and no
    /// provider-specific SQL.
    ///
    /// <para>The predicate tests <em>lease expiry</em>, not <c>ClaimToken == null</c>. That is what makes
    /// crash recovery free: an instance that dies holding rows never clears its token, so a null test would
    /// hide that work forever and force a second sweeper to exist. Expiry brings it back on its own.</para>
    /// </remarks>
    internal async Task<List<Job>> ClaimAsync(TContext db, DateTime now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var includeDefault = Volatile.Read(ref _defaultLaneRunning) == 0;
        var at = Timestamp.Create(now);
        var ids = await DueIdsAsync(db, at, includeDefault, cancellationToken).ConfigureAwait(false);

        if (ids.Count == 0)
        {
            return [];
        }

        // Ascending, so two instances updating overlapping id sets lock rows in the same order. A deadlock
        // is still possible on a client-server database; the cycle's catch turns it into "retry next poll".
        ids.Sort();

        var token = Guid.NewGuid();
        var until = Timestamp.Create(now + options.LeaseDuration);

        // Attempts is incremented HERE, not on failure. A job that takes the process down with it (OOM, an
        // eviction, a FailFast) never reaches the failure path, so counting only failures would leave it
        // retried by every instance forever — MaxAttempts would never dead-letter it. Claim-time counting
        // makes "attempts started" the meaning, which is the one that bounds a crash loop.
        var claimed = await db.Set<Job>()
            .Where(j => ids.Contains(j.Id)
                && j.ProcessedAt == null
                && (j.ClaimedUntil == null || j.ClaimedUntil <= at))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(j => j.ClaimToken, token)
                    .SetProperty(j => j.ClaimedUntil, until)
                    .SetProperty(j => j.Attempts, j => j.Attempts + 1)
                    // Claimed work is no longer waiting: the same work may wait behind it from here on.
                    .SetProperty(j => j.WaitingKey, (string?)null)
                    // Last, the newest column: a database that lacks an older one is named that older one's migration first.
                    .SetProperty(j => j.StartedAt, at),
                cancellationToken)
            .ConfigureAwait(false);

        if (claimed == 0)
        {
            return [];
        }

        _leases[token] = 0;

        // Filtered on the id list as well as the token, so this rides the primary key — which is why no
        // index on ClaimToken is needed.
        return await db.Set<Job>()
            .Where(j => ids.Contains(j.Id) && j.ClaimToken == token)
            .OrderBy(j => j.RunAt)
            .ThenBy(j => j.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Ids of what may be claimed now: the default lane's due jobs, and the first due job of each other lane.
    private async Task<List<Guid>> DueIdsAsync(TContext db, Timestamp now, bool includeDefault, CancellationToken cancellationToken)
    {
        // A named lane with a job in flight (here or on another instance) is busy: nothing of it is claimed
        // until that job has let go of its lease.
        var busy = await db.Set<Job>()
            .Where(j => j.Lane != null && j.ProcessedAt == null && j.ClaimedUntil > now)
            .Select(j => j.Lane)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // And a lane whose job still runs HERE, whatever its row says: a row marked done or deleted from outside frees the
        // lane in the table before this host has stopped the work, and the lane's next job waits for it — so the first is the
        // one stopped, and two never run at once on this host.
        busy.AddRange(_inFlight.Values.Where(run => run.Lane is not null).Select(run => run.Lane));

        // Jobs without a lane are a batch, one after the other, as they always were - and a batch of this
        // instance at a time. Other instances take their own: without a lane nothing is held back.
        var ids = !includeDefault
            ? new List<Guid>()
            : await Due(db, now)
                .Where(j => j.Lane == null)
                .Select(j => j.Id)
                .Take(options.BatchSize)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false);

        // A named lane offers one job: the first one due. The rest wait their turn behind it.
        var heads = await Due(db, now)
            .Where(j => j.Lane != null
                && !busy.Contains(j.Lane)
                && !db.Set<Job>().Any(earlier => earlier.Lane == j.Lane
                    && earlier.ProcessedAt == null
                    && earlier.Attempts < options.MaxAttempts
                    && (earlier.RunAt < j.RunAt || (earlier.RunAt == j.RunAt && earlier.Id < j.Id))))
            .Select(j => j.Id)
            .Take(options.BatchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        ids.AddRange(heads);

        return ids;
    }

    private IQueryable<Job> Due(TContext db, Timestamp now) =>
        db.Set<Job>()
            .Where(j => j.ProcessedAt == null
                && j.Attempts < options.MaxAttempts
                && j.RunAt <= now
                && (j.ClaimedUntil == null || j.ClaimedUntil <= now))
            .OrderBy(j => j.RunAt)
            .ThenBy(j => j.Id);

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // SIGTERM stops the claiming, not the work: the lanes at work keep a live token. The host token only
        // ARMS ShutdownGracePeriod on this source — infinite by default, so a job is cancelled when the host's
        // own shutdown budget ends (StopAsync) and not before. The loop refuses to START anything new the
        // moment the host token fires, so stopping waits for the jobs already running, never for the queue.
        //
        // Declaration order is load-bearing: `_grace` is replaced before the registration exists, and the
        // registration is disposed first. The reverse order lets the callback call CancelAfter on an
        // already-disposed source and throw during shutdown.
        _grace = new CancellationTokenSource();
        using var grace = _grace;
        using var registration = stoppingToken.Register(() => grace.CancelAfter(options.ShutdownGracePeriod));
        using var renewing = new CancellationTokenSource();
        var renewals = RenewLeasesAsync(renewing.Token);
        var watching = WatchAsync(renewing.Token);
        var feeding = _feed.Run(renewing.Token);
        using var timer = new PeriodicTimer(options.PollInterval);
        try
        {
            // The next poll comes at the timer's tick, or sooner when a job a caller awaits is written. A PeriodicTimer
            // allows one wait at a time, so a tick still pending when the wake wins is kept for the next round.
            Task<bool>? tick = null;
            while (true)
            {
                // Taken before the poll, so a job a caller awaits that is written during it still wakes the next one.
                var woken = options.Signals.Woken;
                await RunCycleAsync(stoppingToken).ConfigureAwait(false);
                tick ??= timer.WaitForNextTickAsync(stoppingToken).AsTask();
                if (await Task.WhenAny(tick, woken.WaitAsync(stoppingToken)).ConfigureAwait(false) != tick)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    continue;
                }

                if (!await tick.ConfigureAwait(false))
                {
                    break;
                }

                tick = null;
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        finally
        {
            // Stopping waits for the lanes at work: they finish, or the end of the budget cancels them.
            await WaitForRunningJobsAsync().ConfigureAwait(false);
            await renewing.CancelAsync().ConfigureAwait(false);
            await renewals.ConfigureAwait(false);
            await watching.ConfigureAwait(false);
            await feeding.ConfigureAwait(false);
        }
    }

    // Says what it waits for while it waits, so `rask deploy` can show why the old container is still up.
    private async Task WaitForRunningJobsAsync()
    {
        var lanes = Task.WhenAll(_running.Keys);
        while (!lanes.IsCompleted)
        {
            ReportRunningJobs();

            await Task.WhenAny(lanes, Task.Delay(DrainReportInterval, timeProvider, CancellationToken.None)).ConfigureAwait(false);
        }

        await lanes.ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps this instance's claims from expiring while their jobs run, so a job that takes longer than
    /// <see cref="JobsOptions.LeaseDuration"/> — or the new container of a deploy, polling while the old one
    /// finishes — never starts it a second time.
    /// </summary>
    private async Task RenewLeasesAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(options.LeaseDuration / 3);
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                await RenewLeasesOnceAsync().ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Stopped: every lane has finished.
        }
    }

    internal async Task RenewLeasesOnceAsync()
    {
        var held = _leases.Keys.Select(lease => (Guid?)lease).ToList();
        if (held.Count == 0)
        {
            return;
        }

        try
        {
            var db = await contextFactory.CreateDbContextAsync(CancellationToken.None).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);
            var until = Timestamp.At(timeProvider.GetUtcNow() + options.LeaseDuration);
            await db.Set<Job>()
                .Where(j => held.Contains(j.ClaimToken) && j.ProcessedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.ClaimedUntil, until), CancellationToken.None)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A missed renewal is retried on the next tick; the lease outlasts two of them.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LeaseRenewalFailed(logger, ex);
        }
    }

    /// <summary>
    /// Looks at the jobs running here once a poll, and stops those that must stop (<see cref="JobWatch{TContext}"/>). Its own
    /// loop, so a job is still stopped at its limit while a stopping host waits for it.
    /// </summary>
    private async Task WatchAsync(CancellationToken stop)
    {
        using var timer = new PeriodicTimer(options.PollInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                await _watch.Look([.. _inFlight.Values], stop).ConfigureAwait(false);
                Interlocked.Increment(ref _looks);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // Stopped: every lane has finished.
        }
    }

    internal void ReportRunningJobs()
    {
        if (_inFlight.IsEmpty || !logger.IsEnabled(LogLevel.Information))
        {
            return;
        }

        var running = DescribeInFlight();
        WaitingForRunningJobs(logger, _inFlight.Count, running);
    }

    // "AtPump (3m12s), Backup (4s)": each job's short type name and how long it has been running.
    private string DescribeInFlight() =>
        string.Join(", ", _inFlight.Values.Select(j => $"{JobSerializerRegistry.ShortName(j.Type)} ({StopElapsed.Compact(timeProvider.GetElapsedTime(j.StartedTimestamp))})"));

    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Not before the database has its schema: until then there is no row to work on (StoreSchema).
            if (!await _schema.Made(contextFactory, () => WaitingForSchema(logger), cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            await EnqueueDueRecurringAsync(cancellationToken).ConfigureAwait(false);
            await DrainAsync(cancellationToken).ConfigureAwait(false);
            await SweepAsync(cancellationToken).ConfigureAwait(false);
            await SampleQueueDepthAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw; // shutting down — let ExecuteAsync end
        }
#pragma warning disable CA1031 // A transient DB error (e.g. SQLITE_BUSY) must not fault the service and stop the host — retry next poll.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (!ReportMissingColumn(ex))
            {
                CycleFailed(logger, ex);
            }
        }
    }

    // A column a later Rask.Jobs added and this database lacks: said with the two commands that add it, rather than as the
    // generic failure. Answers whether it was one.
    private bool ReportMissingColumn(Exception ex)
    {
        if (IsMissingColumn(ex, nameof(Job.ClaimToken)) || IsMissingColumn(ex, nameof(Job.ClaimedUntil)))
        {
            // The generic message would send someone reading a stack trace instead of running two
            // commands. This failure is also invisible without it: the exception is swallowed here,
            // so the app looks healthy while logging the same error every poll, forever.
            LeaseColumnsMissing(logger, ex, "scaling.md#running-more-than-one-instance");
            return true;
        }

        if (IsMissingColumn(ex, nameof(Job.UserId)))
        {
            // The same silent failure as the lease columns above, from a later upgrade. Checked second, so
            // a database missing both is sent to the older migration first.
            UserColumnMissing(logger, ex);
            return true;
        }

        if (IsMissingColumn(ex, nameof(Job.Lane)))
        {
            LaneColumnMissing(logger, ex);
            return true;
        }

        if (IsMissingColumn(ex, nameof(Job.WaitingKey)))
        {
            WaitingKeyColumnMissing(logger, ex);
            return true;
        }

        if (IsMissingColumn(ex, nameof(Job.UserClaims)))
        {
            UserClaimsColumnMissing(logger, ex);
            return true;
        }

        if (IsMissingColumn(ex, nameof(Job.Awaited)) || IsMissingColumn(ex, nameof(Job.Result)))
        {
            ResultColumnsMissing(logger, ex);
            return true;
        }

        if (IsMissingColumn(ex, nameof(Job.Stopped)) || IsMissingColumn(ex, nameof(Job.StartedAt)))
        {
            StopColumnsMissing(logger, ex);
            return true;
        }

        return ReportMissingWorkColumn(ex);
    }

    // The columns of the work its enqueuer watches (#1293) and of who else sees it, its batch and how it ended (#1368).
    private bool ReportMissingWorkColumn(Exception ex)
    {
        if (IsMissingWorkColumn(ex))
        {
            WorkColumnsMissing(logger, ex);
            return true;
        }

        if (IsMissingOutcomeColumn(ex))
        {
            OutcomeColumnsMissing(logger, ex);
            return true;
        }

        if (IsMissingQuotedColumn(ex, nameof(Job.Uninterruptible)))
        {
            UninterruptibleColumnMissing(logger, ex);
            return true;
        }

        return false;
    }

    private async Task DrainAsync(CancellationToken cancellationToken)
    {
        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        var batch = await ClaimAsync(db, now, cancellationToken).ConfigureAwait(false);

        if (batch.Count == 0)
        {
            return;
        }

        // Each lane goes its own way, so a long job holds up its own lane and no other. The jobs leave this
        // context for the lane's own, which writes their outcomes as they come.
        db.ChangeTracker.Clear();
        var lanes = batch.GroupBy(job => job.Lane, StringComparer.Ordinal).Select(lane => lane.ToList()).ToList();
        var claim = new ClaimRun(batch[0].ClaimToken!.Value, lanes.Count);

        foreach (var lane in lanes)
        {
            StartLane(lane, claim, cancellationToken);
        }
    }

    private void StartLane(List<Job> jobs, ClaimRun claim, CancellationToken cancellationToken)
    {
        var withoutLane = jobs[0].Lane is null;
        if (withoutLane)
        {
            Volatile.Write(ref _defaultLaneRunning, 1);
        }

        var task = RunLaneAsync(jobs, _grace.Token, cancellationToken);
        _running[task] = 0;
        _ = task.ContinueWith(
            finished =>
            {
                _running.TryRemove(finished, out _);
                if (withoutLane)
                {
                    Volatile.Write(ref _defaultLaneRunning, 0);
                }

                // A lane cut short leaves jobs claimed: they stay on the list StopAsync gives back.
                claim.Cut |= !finished.Result;
                if (Interlocked.Decrement(ref claim.Open) == 0 && !claim.Cut)
                {
                    _leases.TryRemove(claim.Token, out _);
                }
            },
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    // One lane's jobs, one after the other. Nothing leaves here: a lane's failure is its own and the others go on. False when
    // a shutdown cut it short, so its claim stays for StopAsync to hand back.
    private async Task<bool> RunLaneAsync(List<Job> jobs, CancellationToken graceToken, CancellationToken cancellationToken)
    {
        try
        {
            var db = await contextFactory.CreateDbContextAsync(CancellationToken.None).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);
            db.AttachRange(jobs);

            foreach (var job in jobs)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                try
                {
                    switch (await RunAsync(job, graceToken, cancellationToken).ConfigureAwait(false))
                    {
                        case Outcome.Interrupted:
                            return false; // leave this and the rest for the next run
                        case Outcome.Theirs:
                            // Ended outside the processor: their row, their outcome. Detached, or the next job's save writes it.
                            db.Entry(job).State = EntityState.Detached;
                            break;
                        default:
                            await SaveOutcomeAsync(db, job).ConfigureAwait(false);
                            SayEnd(db, job);
                            break;
                    }
                }
                finally
                {
                    options.Signals.Over(job.Id);
                }

                if (job.Awaited)
                {
                    options.Signals.Saved(job.Id);
                }
            }

            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return false; // shutting down
        }
#pragma warning disable CA1031 // A failing lane must not stop the others or crash the app - its rows are claimed until the lease runs out.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Not cut short by a shutdown: its claim is let go, so the lease is no longer renewed and its rows come back
            // when it runs out — each counted as the attempt it was. Kept, it would be renewed for as long as this
            // instance lives and handed back by StopAsync with that attempt undone: never retried, never dead-lettered.
            CycleFailed(logger, ex);
            return true;
        }
    }

    private async Task<Outcome> RunAsync(Job job, CancellationToken graceToken, CancellationToken cancellationToken)
    {
        if (Read(job, out var unread) is not { } command)
        {
            return unread;
        }

        // Its own token, tied to the host's grace: stopping this job cancels this one and no other.
        var run = new JobRun(job, timeProvider, graceToken);
        _inFlight[job.Id] = run;
        options.Signals.Began(run);
        job.Began(Timestamp.Create(run.Started));
        SayStart(run);
        try
        {
            // Asked to stop before it started — on a host that has since gone, or between its claim and now: it never runs.
            if (job.Stopped is { } asked)
            {
                run.TryStop(asked);
                return Stopped(job, run, asked);
            }

            var (after, idleFor) = options.LimitsOf(job.Type, command);
            run.Limit(after, idleFor);
            var answer = await DispatchAsync(job, command, run).ConfigureAwait(false);

            // Once a stop is asked the job ends stopped, whatever its handler went on to return.
            return run.End() is { } why ? Stopped(job, run, why) : Done(job, run, answer);
        }
        catch (Exception) when (run.End() is not null)
        {
            // Whatever the work threw once it was stopped — the cancellation it was handed, or a database call that gave up
            // on it — is the stop, not a failure.
            return Stopped(job, run, run.Stopped!.Value);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            // On the HOST token, not the grace token: only the host token arms the grace, so a grace expiry satisfies it, while
            // a handler's own cancellation counts below as the failure it is. A shutdown is not a stop: nothing stopped it.
            return Interrupted(job, ex);
        }
#pragma warning disable CA1031 // A failing job must not stop the drain or crash the app — record + retry with backoff.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            // Failed (Jobs.Fail), then threw — or a write it ran refused (a Conflict, NotFound, …): failed for good, with
            // the sentence; a retry would meet the same reason.
            var outcome = run.IsRefused || JobRefusal.Ends(run, ex) ? Refused(job, run) : Fail(job, ex.Message);
            SayFailed(job, ex);
            return outcome;
        }
        finally
        {
            Finish(job, run);
        }
    }

    // A failure logged with the tenant it ran in, so one tenant's run of an [EachTenant] job is told apart from the others.
    private void SayFailed(Job job, Exception ex)
    {
        if (job.TenantId is { } tenant)
        {
            JobFailedInTenant(logger, ex, job.Id, tenant, job.Attempts);
        }
        else
        {
            JobFailed(logger, ex, job.Id, job.Attempts);
        }
    }

    // The job, or the failed attempt it is when its type is not registered or its payload no longer reads (hand-edited,
    // or a type whose shape changed). That is this job's failure, not the lane's: thrown from here it would end the lane with
    // every row still claimed.
    private IJob? Read(Job job, out Outcome unread)
    {
        unread = Outcome.Ours;
        try
        {
            if (JobSerializerRegistry.Deserialize(job.Type, job.Payload) is { } command)
            {
                return command;
            }

            unread = Unregistered(job);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            JobFailed(logger, ex, job.Id, job.Attempts);
            unread = Fail(job, $"The payload of job type '{job.Type}' does not read: {ex.Message}");
        }

        return null;
    }

    // An unregistered type is a failure like any other, and counts toward the dead letter it will become — a renamed job that
    // nobody re-registered is the most ordinary way a production queue starts abandoning work, so it must not be invisible.
    private Outcome Unregistered(Job job)
    {
        UnregisteredType(logger, job.Id, job.Type);
        return Fail(job, $"No registered job type '{job.Type}'.");
    }

    // Its handler is over: nothing stops it any more, and what it last said goes on its row with its outcome — the watch
    // writes it at most once a poll, and this is the last.
    private void Finish(Job job, JobRun run)
    {
        run.End();
        _inFlight.TryRemove(job.Id, out _);
        job.Reported(run.Latest.Progress, run.Latest.Done, run.Latest.Of);
        run.Release();
    }

    // A watched job: its enqueuer sees it start, then each report at most four times a second, then its end once that is saved.
    private void SayStart(JobRun run)
    {
        if (!run.IsNoticed)
        {
            return;
        }

        run.Say = _feed.Say;
        _feed.Say(run.ToWork(WorkState.Running, default));
    }

    // A watched job's end, once its row says it: done, stopped, failed for good — or, a failed attempt with more to come, still
    // to run. Not when the row was lost to another instance (detached): its outcome is that one's to say.
    private void SayEnd(TContext db, Job job)
    {
        if (!JobWork.IsNoticed(job) || db.Entry(job).State == EntityState.Detached)
        {
            return;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        _feed.Say(JobWork.Of(job, JobWork.StateOf(job, options.MaxAttempts, now), now));
    }

    private Outcome Done(Job job, JobRun run, string? answer)
    {
        if (run.IsRefused)
        {
            return Refused(job, run);
        }

        job.Answered(answer);
        job.Completed(Timestamp.At(timeProvider.GetUtcNow()));
        job.Concluded(run.Outcome, run.Detail);
        job.Release();
        metrics.Processed(job.Type, timeProvider.GetElapsedTime(run.StartedTimestamp).TotalMilliseconds);
        return Outcome.Ours;
    }

    // Its handler failed it (Jobs.Fail): ended, failed for good with what it said — processed, so never tried again and no
    // dead letter. Counted as the failure it is.
    private Outcome Refused(Job job, JobRun run)
    {
        job.Refused(run.Detail, Timestamp.At(timeProvider.GetUtcNow()));
        job.Release();
        metrics.Failed(job.Type);
        return Outcome.Ours;
    }

    // Shutdown outlived the grace. Attempts and RunAt are deliberately untouched: a redeploy is not a failed attempt, and
    // counting it would march never-failing work toward its dead letter at the cadence you deploy. The row stays immediately
    // eligible and re-runs whole on restart — metered and logged so a grace period that is too short for the work is visible
    // rather than silent. Attempts and the lease are both given back by StopAsync, which owns every row this instance still
    // holds — including ones claimed in this batch but never started. It cannot be done here: an interrupted lane skips the
    // per-item SaveChanges, so an in-memory edit would be discarded while the claim's increment is already on disk.
    private Outcome Interrupted(Job job, OperationCanceledException ex)
    {
        metrics.Interrupted(job.Type);
        InterruptedByShutdown(logger, ex, job.Id, job.Type);
        return Outcome.Interrupted;
    }

    // A stopped job ends as stopped: processed, its claim given back, not failed and not tried again. Except when it was ended
    // outside the processor — then the row is left exactly as whoever ended it left it.
    private Outcome Stopped(Job job, JobRun run, JobStop why)
    {
        metrics.Stopped(job.Type, why);
        switch (why)
        {
            case JobStop.DoneElsewhere:
                JobDoneElsewhere(logger, job.Id, job.Type, job.Lane);
                return Outcome.Theirs;
            case JobStop.TimeLimit:
                JobStoppedAtLimit(logger, job.Id, job.Type, job.Lane, run.After, run.Started, run.LastProgress);
                break;
            case JobStop.Idle:
                JobStoppedIdle(logger, job.Id, job.Type, job.Lane, run.IdleFor, run.LastProgress);
                break;
            default:
                JobStopped(logger, job.Id, job.Type, job.Lane);
                break;
        }

        job.Ended(why, Timestamp.At(timeProvider.GetUtcNow()));
        job.Release();
        return Outcome.Ours;
    }

    // What becomes of a job's row once its run is over.
    private enum Outcome
    {
        // Its outcome is ours to save: done, failed or stopped.
        Ours,

        // Ended outside the processor; nothing is written over it.
        Theirs,

        // Cut short by shutdown: left claimed for StopAsync to hand back.
        Interrupted,
    }

    // Answers what the handler returned, as the JSON the row keeps for a caller awaiting it (Jobs.Run).
    private async Task<string?> DispatchAsync(Job job, IJob command, JobRun run)
    {
        // The job's own token: Current.Cancellation in its handler, cancelled by its stop or the end of the host's grace.
        var token = run.Token;

        // A fresh scope per job isolates scoped handler dependencies (e.g. a DbContext) between jobs.
        var scope = scopeFactory.CreateAsyncScope();
        await using var jobScope = scope.ConfigureAwait(false);

        // A job is work in progress like a request: the static facades (`Mail.Send`, `Jobs.Enqueue`) and the
        // model's reads reach the app through this scope, with nothing injected into the handler — in the app's culture,
        // since a job has no visitor: a bare OrderBy in it orders as the app's database does.
        using var work = Db.UseBackgroundScope(scope.ServiceProvider);

        // Run AS the tenant the job was enqueued for. Without this a handler that reads a
        // tenant-scoped table throws, because background work carries no principal and so has no
        // tenant of its own — the drain sees every tenant's rows precisely so it can do this.
        using var tenant = job.TenantId is { } owner ? TenantInFlight.Use(owner) : null;

        // And AS the user, unconditionally: a job enqueued by nobody runs for nobody, rather than
        // for whatever user happened to be ambient on the processor's own flow.
        using var user = Current.UseUser(job.UserId);

        // With the rights that user had when they enqueued it AND still has, as the scope's signed-in user, and the
        // scope ambient like a request's: so Current.Principal, an [Authorize] check and Pdf.From all see them.
        var principal = await JobPrincipal.For(job, scope.ServiceProvider.GetService<IAccountPrincipals>(), token)
            .ConfigureAwait(false);
        if (principal is not null)
        {
            scope.ServiceProvider.GetService<IScopeUser>()?.SignIn(principal);
        }

        // Its tenant's and user's own rows read now, so Tenant.Current in the handler is a lookup.
        await CurrentRows.Prime(token).ConfigureAwait(false);

        using var ambient = Ambient.Enter(scope.ServiceProvider);

        // So Jobs.Stopped and Jobs.Report reach this run, and a job that awaits a job of its own lane is refused rather than
        // waiting for itself forever.
        using var inFlight = JobInFlight.Enter(run);

        // [EachTenant], found with no tenant: one job for every tenant, each in its own — this run only hands them out.
        if (job.TenantId is null && EachTenantJobs.Marks(command.GetType()))
        {
            var tenants = await EachTenantJobs.HandOut(command, job.Lane, job.Uninterruptible, token).ConfigureAwait(false);
            HandedToEachTenant(logger, job.Id, job.Type, tenants);
            Jobs.Note(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Handed to {tenants} tenant(s)."));
            return null;
        }

        return await JobRegistry.Run(command, scope.ServiceProvider, token).ConfigureAwait(false);
    }

    /// <summary>
    /// Persists THIS job's outcome before moving on (with None so a job that already ran is still marked during
    /// shutdown — otherwise it re-runs on restart). Saving per job bounds an at-least-once re-run to the single
    /// job whose save failed, never the whole batch: one row deleted or edited underneath the drain would
    /// otherwise abort the entire SaveChanges and strip ProcessedAt from every already-executed job in it.
    /// </summary>
    private async Task SaveOutcomeAsync(TContext db, Job job)
    {
        try
        {
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // ClaimToken is the concurrency token, so this means our lease expired mid-job and another
            // instance has taken the row. Its outcome wins; discard ours rather than stamping over it.
            // The job did run twice — at-least-once was always the contract, and the fix for *this*
            // cause is a longer LeaseDuration. This warning is how you find out you need one.
            LeaseLost(logger, ex, job.Id, _instanceId);

            // Not optional: the context is shared across the batch, so a failed entry left attached is
            // retried by the *next* job's SaveChanges and fails that one too.
            db.Entry(job).State = EntityState.Detached;
        }
    }

    // Record a failed attempt and push the next run out by the exponential backoff. Attempts is NOT
    // incremented here — the claim already counted this attempt, so that a job which kills the process
    // still counts toward MaxAttempts instead of being retried forever.
    private Outcome Fail(Job job, string error)
    {
        job.Failed(error, Timestamp.At(timeProvider.GetUtcNow() + options.RetryDelay(job.Attempts)));
        job.Release();
        if (job.Awaited)
        {
            // Its caller is told it failed; a retry later would do the work behind the back of one who may run it again.
            job.GaveUp(options.MaxAttempts);
        }

        metrics.Failed(job.Type);
        if (job.Attempts >= options.MaxAttempts)
        {
            metrics.DeadLettered(job.Type);
        }

        return Outcome.Ours;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Hands back whatever this instance still holds. Without it a rolling deploy parks up to
    /// <see cref="JobsOptions.BatchSize"/> jobs for a whole <see cref="JobsOptions.LeaseDuration"/> — they are
    /// not lost, but "deployed and the queue went quiet for five minutes" is not what anyone expects.
    /// Best-effort by design: the lease expiring is the backstop, so a failure here costs latency, not work.
    /// </remarks>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        // The host's shutdown budget ending is when a running job is cancelled — with the default infinite
        // grace, the only time. Then the lanes get a moment to record it before the claims go back.
        using (cancellationToken.Register(static state => CancelQuietly((CancellationTokenSource)state!), _grace))
        {
            await base.StopAsync(cancellationToken).ConfigureAwait(false);
        }

        // Said again once the budget has ended: the token runs its callbacks newest first, so base.StopAsync's own wait on it
        // can finish, and leave the block above, before the registration's turn comes — disposed unrun, the grace was never
        // cancelled and a running job never told to stop.
        if (cancellationToken.IsCancellationRequested)
        {
            CancelQuietly(_grace);
        }

        if (ExecuteTask is { IsCompleted: false } stopping)
        {
            await stopping.WaitAsync(CancelledLaneWait, CancellationToken.None).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        var held = _leases.Keys.Select(lease => (Guid?)lease).ToList();
        if (held.Count == 0)
        {
            return;
        }

        try
        {
            var db = await contextFactory.CreateDbContextAsync(CancellationToken.None).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            // Attempts goes back with the lease. ClaimAsync increments it up front so a job that takes the
            // process down still reaches MaxAttempts — but a shutdown is not that, and every row still
            // holding our lease unprocessed either never started or was cut off mid-run. Leaving the
            // increment counted would make MaxAttempts a function of DEPLOY CADENCE: at the default of 10,
            // ten unlucky redeploys dead-letter a job that never once failed, with nothing connecting the
            // two. A job that genuinely failed already released its own lease, so it is not in this set.
            //
            // Except a job whose handler is still in it — one that ignored its cancellation past the lanes' wait. Its claim
            // is left to run out: handed back now, another instance would start it while it still runs here.
            var running = _inFlight.Keys.ToList();
            await db.Set<Job>()
                .Where(j => held.Contains(j.ClaimToken) && j.ProcessedAt == null && !running.Contains(j.Id))
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(j => j.ClaimToken, (Guid?)null)
                        .SetProperty(j => j.ClaimedUntil, (Timestamp?)null)
                        .SetProperty(j => j.Attempts, j => j.Attempts - 1),
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Shutdown must not throw: the lease expires on its own, so this is an optimisation.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LeaseReleaseFailed(logger, ex, options.LeaseDuration);
        }
    }

    internal async Task EnqueueDueRecurringAsync(CancellationToken cancellationToken)
    {
        if (options.Recurring.Count == 0)
        {
            return;
        }

        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);
        var now = timeProvider.GetUtcNow().UtcDateTime;

        // Load every recurring job's state in one query rather than one round-trip per definition.
        var names = options.Recurring.Select(r => r.Name).ToList();
        var states = await db.Set<RecurringJobState>()
            .Where(s => names.Contains(s.Name))
            .ToDictionaryAsync(s => s.Name, StringComparer.Ordinal, cancellationToken)
            .ConfigureAwait(false);

        // The validator refuses an unscheduled job at start, so the filter only satisfies the compiler.
        foreach (var definition in options.Recurring)
        {
            if (definition.Schedule is not { } schedule)
            {
                continue;
            }

            states.TryGetValue(definition.Name, out var state);

            if (state is null)
            {
                // A schedule never run before starts as if it had just run at its latest occurrence, so it waits for the
                // next one — unless it asked to catch up (RunOnFirstStart). Either way a lost create race means another
                // instance made the row (and took any tick), so there is nothing to do this cycle.
                var seeded = definition.RunsOnFirstStart ? (DateTime?)null : schedule.Tick(null, now, options.TimeZone).Next;
                if (!await TryCreateStateAsync(db, definition.Name, seeded, cancellationToken).ConfigureAwait(false)
                    || seeded is not null)
                {
                    continue;
                }
            }

            var (dueBefore, next) = schedule.Tick(state?.LastEnqueuedAt?.Utc.UtcDateTime, now, options.TimeZone);

            // Claim the tick with a compare-and-swap on *due-ness*, so exactly one instance enqueues it.
            // Without this, two instances both read the same state, both see it due, and both enqueue —
            // and the two LastEnqueuedAt writes race with nothing to detect the conflict, so neither loses.
            // The result is N× every recurring job, for as long as the app runs.
            //
            // The predicate must be `<= dueBefore`, never `== theValueWeRead`: EF renders equality as
            // `LastEnqueuedAt = @p`, which is never true when the column is NULL, so the very first tick of
            // every recurring job would deadlock forever. This form is null-safe by construction.
            await ClaimTickAsync(db, definition, dueBefore, next, now, cancellationToken).ConfigureAwait(false);
        }
    }

    // The tick's claim and the job it enqueues commit together: claimed in one commit and enqueued in the next, a crash or a
    // failed insert between the two would spend the tick with no job for it — a nightly run silently missed. True when it
    // was this instance's to enqueue.
    private static Task<bool> ClaimTickAsync(
        TContext db, RecurringJob definition, DateTime dueBefore, DateTime next, DateTime now, CancellationToken cancellationToken) =>
        db.Database.CreateExecutionStrategy().ExecuteAsync(
            (db, definition, dueBefore, next, now),
            static async (_, state, token) =>
            {
                var (db, definition, due, then, now) = state;
                var dueBefore = Timestamp.Create(due);
                var next = Timestamp.Create(then);
                db.ChangeTracker.Clear();
                var transaction = await db.Database.BeginTransactionAsync(token).ConfigureAwait(false);
                await using var transactionScope = transaction.ConfigureAwait(false);
                var won = await db.Set<RecurringJobState>()
                    .Where(s => s.Name == definition.Name && (s.LastEnqueuedAt == null || s.LastEnqueuedAt <= dueBefore))
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.LastEnqueuedAt, next), token)
                    .ConfigureAwait(false);

                if (won == 0)
                {
                    return false; // not due, or another instance took this tick
                }

                var (type, payload) = JobSerializerRegistry.Serialize(definition.Factory());
                db.Set<Job>().Add(Job.For(type, payload, Timestamp.Create(now)));
                await db.SaveChangesAsync(token).ConfigureAwait(false);
                await transaction.CommitAsync(token).ConfigureAwait(false);
                return true;
            },
            verifySucceeded: null,
            cancellationToken);

    /// <summary>
    /// Creates the bookkeeping row for a recurring job, returning false when another instance won the race
    /// to create it. Only ever happens once in the lifetime of each recurring job.
    /// </summary>
    private static async Task<bool> TryCreateStateAsync(
        TContext db, string name, DateTime? lastEnqueuedAt, CancellationToken cancellationToken)
    {
        var state = RecurringJobState.For(name, Timestamp.CreateOptional(lastEnqueuedAt));
        db.Set<RecurringJobState>().Add(state);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException)
        {
            // Name is UNIQUE, so the loser gets a constraint violation just as it did when Name was the
            // primary key. Detach it, or the next SaveChanges on this context retries the same doomed insert.
            db.Entry(state).State = EntityState.Detached;
            return false;
        }
    }

    /// <summary>
    /// True when the failure is "<paramref name="column"/> isn't in the database" — i.e. the package was
    /// upgraded but the migration was never applied.
    /// </summary>
    /// <remarks>
    /// Matched on the message because every provider words it differently and none of them has a shared
    /// error code for "no such column". A false positive costs a wrong-but-adjacent log line; a false
    /// negative is just the generic message, so erring toward matching is safe here.
    /// </remarks>
    private static bool IsMissingColumn(Exception exception, string column)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is System.Data.Common.DbException
                && e.Message.Contains(column, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    // The columns of .Shown and Jobs.Report. Two of them are short words a message may hold for other reasons, so they match
    // only as a provider quotes a column: j.Done, 'Done', "Done".
    private static bool IsMissingWorkColumn(Exception exception) =>
        IsMissingColumn(exception, nameof(Job.Notice))
        || IsMissingColumn(exception, nameof(Job.Progress))
        || IsMissingQuotedColumn(exception, nameof(Job.Done))
        || IsMissingQuotedColumn(exception, nameof(Job.Of));

    // The columns of .ByTenant(), Jobs.Enqueue(jobs) and Jobs.Warn/Refuse/Note — every one a word a message may hold, so each
    // matches only as a provider quotes a column.
    private static bool IsMissingOutcomeColumn(Exception exception) =>
        IsMissingQuotedColumn(exception, nameof(Job.Shared))
        || IsMissingQuotedColumn(exception, nameof(Job.Batch))
        || IsMissingQuotedColumn(exception, nameof(Job.Outcome))
        || IsMissingQuotedColumn(exception, nameof(Job.Detail));

    // A column as a provider quotes it: j.Done, 'Done', "Done".
    private static bool IsMissingQuotedColumn(Exception exception, string column) =>
        IsMissingColumn(exception, "." + column)
        || IsMissingColumn(exception, $"'{column}'")
        || IsMissingColumn(exception, $"\"{column}\"");

    // A job whose host died on its last attempt is ended once a minute at most: it can only appear when a lease runs out.
    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (now - _lastSweep < SweepInterval)
        {
            return;
        }

        _lastSweep = now;
        foreach (var job in await _sweep.Sweep(cancellationToken).ConfigureAwait(false))
        {
            JobAbandoned(logger, job.Id, job.Type, job.Attempts);
            metrics.DeadLettered(job.Type);
            if (JobWork.IsNoticed(job))
            {
                _feed.Say(JobWork.Of(job, JobWork.StateOf(job, options.MaxAttempts, now), now));
            }
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Job {Id} ({Type}) is a dead letter: its host stopped while it ran its last attempt ({Attempts}), and its lease ran out.")]
    private static partial void JobAbandoned(ILogger logger, Guid id, string type, int attempts);

    // Only pays for the counts while something is collecting the gauges — see JobMetrics' remarks. Two
    // COUNT(*)s on every 5s poll forever, for an app that exports no metrics, would be a tax on the write
    // lock that nobody asked for.
    private async Task SampleQueueDepthAsync(CancellationToken cancellationToken)
    {
        if (!metrics.WantsQueueDepth)
        {
            return;
        }

        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var pending = await db.Set<Job>()
            .CountAsync(j => j.ProcessedAt == null && j.Attempts < options.MaxAttempts, cancellationToken)
            .ConfigureAwait(false);
        var deadLetters = await db.Set<Job>()
            .CountAsync(j => j.ProcessedAt == null && j.Attempts >= options.MaxAttempts, cancellationToken)
            .ConfigureAwait(false);

        metrics.ObserveQueueDepth(pending, deadLetters);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added lease columns (ClaimToken, ClaimedUntil) that this database does not have. "
            + "Run: rask db add AddJobLeases && rask db update. See docs/{Doc}.")]
    private static partial void LeaseColumnsMissing(ILogger logger, Exception exception, string doc);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added a UserId column (the user a job runs for) that this database does not have. "
            + "Run: rask db add AddJobUser && rask db update.")]
    private static partial void UserColumnMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added a Lane column (what lets jobs of different lanes run side by side) that this database does not have. "
            + "Run: rask db add AddJobLane && rask db update.")]
    private static partial void LaneColumnMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added a WaitingKey column (what lets .UnlessWaiting() skip work that already waits) that this database does not have. "
            + "Run: rask db add AddJobWaitingKey && rask db update.")]
    private static partial void WaitingKeyColumnMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added a UserClaims column (the rights a job's user had when they enqueued it, which it never exceeds) that this database does not have. "
            + "Run: rask db add AddJobUserClaims && rask db update.")]
    private static partial void UserClaimsColumnMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added Awaited and Result columns (what lets a caller await a job's answer with Jobs.Run) that this database does not have. "
            + "Run: rask db add AddJobResult && rask db update.")]
    private static partial void ResultColumnsMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added Stopped and StartedAt columns (what lets a running job be stopped, by hand or at a limit) that this database does not have. "
            + "Run: rask db add AddJobStop && rask db update.")]
    private static partial void StopColumnsMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added Notice, Progress, Done and Of columns (what shows a job its enqueuer watches, and how far along it is) that this database does not have. "
            + "Run: rask db add AddJobProgress && rask db update.")]
    private static partial void WorkColumnsMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added Shared, Batch, Outcome and Detail columns (who else sees a job, the batch it came in, and how its handler said it ended) that this database does not have. "
            + "Run: rask db add AddJobOutcomes && rask db update.")]
    private static partial void OutcomeColumnsMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Jobs added an Uninterruptible column (the work a deploy waits out before it stops the running version) that this database does not have. "
            + "Run: rask db add AddJobUninterruptible && rask db update.")]
    private static partial void UninterruptibleColumnMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        EventName = "JobStopped",
        Level = LogLevel.Information,
        Message = "Job {Id} ({Type}, lane {Lane}) was stopped on request.")]
    private static partial void JobStopped(ILogger logger, Guid id, string type, string? lane);

    [LoggerMessage(
        EventName = "JobStoppedAtLimit",
        Level = LogLevel.Warning,
        Message = "Job {Id} ({Type}, lane {Lane}) was stopped at its time limit {Limit}; started {Started:u}, last progress {Progress:u}.")]
    private static partial void JobStoppedAtLimit(
        ILogger logger, Guid id, string type, string? lane, TimeSpan? limit, DateTime started, DateTime progress);

    [LoggerMessage(
        EventName = "JobStoppedIdle",
        Level = LogLevel.Warning,
        Message = "Job {Id} ({Type}, lane {Lane}) reported no progress for {Idle} and was stopped; last progress {Progress:u}.")]
    private static partial void JobStoppedIdle(ILogger logger, Guid id, string type, string? lane, TimeSpan? idle, DateTime progress);

    [LoggerMessage(
        EventName = "JobDoneElsewhere",
        Level = LogLevel.Warning,
        Message = "Job {Id} ({Type}, lane {Lane}) was marked done or deleted outside the processor; stopped.")]
    private static partial void JobDoneElsewhere(ILogger logger, Guid id, string type, string? lane);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The database has no tables yet, so the job queue waits for its schema before it polls; it starts once the "
                  + "migrations (or the test's own schema) have made them.")]
    private static partial void WaitingForSchema(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job processing cycle failed; retrying on the next poll.")]
    private static partial void CycleFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Id} has an unregistered type '{Type}'.")]
    private static partial void UnregisteredType(ILogger logger, Guid id, string type);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Job {Id} ({Type}) was cancelled by shutdown before it finished; it will run again on restart, "
            + "so its handler must be idempotent. Give it longer with a bigger stop budget (stopTimeout in .rask/deploy.json).")]
    private static partial void InterruptedByShutdown(ILogger logger, Exception exception, Guid id, string type);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Id} failed (attempt {Attempts}).")]
    private static partial void JobFailed(ILogger logger, Exception exception, Guid id, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Id} of tenant {Tenant} failed (attempt {Attempts}).")]
    private static partial void JobFailedInTenant(ILogger logger, Exception exception, Guid id, Guid tenant, int attempts);

    [LoggerMessage(Level = LogLevel.Information, Message = "Job {Id} ({Type}) runs once per tenant: handed to {Tenants} tenant(s).")]
    private static partial void HandedToEachTenant(ILogger logger, Guid id, string type, int tenants);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Job {Id} lost its lease mid-run on instance {Instance}; another instance owns it now. "
            + "Increase JobsOptions.LeaseDuration past the time this job takes.")]
    private static partial void LeaseLost(ILogger logger, Exception exception, Guid id, Guid instance);

    private static void CancelQuietly(CancellationTokenSource source)
    {
        try
        {
            source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The processor already finished: nothing is left to cancel.
        }
    }

    // `rask deploy` reads this line from the stopping container's log to say what it waits for: keep the
    // wording in step with Rask.Cli's StopProgress.
    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Stopping: no new job is claimed; waiting for {Count} running job(s) to finish: {Jobs}")]
    private static partial void WaitingForRunningJobs(ILogger logger, int count, string jobs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not renew the leases of the running jobs; retrying.")]
    private static partial void LeaseRenewalFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not release job leases on shutdown; they expire in {Lease}.")]
    private static partial void LeaseReleaseFailed(ILogger logger, Exception exception, TimeSpan lease);

    /// <summary>Cancels the loop and waits for it to end, so nothing of it runs once the host's dispose has returned.</summary>
    /// <returns>The wait.</returns>
    public async ValueTask DisposeAsync()
    {
        await BackgroundServiceEnd.Awaited(this).ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}
