using System.Globalization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Shutdown;
using Rask.Server.Diagnostics;

namespace Rask.Server;

/// <summary>
///     Drains the live sessions on a graceful shutdown: announce, let in-flight handlers finish, close
///     each socket with a real handshake, dispose awaited. Registered by <c>AddRask</c>; there is nothing
///     to opt into.
///     <para>
///         <b>Why the work is split across two moments.</b> Hosted services stop in reverse registration
///         order, and <c>AddRask</c> is typically the first line of <c>Program.cs</c> — so this service's
///         <see cref="StopAsync" /> runs <em>after</em> every battery registered below it, and a
///         Litestream flush can have spent most of <c>HostOptions.ShutdownTimeout</c> before we are even
///         entered. Anything that must happen at t=0 therefore happens in the synchronous
///         <c>ApplicationStopping</c> callback registered by <see cref="StartAsync" />: closing admission,
///         flipping readiness, arming the backstop, and starting the announcement. Only the parts that
///         must be <em>awaited</em> wait for <see cref="StopAsync" />, which the host does block on.
///     </para>
///     <para>
///         <b>An <c>[Uninterruptible]</c> call holds it all.</b> While one runs, nothing is let go: the drain's deadline is
///         armed only once the calls have ended, so the session running one keeps its socket token, its scope and its
///         services; and <see cref="StopAsync" /> waits for them first — and again, for a call begun while the drain
///         ran — within the host's own budget (<c>HostOptions.ShutdownTimeout</c>), whatever reached the method: a
///         click, a request, a job.
///     </para>
/// </summary>
internal sealed class RaskDrainService : IHostedService, IDisposable, IAsyncDisposable
{
    // Ceiling on the post-deadline teardown pass. Disposal is local work (unmount hooks, DI scope
    // disposal) with every socket already aborted, so this is a wedge-guard, not a budget.
    private static readonly TimeSpan TeardownTimeout = TimeSpan.FromSeconds(2);

    private readonly RaskDrainCoordinator _coordinator;
    private readonly IHostApplicationLifetime? _lifetime;
    private readonly RaskServerLimits _limits;
    private readonly RaskMetrics? _metrics;
    private readonly LiveSessionStore _store;
    private readonly UninterruptibleCallsWait _calls;
    private readonly TimeSpan _shutdownBudget;
    private readonly DataMode.DataChannel? _channel;

    private Task _announce = Task.CompletedTask;

    // The backstop BeginDrain armed, awaited by DisposeAsync: it never trips a deadline after the host has gone.
    private Task _backstop = Task.CompletedTask;
    private CancellationTokenRegistration _stoppingRegistration;

    public RaskDrainService(
        LiveSessionStore store,
        RaskDrainCoordinator coordinator,
        RaskServerLimits limits,
        IHostApplicationLifetime? lifetime = null,
        RaskMetrics? metrics = null,
        UninterruptibleCalls? calls = null,
        IOptions<HostOptions>? host = null,
        DataMode.DataChannel? channel = null)
    {
        _channel = channel;
        _store = store;
        _coordinator = coordinator;
        _limits = limits;
        _lifetime = lifetime;
        _metrics = metrics;
        _calls = new UninterruptibleCallsWait(calls ?? UninterruptibleCalls.Process);
        _shutdownBudget = host?.Value.ShutdownTimeout ?? Timeout.InfiniteTimeSpan;
    }

    /// <summary>The backstop the drain armed: ended once <see cref="DisposeAsync" /> has returned.</summary>
    internal Task Backstop => _backstop;

    public void Dispose() => _stoppingRegistration.Dispose();

    /// <summary>
    ///     Ends what the drain started and waits for it: the backstop (the deadline is tripped, if no stop tripped it) and
    ///     the announcement — so neither runs once the host's dispose has returned.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        await _stoppingRegistration.DisposeAsync().ConfigureAwait(false);
        _coordinator.TripDeadline();
        await SwallowAsync(_backstop).ConfigureAwait(false);
        await SwallowAsync(_announce).ConfigureAwait(false);
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_lifetime is not null)
        {
            _stoppingRegistration = _lifetime.ApplicationStopping.Register(BeginDrain);
        }

        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // StopAsync can be reached without ApplicationStopping having fired (a host stopped directly, or
        // a test that calls StopAsync on the app). Begin here too so the drain is never skipped.
        BeginDrain();

        // Nothing is let go while an [Uninterruptible] call runs — not with the drain off either.
        await _calls.Saying(cancellationToken).ConfigureAwait(false);

        if (_limits.ShutdownDrainTimeout <= TimeSpan.Zero)
        {
            return;
        }

        // The one deadline BeginDrain armed at ApplicationStopping, not a fresh budget from here: a second
        // timer started later let these steps wait on sockets the backstop had already aborted (#1138), and
        // stretched a late-running StopAsync to twice the budget.
        await StepsAsync(_coordinator.HardStopping).ConfigureAwait(false);

        // A call begun while the drain ran — from a request, a job, a click just before the socket closed — still runs.
        await _calls.Saying(cancellationToken).ConfigureAwait(false);

        var abandoned = _coordinator.ActiveSockets;

        // Trip the deadline BEFORE the dispose loop, not after. A session whose handler still holds the
        // render lock would otherwise block DisposeAsync indefinitely; aborting the socket makes its
        // in-flight send fail, the render unwinds, and the lock is released.
        _coordinator.TripDeadline();
        await DisposeSessionsAsync().ConfigureAwait(false);
        _channel?.RemoveAll();

        if (abandoned > 0)
        {
            _metrics?.SessionsAbandonedAtDrain(abandoned);
            RaskDiagnostics.Report(
                RaskLogLevel.Warning, "Rask.Live",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Rask: {abandoned} live session(s) were still connected when the {_limits.ShutdownDrainTimeout.TotalSeconds:0.##}s drain budget ran out; their sockets were aborted. Raise RaskServerOptions.ShutdownDrainTimeout, or HostOptions.ShutdownTimeout if it is the tighter of the two."));
        }
    }

    // The drain's steps, each bounded by the one deadline: the announcement, the handlers, the data channels, the sockets.
    private async Task StepsAsync(CancellationToken token)
    {
        try
        {
            // Bounded by the drain budget like every other step. Un-bounded, a client that has stopped
            // reading TCP holds the announcement for the whole per-send SendTimeout (30s by default) —
            // longer than the drain budget, longer than HostOptions.ShutdownTimeout, and long enough for
            // `rask deploy`'s SIGKILL to land in the middle of a SQLite checkpoint. Anyone who misses
            // their frame simply reconnects the old way, which is a far cheaper loss.
            await SwallowAsync(_announce.WaitAsync(token)).ConfigureAwait(false);
            await SettleHandlersAsync(token).ConfigureAwait(false);
            await CloseDataChannelsAsync(token).ConfigureAwait(false);
            await CloseSocketsAsync(token).ConfigureAwait(false);
            await SwallowAsync(_coordinator.WhenSocketsDrained().WaitAsync(token)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Budget spent. Fall through: the abandoned count is reported below and the deadline is
            // tripped either way, so a wedged handler costs the budget rather than the shutdown.
        }

        // Off whoever woke the steps above. When the budget runs out, the backstop's own TripDeadline runs these
        // continuations inside its Cancel: the rest of the stop, the host's stop after it and a dispose the caller
        // makes next would all run on the backstop's stack, and DisposeAsync, which waits for the backstop, would
        // wait for itself.
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
    }

    // Every per-session await goes through this. One session whose socket already faulted, whose handler
    // threw, or whose wait outran the budget must not stop the drain — the other sessions still need it.
    // Cancellation is an expected outcome here, not an error, so it is swallowed too; the budget is
    // enforced by the loops that own a token, and by the deadline the coordinator armed at t=0.
    private static async Task SwallowAsync(Task task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
#pragma warning disable CA1031 // Deliberate: see above.
        catch
#pragma warning restore CA1031
        {
            // Deliberate: see above.
        }
    }

    private void BeginDrain()
    {
        if (_coordinator.IsDraining)
        {
            return;
        }

        _coordinator.BeginDrain();

        if (_limits.ShutdownDrainTimeout <= TimeSpan.Zero)
        {
            // Drain disabled: restore the historical behaviour of aborting immediately.
            _coordinator.TripDeadline();
            return;
        }

        // The backstop is armed here rather than in StopAsync so it holds even if StopAsync never runs,
        // or runs so late that the budget is already gone — once no [Uninterruptible] call runs.
        _backstop = Task.Run(() => TripDeadlineWhenDueAsync(_limits.ShutdownDrainTimeout), CancellationToken.None);

        var sessions = _store.Count;
        if (sessions > 0)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Information, "Rask.Live",
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"Rask: draining {sessions} live session(s) with a {_limits.ShutdownDrainTimeout.TotalSeconds:0.##}s budget."));
        }

        _announce = Task.Run(AnnounceAsync, CancellationToken.None);
    }

    /// <summary>
    ///     Trips the drain's deadline <paramref name="drain" /> after no <c>[Uninterruptible]</c> call runs — and no sooner
    ///     than a call begun meanwhile has ended. The calls hold it at most the host's budget less the drain's, so the
    ///     drain still fits in <c>HostOptions.ShutdownTimeout</c>; with none running it trips <paramref name="drain" />
    ///     after the stop began, as before.
    /// </summary>
    private async Task TripDeadlineWhenDueAsync(TimeSpan drain)
    {
        using var held = new CancellationTokenSource(HeldAtMost(drain));
        await _calls.Quietly(held.Token).ConfigureAwait(false);

        // Over at once when the stop has tripped the deadline itself: nothing is left to back up.
        await Task.Delay(drain, _coordinator.HardStopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (_coordinator.HardStopping.IsCancellationRequested)
        {
            return;
        }

        await _calls.Quietly(held.Token).ConfigureAwait(false);
        _coordinator.TripDeadline();
    }

    // The host's budget less the drain's; no bound for a host that set none, or one no timer can hold.
    private TimeSpan HeldAtMost(TimeSpan drain)
    {
        if (_shutdownBudget < TimeSpan.Zero || _shutdownBudget.TotalMilliseconds >= int.MaxValue)
        {
            return Timeout.InfiniteTimeSpan;
        }

        return _shutdownBudget > drain ? _shutdownBudget - drain : TimeSpan.Zero;
    }

    /// <summary>
    ///     Tells every connected browser the server is going away, so the client shows "Updating…" and
    ///     comes back where it was instead of reading the replacement process's <c>session/unknown</c>
    ///     reply as an idle timeout.
    ///     <para>
    ///         Goes through <c>LiveSessionStore.Broadcast</c>, which fans out concurrently with a
    ///         bounded degree and skips a session whose send faults. Sends to <em>different</em> sessions
    ///         are safe in parallel — each owns its own lock and socket — but the bound matters most
    ///         precisely here: a host shutting down under load has a busy thread pool, and an unbounded
    ///         fan-out across thousands of sessions is the wrong thing to add to it.
    ///     </para>
    /// </summary>
    private Task AnnounceAsync() => _store.Broadcast(LivePayload.ServerShutdownFrame);

    /// <summary>
    ///     Waits for in-flight handler dispatches to finish. This is the part that only became meaningful
    ///     once the socket token stopped deriving from <c>ApplicationStopping</c>: the chain now runs on a
    ///     live token instead of unwinding on a cancelled one, so awaiting it actually lets a click that
    ///     is mid-<c>SaveChangesAsync</c> complete.
    /// </summary>
    private async Task SettleHandlersAsync(CancellationToken token)
    {
        foreach (var session in _store.Snapshot())
        {
            // Poll the count before awaiting the tail: reading LastHandlerTask once can be stale, because
            // the receive loop may chain another dispatch onto it immediately after the read.
            while (session.PendingHandlers > 0)
            {
                await Task.Delay(15, token).ConfigureAwait(false);
            }

            await SwallowAsync(session.LastHandlerTask.WaitAsync(token)).ConfigureAwait(false);

            // The published events its pages handle, queued apart from the reader's events.
            await SwallowAsync(session.LiveEventsDelivered.WaitAsync(token)).ConfigureAwait(false);
        }
    }

    // A data channel's calls finish too (a write mid-save completes), then its connection goes as the live sockets
    // do: going away, so the page reconnects to whichever host comes next and sends again.
    private async Task CloseDataChannelsAsync(CancellationToken token)
    {
        if (_channel is null)
        {
            return;
        }

        await SwallowAsync(_channel.SettleAsync(token)).ConfigureAwait(false);
        await SwallowAsync(_channel.CloseAllAsync(token)).ConfigureAwait(false);
    }

    private Task CloseSocketsAsync(CancellationToken token) =>
        Task.WhenAll(_store.Snapshot().Select(s => SwallowAsync(s.CloseForShutdownAsync(token))));

    private async Task DisposeSessionsAsync()
    {
        // Bounded even though Detach removes before disposing (so Count strictly decreases): a component
        // whose unmount hangs would otherwise wedge shutdown here forever. The deadline was tripped just
        // above, so anything blocked on a render lock has already been unblocked.
        using var teardown = new CancellationTokenSource(TeardownTimeout);

        // A loop rather than one pass: TryCreate can have admitted a session microseconds before the
        // draining flag flipped, and that one is not in the snapshot the drain started from.
        while (_store.Count > 0 && !teardown.IsCancellationRequested)
        {
            foreach (var id in _store.SessionIds())
            {
                await SwallowAsync(_store.RemoveAsync(id, SessionRemoval.Shutdown).WaitAsync(teardown.Token)).ConfigureAwait(false);
            }
        }
    }
}
