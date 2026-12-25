using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Data;
using Rask.Values;
using Rask.Wire;
using Rask.Hosting.Shared;

namespace Rask.Outbox;

/// <summary>
/// Polls the <see cref="OutboxMessage"/> table on a schedule and publishes each unprocessed message through
/// Rask's <see cref="IEvents"/>, marking it processed (or recording the failure + attempt
/// count). At-least-once: a message publishes at least once and is retried up to
/// <see cref="OutboxOptions.MaxAttempts"/>. A publish failure never crashes the app.
/// </summary>
/// <typeparam name="TContext">The application's <see cref="DbContext"/> that owns the outbox table.</typeparam>
public sealed partial class OutboxProcessor<TContext>(
    IDbContextFactory<TContext> contextFactory,
    IServiceScopeFactory scopeFactory,
    OutboxOptions options,
    TimeProvider timeProvider,
    OutboxMetrics metrics,
    OutboxSignal signal,
    ILogger<OutboxProcessor<TContext>> logger) : BackgroundService, IAsyncDisposable
    where TContext : DbContext
{
    /// <summary>Identifies this instance in logs — not persisted; the per-batch token is what rows carry.</summary>
    private readonly Guid _instanceId = Guid.NewGuid();

    /// <summary>The token on the batch currently in flight, so shutdown can hand it back.</summary>
    private Guid _lease;

    // Whether the database has its schema yet: a host can start before it does (StoreSchema).
    private readonly StoreSchema _schema = new();

    /// <summary>Whether the app has a model database to run a handler and its mark in one transaction; asked once.</summary>
    private bool? _hasModelDatabase;

    /// <summary>
    /// Atomically takes a batch of unpublished messages for this instance, so a second processor cannot
    /// publish them too. See <c>JobProcessor.ClaimAsync</c> for why the compare-and-swap is portable and
    /// why the predicate tests lease expiry rather than <c>ClaimToken == null</c>.
    /// </summary>
    internal async Task<List<OutboxMessage>> ClaimAsync(TContext db, DateTime utcNow, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        var now = Timestamp.Create(utcNow);

        var ids = await Due(db.Set<OutboxMessage>(), now, options.MaxAttempts)
            .OrderBy(m => m.Id)
            .Take(options.BatchSize)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (ids.Count == 0)
        {
            return [];
        }

        ids.Sort();

        var token = Guid.NewGuid();
        var until = Timestamp.At(now.Utc + options.LeaseDuration);

        // Attempts is incremented HERE, not on failure — a handler that takes the process down never
        // reaches the failure path, and counting only failures would retry it forever.
        var claimed = await db.Set<OutboxMessage>()
            .Where(m => ids.Contains(m.Id)
                && m.ProcessedAt == null
                && (m.ClaimedUntil == null || m.ClaimedUntil <= now))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(m => m.ClaimToken, token)
                    .SetProperty(m => m.ClaimedUntil, until)
                    .SetProperty(m => m.Attempts, m => m.Attempts + 1),
                cancellationToken)
            .ConfigureAwait(false);

        if (claimed == 0)
        {
            return [];
        }

        _lease = token;

        return await db.Set<OutboxMessage>()
            .Where(m => ids.Contains(m.Id) && m.ClaimToken == token)
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Due, and first in its stream: no older row of the same aggregate and handler is running or waiting out its backoff.
    // The older ones still due are claimed in the same batch, ahead of it, so one stream drains in one batch.
    private static IQueryable<OutboxMessage> Due(DbSet<OutboxMessage> rows, Timestamp now, int max) =>
        rows.Where(m => m.ProcessedAt == null
            && m.Attempts < max
            && (m.ClaimedUntil == null || m.ClaimedUntil <= now)
            && (m.NextAttemptAt == null || m.NextAttemptAt <= now)
            && (m.Stream == null || !rows.Any(o => o.Stream == m.Stream
                && o.Handler == m.Handler
                && o.ProcessedAt == null
                && o.Attempts < max
                && o.Id.CompareTo(m.Id) < 0
                && ((o.ClaimedUntil != null && o.ClaimedUntil > now) || (o.NextAttemptAt != null && o.NextAttemptAt > now)))));

    /// <inheritdoc/>
    /// <remarks>Hands back whatever this instance still holds — see <c>JobProcessor.StopAsync</c>.</remarks>
    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken).ConfigureAwait(false);

        if (_lease == Guid.Empty)
        {
            return;
        }

        try
        {
            var db = await contextFactory.CreateDbContextAsync(CancellationToken.None).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);

            // Attempts goes back with the lease. ClaimAsync increments it up front so a message that takes
            // the process down still reaches MaxAttempts — but a shutdown is not that, and every row still
            // holding our lease unpublished either never started or was cut off mid-publish. Leaving the
            // increment counted would make MaxAttempts a function of DEPLOY CADENCE: at the default of 10,
            // ten unlucky redeploys dead-letter a message that never once failed, with nothing connecting
            // the two. A message that genuinely failed already released its own lease, so it is not here.
            await db.Set<OutboxMessage>()
                .Where(m => m.ClaimToken == _lease && m.ProcessedAt == null)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(m => m.ClaimToken, (Guid?)null)
                        .SetProperty(m => m.ClaimedUntil, (Timestamp?)null)
                        .SetProperty(m => m.Attempts, m => m.Attempts - 1),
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

    /// <inheritdoc/>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // A save that wrote rows wakes this at once; the poll is the safety net for everything else. An app with
            // no durable handler has nothing to drain, so it never touches the database — not even to open it.
            while (true)
            {
                if (EventRegistry.HasDurableHandlers)
                {
                    await RunCycleAsync(stoppingToken).ConfigureAwait(false);
                }

                await signal.Wait(options.PollInterval, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    /// <summary>
    ///     One poll: drain the queue, sample the depth. Internal so a test can drive
    ///     exactly one cycle instead of starting the hosted service and sleeping — a fixed sleep is a race
    ///     the machine wins or loses depending on what else is running, which is how these tests came to
    ///     fail only under a full-suite load.
    /// </summary>
    internal async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Not before the database has its schema: until then there is no row to work on (StoreSchema).
            if (!await _schema.Made(contextFactory, () => WaitingForSchema(logger), cancellationToken).ConfigureAwait(false))
            {
                return;
            }

            await DrainAsync(cancellationToken).ConfigureAwait(false);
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
            if (IsMissingColumn(ex, nameof(OutboxMessage.Handler)))
            {
                HandlerColumnMissing(logger, ex, "outbox.md#upgrading");
                return;
            }

            if (IsMissingColumn(ex, nameof(OutboxMessage.ClaimToken), nameof(OutboxMessage.ClaimedUntil)))
            {
                // The generic message would send someone reading a stack trace instead of running two
                // commands. This failure is also invisible without it: the exception is swallowed here,
                // so the app looks healthy while logging the same error every poll, forever.
                LeaseColumnsMissing(logger, ex, "scaling.md#running-more-than-one-instance");
                return;
            }

            if (IsMissingColumn(ex, nameof(OutboxMessage.UserId)))
            {
                // After the older columns, so a database missing one is sent to the older migration first.
                UserColumnMissing(logger, ex);
                return;
            }

            if (IsMissingColumn(ex, nameof(OutboxMessage.Stream), nameof(OutboxMessage.NextAttemptAt)))
            {
                // Checked last: the newest columns.
                StreamColumnsMissing(logger, ex, "outbox.md#upgrading");
                return;
            }

            CycleFailed(logger, ex);
        }
    }

    private async Task DrainAsync(CancellationToken cancellationToken)
    {
        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var batch = await ClaimAsync(db, timeProvider.GetUtcNow().UtcDateTime, cancellationToken).ConfigureAwait(false);

        if (batch.Count == 0)
        {
            return;
        }

        // The in-flight message gets a bounded grace after SIGTERM instead of being cancelled mid-call.
        // The host token ARMS a deadline on this source rather than cancelling it, so user code keeps a
        // live token for ShutdownGracePeriod past the stop signal. (Same shape as the Litestream
        // executor's graceful stop.) One CTS per batch, not per message: the loop's pre-check below
        // refuses to START anything new the moment the host token fires, so at most ONE message is ever
        // behind this deadline.
        //
        // Declaration order is load-bearing: `graceCts` must be declared before `registration` so
        // disposal runs registration-first. The reverse order lets the callback call CancelAfter on an
        // already-disposed source and throw during shutdown.
        using var graceCts = new CancellationTokenSource();
        using var registration = cancellationToken.Register(() => graceCts.CancelAfter(options.ShutdownGracePeriod));
        var graceToken = graceCts.Token;

        using var renewing = new CancellationTokenSource();
        var lease = _lease;
        var renewal = RenewLeaseAsync(lease, renewing.Token);

        var heldBack = new List<Guid>();
        try
        {
            await PublishBatchAsync(db, batch, heldBack, graceToken, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await renewing.CancelAsync().ConfigureAwait(false);
            await renewal.ConfigureAwait(false);
        }

        await HandBackAsync(db, lease, heldBack).ConfigureAwait(false);
    }

    // Publishes the batch in order. A row whose stream (aggregate and handler) failed earlier in the batch is held back:
    // its stream's events reach the handler in the order raised, so it waits for the failed one.
    private async Task PublishBatchAsync(
        TContext db, List<OutboxMessage> batch, List<Guid> heldBack, CancellationToken graceToken, CancellationToken cancellationToken)
    {
        var stopped = new HashSet<(string Stream, string? Handler)>();
        foreach (var message in batch)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (message.Stream is { } stream && stopped.Contains((stream, message.Handler)))
            {
                heldBack.Add(message.Id);
                continue;
            }

            if (await PublishAsync(db, message, graceToken, cancellationToken).ConfigureAwait(false) is not { } outcome)
            {
                break; // leave this and the rest for the next run
            }

            if (outcome == Outcome.ToSave)
            {
                await SaveOutcomeAsync(db, message).ConfigureAwait(false);
            }

            if (message.ProcessedAt is null && message.Stream is { } failed)
            {
                stopped.Add((failed, message.Handler));
            }
        }
    }

    // Rows a failure ahead of them in their stream held back: unclaimed, and their claim's attempt not counted — they never
    // started. The next claim takes them once the failed row is through.
    private static async Task HandBackAsync(TContext db, Guid lease, List<Guid> heldBack)
    {
        if (heldBack.Count == 0)
        {
            return;
        }

        await db.Set<OutboxMessage>()
            .Where(m => heldBack.Contains(m.Id) && m.ClaimToken == lease && m.ProcessedAt == null)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(m => m.ClaimToken, (Guid?)null)
                    .SetProperty(m => m.ClaimedUntil, (Timestamp?)null)
                    .SetProperty(m => m.Attempts, m => m.Attempts - 1),
                CancellationToken.None)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Keeps the batch's claim from running out while its messages publish one after the other. A batch that takes longer
    /// than <see cref="OutboxOptions.LeaseDuration"/> would otherwise be claimed again by another instance — or by this
    /// one's next poll elsewhere — and its later messages published twice.
    /// </summary>
    private async Task RenewLeaseAsync(Guid lease, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(options.LeaseDuration / 3, timeProvider);
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                await RenewLeaseOnceAsync(lease).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The batch is over.
        }
    }

    private async Task RenewLeaseOnceAsync(Guid lease)
    {
        try
        {
            var db = await contextFactory.CreateDbContextAsync(CancellationToken.None).ConfigureAwait(false);
            await using var dbScope = db.ConfigureAwait(false);
            var until = Timestamp.At(timeProvider.GetUtcNow() + options.LeaseDuration);
            await db.Set<OutboxMessage>()
                .Where(m => m.ClaimToken == lease && m.ProcessedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.ClaimedUntil, until), CancellationToken.None)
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
    ///     Runs one claimed message, recording its outcome on the row: whether that outcome is still to be saved, or null
    ///     when shutdown cut it off.
    /// </summary>
    private async Task<Outcome?> PublishAsync(
        TContext db, OutboxMessage message, CancellationToken graceToken, CancellationToken cancellationToken)
    {
        if (Read(message) is not { } e)
        {
            return Outcome.ToSave;
        }

        var startedAt = timeProvider.GetTimestamp();
        var markedInTransaction = options.HandlerInTransaction && HasModelDatabase();
        try
        {
            await HandleAsync(db, message, e, markedInTransaction, graceToken).ConfigureAwait(false);
            metrics.Processed(message.Type, timeProvider.GetElapsedTime(startedAt).TotalMilliseconds);
            return markedInTransaction ? Outcome.Saved : Outcome.ToSave;
        }
        catch (DbUpdateConcurrencyException ex) when (markedInTransaction && ex.Entries.Any(entry => ReferenceEquals(entry.Entity, message)))
        {
            return LostTheLease(db, message, ex);
        }
        catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
        {
            // Shutdown outlived the grace. Attempts is deliberately untouched: a redeploy is not a
            // failed attempt, and counting it would march never-failing work toward its dead
            // letter at the cadence you deploy. The row stays immediately eligible and is
            // re-published whole on restart — metered and logged so a grace period that is too
            // short for the work is visible rather than silent.
            //
            // The filter stays on the HOST token, not the grace token: the grace deadline is only
            // ever armed by the host token firing, so any grace expiry necessarily satisfies it,
            // while a handler's own OperationCanceledException still falls through to the generic
            // catch below and counts as the real failure it is.
            // Attempts and the lease are both given back by StopAsync, which owns every row this
            // instance still holds — including ones claimed in this batch but never started. It
            // cannot be done here: returning null skips the per-item SaveChanges, so an
            // in-memory edit would be discarded while the claim's increment is already on disk.
            metrics.Interrupted(message.Type);
            InterruptedByShutdown(logger, ex, message.Id, message.Type, options.ShutdownGracePeriod);
            return null;
        }
#pragma warning disable CA1031 // A failing handler must not stop the drain or crash the app — record + retry.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            if (markedInTransaction)
            {
                Unmark(db, message);
            }

            if (!SettledAsRefused(message, ex))
            {
                Fail(message, ex.Message);
                PublishFailed(logger, ex, message.Id, message.Attempts);
            }
        }

        return Outcome.ToSave;
    }

    // A write the handler ran refused: its writes rolled back, and the event is settled, not retried — a retry would
    // meet the same reason. Logged, so the operator sees what was refused.
    private bool SettledAsRefused(OutboxMessage message, Exception ex)
    {
        if (RefusalSentences.Of(ex) is not { } sentence)
        {
            return false;
        }

        message.Refused(sentence, Timestamp.At(timeProvider.GetUtcNow()));
        message.Release();
        HandlerRefused(logger, ex, message.Id, message.Type, sentence);
        return true;
    }

    // Whether Db.Transaction can open here: the app registered its model database (AddRaskData<AppDbContext>(), as a
    // RaskApp does). A hand-wired host without one runs its handlers as HandlerInTransaction = false does. Asked once.
    private bool HasModelDatabase()
    {
        if (_hasModelDatabase is { } known)
        {
            return known;
        }

        using var scope = scopeFactory.CreateScope();
        _hasModelDatabase = scope.ServiceProvider.GetService<AmbientContextBinding>() is not null;
        return _hasModelDatabase.Value;
    }

    // A scope per message, as a request has one: what one handler left in a scoped service (a tracked entity, a failed
    // DbContext) never reaches the next message's handler.
    private async Task HandleAsync(
        TContext db, OutboxMessage message, IEvent e, bool markedInTransaction, CancellationToken graceToken)
    {
        var scope = scopeFactory.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            await RunAs(scope.ServiceProvider, message, e, markedInTransaction ? db : null, graceToken).ConfigureAwait(false);
        }

        if (!markedInTransaction)
        {
            MarkPublished(message);
        }
    }

    // The mark met another instance's claim: the lease ran out mid-dispatch. The handler's writes rolled back with it, so
    // this time the event was not handled twice — the instance that owns the row now handles it, once.
    private Outcome LostTheLease(TContext db, OutboxMessage message, DbUpdateConcurrencyException ex)
    {
        LeaseLost(logger, ex, message.Id, _instanceId);
        db.Entry(message).State = EntityState.Detached;
        return Outcome.Saved;
    }

    private void MarkPublished(OutboxMessage message)
    {
        message.Published(Timestamp.At(timeProvider.GetUtcNow()));
        message.Release();
    }

    // The mark rolled back with the handler's writes: the row is as it was claimed, for the failure to be recorded on.
    private static void Unmark(TContext db, OutboxMessage message)
    {
        var entry = db.Entry(message);
        if (entry.State == EntityState.Modified)
        {
            entry.CurrentValues.SetValues(entry.OriginalValues);
            entry.State = EntityState.Unchanged;
        }
    }

    // In one transaction with the handler's own writes. The change is accepted only once that commits, so a rollback leaves
    // the mark unsaved on the entry, for Unmark to take back.
    private async Task RunMarked(TContext db, IServiceProvider provider, OutboxMessage message, IEvent e, CancellationToken graceToken)
    {
        await Db.Transaction(
            async () =>
            {
                await Run(provider, message.Handler, e, graceToken).ConfigureAwait(false);
                MarkPublished(message);
                await db.SaveChangesAsync(acceptAllChangesOnSuccess: false, CancellationToken.None).ConfigureAwait(false);
            },
            cancellationToken: graceToken).ConfigureAwait(false);
        db.ChangeTracker.AcceptAllChanges();
    }

    private enum Outcome
    {
        /// <summary>Recorded on the row, still to be saved.</summary>
        ToSave,

        /// <summary>Saved already — with the handler's writes — or left to the instance that owns the row now.</summary>
        Saved,
    }

    // The message's event, or null once its failed attempt is recorded: its type is not registered, or its payload no longer
    // reads (hand-edited, or an event whose shape changed). Either is this message's failure, not the batch's — thrown from
    // here it would end the drain with the rest of the batch claimed until the lease ran out.
    private IEvent? Read(OutboxMessage message)
    {
        try
        {
            if (OutboxSerializerRegistry.Deserialize(message.Type, message.Payload) is { } e)
            {
                return e;
            }

            // An unregistered type is a failure like any other, and counts toward the dead letter it
            // will become — a renamed event that nobody re-registered is the most ordinary way a
            // production outbox starts abandoning work, so it must not be invisible to metrics.
            Fail(message, $"No registered outbox event type '{message.Type}'.");
            UnregisteredType(logger, message.Id, message.Type);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            Fail(message, $"The payload of outbox event type '{message.Type}' does not read: {ex.Message}");
            PublishFailed(logger, ex, message.Id, message.Attempts);
        }

        return null;
    }

    // A row runs the ONE durable handler it was written for. A handler that has since been renamed or deleted is a
    // failure like an unknown type, on its way to the dead letter where the dashboard shows it.
    /// <summary>Runs the message's handler as the tenant and user it was enqueued for, inside its own work.</summary>
    private async Task RunAs(
        IServiceProvider provider, OutboxMessage message, IEvent e, TContext? markIn, CancellationToken graceToken)
    {
        // Which stored event this is, for a handler that keys a call outside the database by it.
        using var running = DurableEvent.Use(new DurableEvent(message.Id, message.Attempts));

        // Publish AS the tenant the message was enqueued for. Without this a handler that reads a
        // tenant-scoped table throws, because background work carries no principal and so has no
        // tenant of its own — the drain sees every tenant's rows precisely so it can do this.
        using var tenant = message.TenantId is { } owner ? TenantInFlight.Use(owner) : null;

        // And AS the user, unconditionally: an event raised by nobody is handled for nobody, rather than
        // for whatever user happened to be ambient on the processor's own flow.
        using var user = Current.UseUser(message.UserId);

        // A durable handler is work in progress like a request: the static facades (`Mail.Send`,
        // `Jobs.Enqueue`) and the model's reads reach the app through this scope, with nothing injected — in the app's
        // culture, since an event handled later has no visitor.
        using var work = Db.UseBackgroundScope(provider);
        using var cancellation = Ambient.Enter(graceToken);

        // Its tenant's and user's own rows read now, so Tenant.Current in the handler is a lookup.
        await CurrentRows.Prime(graceToken).ConfigureAwait(false);
        if (markIn is not null)
        {
            await RunMarked(markIn, provider, message, e, graceToken).ConfigureAwait(false);
            return;
        }

        await Run(provider, message.Handler, e, graceToken).ConfigureAwait(false);
    }

    private static Task Run(IServiceProvider provider, string? handler, IEvent e, CancellationToken cancellationToken)
    {
        if (handler is not null)
        {
            var invoker = EventRegistry.FindDurableHandler(handler)
                ?? throw new InvalidOperationException(
                    $"No durable handler '{handler}'. It was renamed or deleted after this event was stored.");
            return invoker(provider, e, cancellationToken);
        }

        return RunEveryHandler(provider, e, cancellationToken);
    }

    // A row stored before handlers chose durability names none: it runs every handler of its event, as it did then.
    private static async Task RunEveryHandler(IServiceProvider provider, IEvent e, CancellationToken cancellationToken)
    {
        var type = e.GetType();
        if (EventRegistry.FindEventInvoker(type) is { } inMemory)
        {
            await inMemory(provider, e, cancellationToken).ConfigureAwait(false);
        }

        foreach (var durable in EventRegistry.DurableHandlersOf(type))
        {
            await EventRegistry.FindDurableHandler(durable)!(provider, e, cancellationToken).ConfigureAwait(false);
        }
    }

    private void Fail(OutboxMessage message, string error)
    {
        message.Failed(error, Timestamp.At(timeProvider.GetUtcNow() + Backoff.After(message.Attempts, options.RetryDelay, options.MaxRetryDelay)));
        message.Release();
        metrics.Failed(message.Type);
        if (message.Attempts >= options.MaxAttempts)
        {
            metrics.DeadLettered(message.Type);
        }
    }

    /// <summary>
    /// Persists THIS message's outcome before moving on (with None so an event that already published is
    /// still marked during shutdown). Saving per message bounds an at-least-once re-publish to the single
    /// message whose save failed, never the whole batch: one row deleted or edited underneath the drain
    /// would otherwise abort the entire SaveChanges and re-publish every event already delivered from it.
    /// </summary>
    private async Task SaveOutcomeAsync(TContext db, OutboxMessage message)
    {
        try
        {
            await db.SaveChangesAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            // ClaimToken is the concurrency token, so this means our lease expired mid-dispatch and
            // another instance owns the row now. Its outcome wins; discard ours. The event was
            // published twice — at-least-once was always the contract, and the fix for *this* cause is
            // a longer LeaseDuration.
            LeaseLost(logger, ex, message.Id, _instanceId);

            // The context is shared across the batch: a failed entry left attached is retried by the
            // next message's SaveChanges and fails that one too.
            db.Entry(message).State = EntityState.Detached;
        }
    }

    /// <summary>
    /// True when the failure is "the lease columns aren't in the database" — i.e. the package was upgraded
    /// but the migration was never applied.
    /// </summary>
    /// <remarks>
    /// Matched on the message because every provider words it differently and none of them has a shared
    /// error code for "no such column". A false positive costs a wrong-but-adjacent log line; a false
    /// negative is just the generic message, so erring toward matching is safe here.
    /// </remarks>
    private static bool IsMissingColumn(Exception exception, params string[] columns)
    {
        for (var e = exception; e is not null; e = e.InnerException)
        {
            if (e is System.Data.Common.DbException
                && columns.Any(column => e.Message.Contains(column, StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }

        return false;
    }

    // Only pays for the counts while something is collecting the gauges — see OutboxMetrics' remarks.
    private async Task SampleQueueDepthAsync(CancellationToken cancellationToken)
    {
        if (!metrics.WantsQueueDepth)
        {
            return;
        }

        var db = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var dbScope = db.ConfigureAwait(false);

        var pending = await db.Set<OutboxMessage>()
            .CountAsync(m => m.ProcessedAt == null && m.Attempts < options.MaxAttempts, cancellationToken)
            .ConfigureAwait(false);
        var deadLetters = await db.Set<OutboxMessage>()
            .CountAsync(m => m.ProcessedAt == null && m.Attempts >= options.MaxAttempts, cancellationToken)
            .ConfigureAwait(false);

        metrics.ObserveQueueDepth(pending, deadLetters);
    }

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Outbox added lease columns (ClaimToken, ClaimedUntil) that this database does not have. "
            + "Run: rask db add AddOutboxLeases && rask db update. See docs/{Doc}.")]
    private static partial void LeaseColumnsMissing(ILogger logger, Exception exception, string doc);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Outbox added a Handler column (one row per durable handler) that this database does not have. "
            + "Run: rask db add AddOutboxHandler && rask db update. See docs/{Doc}.")]
    private static partial void HandlerColumnMissing(ILogger logger, Exception exception, string doc);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Outbox added a UserId column (the user a durable handler runs for) that this database "
            + "does not have. Run: rask db add AddOutboxUser && rask db update.")]
    private static partial void UserColumnMissing(ILogger logger, Exception exception);

    [LoggerMessage(
        Level = LogLevel.Error,
        Message = "Rask.Outbox added Stream and NextAttemptAt columns (per-aggregate order, retry backoff) that this "
            + "database does not have. Run: rask db add AddOutboxStream && rask db update. See docs/{Doc}.")]
    private static partial void StreamColumnsMissing(ILogger logger, Exception exception, string doc);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "The database has no tables yet, so the outbox waits for its schema before it polls; it starts once the "
                  + "migrations (or the test's own schema) have made them.")]
    private static partial void WaitingForSchema(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox processing cycle failed; retrying on the next poll.")]
    private static partial void CycleFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {Id} has an unregistered type '{Type}'.")]
    private static partial void UnregisteredType(ILogger logger, Guid id, string type);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Outbox message {Id} ({Type}) was interrupted by shutdown after its {Grace} grace period; it "
            + "will be published again on restart, so its handlers must be idempotent.")]
    private static partial void InterruptedByShutdown(ILogger logger, Exception exception, Guid id, string type, TimeSpan grace);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {Id} ({Type}) was refused by its handler, not retried: {Sentence}")]
    private static partial void HandlerRefused(ILogger logger, Exception exception, Guid id, string type, string sentence);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {Id} failed to publish (attempt {Attempts}).")]
    private static partial void PublishFailed(ILogger logger, Exception exception, Guid id, int attempts);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Outbox message {Id} lost its lease mid-dispatch on instance {Instance}; another instance owns it now. "
            + "Increase OutboxOptions.LeaseDuration past the time this handler takes.")]
    private static partial void LeaseLost(ILogger logger, Exception exception, Guid id, Guid instance);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not renew this instance's outbox lease; retrying on the next tick.")]
    private static partial void LeaseRenewalFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not release outbox leases on shutdown; they expire in {Lease}.")]
    private static partial void LeaseReleaseFailed(ILogger logger, Exception exception, TimeSpan lease);

    /// <summary>Cancels the loop and waits for it to end, so nothing of it runs once the host's dispose has returned.</summary>
    /// <returns>The wait.</returns>
    public async ValueTask DisposeAsync()
    {
        await BackgroundServiceEnd.Awaited(this).ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}
