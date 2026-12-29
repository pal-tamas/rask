using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Core;
using Rask.Core.Live;
using Rask.Server.Diagnostics;
using Rask.Server.Files;
using Rask.Server.JSInterop;
using Rask.Server.Transport;

namespace Rask.Server;

/// <summary>
///     Every live session of this host: the component tree, the scope and the pending work behind each open page. It is the
///     memory an app spends per visitor, and this page says how to size it and what to change when one server is not enough.
/// </summary>
/// <remarks>
///     <para><b>Size the limit by your largest page</b></para>
///     <para>
///         What a session costs depends on the page, not on the visitor: a small page is a few kilobytes, a grid of hundreds of
///         rows is thousands of times that. Open your largest page, look at the process's memory, divide what the box can spare by
///         it, and set <c>Rask:Live:MaxSessions</c> to that. Beyond the limit a page is answered <c>503</c> with
///         <c>Retry-After</c>. Zero is no limit, so set one wherever anybody can reach the app. If the largest page is the
///         problem, split it: a grid of 20 rows per page lowers the cost of every visitor. A page that was only fetched holds a
///         session for <c>UnconnectedSessionGracePeriod</c>, so a crawler sweeping a hundred routes holds a hundred.
///         <c>/health</c> goes <c>Degraded</c> at 80% of the limit: move traffic away then
///         (<see href="https://rask.sh/docs/guides/observability/">Observability</see>).
///     </para>
///     <para><b>What a visitor sees</b></para>
///     <list type="table">
///         <listheader><term>Event</term><description>The visitor sees</description></listheader>
///         <item><term>A short network drop</term><description>nothing: the socket reconnects to the same session within
///             <c>SessionGracePeriod</c></description></item>
///         <item><term>A tab out of sight, or gone past the grace period</term><description>nothing until it is shown: the page is
///             rebuilt from the tab's record, at the same route</description></item>
///         <item><term>A deploy or a restart</term><description>the browsers reconnect at once and rebuild</description></item>
///         <item><term>The host at its limit</term><description>a new page gets <c>503</c></description></item>
///         <item><term>The host killed</term><description>what was in flight is lost; pages rebuild if their record is still
///             valid</description></item>
///     </list>
///     <para>
///         The rebuilds need the app's data-protection keys to outlive the host: <c>rask deploy</c> keeps them on its volume.
///         Where you keep them yourself, watch <c>rask.sessions.resume_rejected</c> after a deploy
///         (<see href="https://rask.sh/docs/guides/surviving-a-deploy/">What survives a deploy</see>).
///     </para>
///     <para><b>The wall is the single writer</b></para>
///     <para>
///         An app on SQLite has one writer, and jobs, the outbox, the cache, mail and the log all write to it. A second replica
///         against one file corrupts it, and <c>rask deploy</c> has no replicas option for that reason. In the order that buys
///         most for least effort: shrink the page; take slow work off the request path with
///         <see href="https://rask.sh/docs/guides/jobs/">jobs</see> and <see href="https://rask.sh/docs/guides/outbox/">events</see>;
///         use a bigger box; move to PostgreSQL or SQL Server
///         (<see href="https://rask.sh/docs/guides/sqlite/">SQLite in production</see>); only then, more than one host.
///     </para>
///     <para><b>More than one host</b></para>
///     <para>
///         Use a client-server database behind a load balancer, with one data-protection key ring for all hosts. Four things
///         still need the same visitor on the same host: a file upload, a download (<c>/_rask/download/{token}</c>), the sign-in
///         redeem (<c>/_rask/auth/redeem</c>) and the HTTP fallback of a browser with no WebSocket. A cookie-based affinity in
///         the proxy covers them; Rask sets none. Keep files off local disk (use the database, S3 or Azure). An event reaches only
///         the pages of its own process.
///     </para>
///     <para>
///         <see href="https://rask.sh/docs/guides/jobs/">Jobs</see>, <see href="https://rask.sh/docs/guides/mail/">mail</see> and
///         the outbox lease what they claim, so a job runs on one instance. A processor that dies keeps nothing: its lease,
///         <c>LeaseDuration</c>, runs out and the work is claimable again. A lease does not make a side effect happen once: a
///         handler slower than the lease runs twice. Set <c>LeaseDuration</c> above your slowest handler and make handlers safe to
///         run twice; the warning <c>lost its lease mid-run</c> names the option to raise.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Sizing <c>MaxSessions</c> from the empty page. The first time somebody opens the report with a thousand rows the host
///         is out of memory long before the limit. Size it by the largest page you ship.
///     </para>
/// </remarks>
/// <example>
///     <code lang="json"><![CDATA[
/// { "Rask": { "Live": { "MaxSessions": 800 }, "Jobs": { "LeaseDuration": "00:15:00" } } }
///     ]]></code>
///     <code><![CDATA[
/// using Rask.Server;
///
/// public sealed class SessionsBanner(LiveSessionStore store)
/// {
///     // How many people are looking at the app now, and what the host may hold.
///     public string Text => $"{store.ConnectedCount} connected of at most {store.MaxSessions}";
/// }
///     ]]></code>
/// </example>
/// <page address="scaling" title="Scaling" group="Deploy &amp; operate" order="14" steps="none" search="How many visitors one server holds, and what next" description="Size the session limit by your largest page, know what a visitor sees when a host restarts, and what to change before a second server or a second writer." />
public sealed class LiveSessionStore : IAsyncDisposable
{
    private readonly RaskMetrics? _metrics;
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pendingRemovals = new(StringComparer.Ordinal);
    private readonly IServiceScopeFactory _scopeFactory;
    // How many sessions a whole-store fan-out touches at once. Bounded so a host with thousands of
    // sessions doesn't hand the thread pool thousands of simultaneous socket writes; large enough that a
    // handful of slow clients can't dominate. Both fan-outs are dev-time today, but this is the code the
    // planned Broadcast pillar inherits, where the fan-out is a user-facing feature.
    private const int FanOutConcurrency = 32;

    private readonly ConcurrentDictionary<string, LiveSession> _sessions = new(StringComparer.Ordinal);

    // The removals scheduled and not yet run to their end, awaited by DisposeAsync.
    private readonly OwnedWork _removals = new();
    private readonly CancellationToken _stopping;

    // Atomic count of live + in-flight sessions, used by the hard capacity reservation in
    // TryCreate. Incremented BEFORE the component tree is built and decremented on removal (or
    // on a failed build), so a concurrent GET burst can never exceed MaxSessions.
    private int _liveCount;

    // 1 once DisposeAsync has run. See DisposeAsync for why it must be once-only.
    private int _disposed;

    // Sessions with a socket attached, and handler dispatches queued across all of them. See the
    // properties below for why each is tracked here rather than derived on scrape.
    private int _connectedCount;
    private int _pendingHandlerCount;

    /// <summary>Creates the store. <c>AddRask()</c> registers it; construct one directly only in tests.</summary>
    /// <param name="scopeFactory">Creates the DI scope each session owns.</param>
    /// <param name="lifetime">The host lifetime, so sessions drain on shutdown instead of being cut off.</param>
    /// <param name="metrics">Where session counters are published, when metrics are enabled.</param>
    public LiveSessionStore(
        IServiceScopeFactory scopeFactory,
        IHostApplicationLifetime? lifetime = null,
        RaskMetrics? metrics = null)
    {
        _scopeFactory = scopeFactory;
        _metrics = metrics;
        _stopping = lifetime?.ApplicationStopping ?? CancellationToken.None;
        if (lifetime is not null)
        {
            lifetime.ApplicationStopping.Register(CancelAllPending);
        }

        // Active-session gauge: the collector polls on scrape. Reads LiveCount (reservations +
        // committed) — the same number admission and the health check gate on — so the gauge, the
        // capacity cap, and /health never disagree by the count of mid-build sessions.
        _metrics?.TrackActiveSessions(() => LiveCount);
        _metrics?.TrackConnectedSessions(() => ConnectedCount);
        _metrics?.TrackPendingHandlers(() => PendingHandlerCount);
    }

    /// <summary>
    ///     How many sessions exist right now, connected or awaiting reconnection. Compare with
    ///     <see cref="AtCapacity" /> to tell "busy" from "full".
    /// </summary>
    public int Count => _sessions.Count;

    /// <summary>
    ///     The host's shutdown state, set by <c>AddRask</c> right after construction. Assigned rather than
    ///     injected because this type's constructor is public while <see cref="RaskDrainCoordinator" /> is
    ///     internal — and because leaving it null keeps every directly-constructed test store working
    ///     unchanged (it simply never drains).
    /// </summary>
    internal RaskDrainCoordinator? Drain { get; set; }

    /// <summary>True while the host is shutting down: admission is closed and the drain owns teardown.</summary>
    internal bool IsDraining => Drain?.IsDraining == true;

    /// <summary>
    ///     A point-in-time snapshot of the live sessions. <c>ConcurrentDictionary.Values</c> already
    ///     copies, which is what the broadcast path relies on, so the drain can iterate while the socket
    ///     loops are still removing themselves.
    /// </summary>
    internal ICollection<LiveSession> Snapshot() => _sessions.Values;

    /// <summary>Ids of the live sessions, for a teardown loop that must tolerate concurrent removal.</summary>
    internal ICollection<string> SessionIds() => _sessions.Keys;

    /// <summary>
    ///     Reserved + in-flight + committed session count — the authoritative capacity number that
    ///     <see cref="TryCreate" /> / <see cref="AtCapacity" /> gate on. Differs from
    ///     <see cref="Count" /> (committed sessions only) during the window where a reserved session's
    ///     component tree is still building.
    /// </summary>
    internal int LiveCount => Volatile.Read(ref _liveCount);

    /// <summary>
    ///     Sessions with a socket attached right now — the number of people actually looking at the app.
    /// </summary>
    /// <remarks>
    ///     Distinct from <see cref="LiveCount" />, which also counts sessions minted by a bare <c>GET</c>
    ///     whose WebSocket never arrived and sessions riding out their reconnect grace. Those hold
    ///     capacity, so admission is right to count them — but they are not users, and a host cannot tell
    ///     "filling up with real traffic" from "filling up with probes and dropped connections" if the two
    ///     numbers are the same number.
    /// </remarks>
    public int ConnectedCount => Volatile.Read(ref _connectedCount);

    /// <summary>Action dispatches queued across every session — the backpressure breaker's input.</summary>
    /// <remarks>
    ///     Only the <em>rejections</em> were observable before: you could see the breaker trip and had no
    ///     way to see it coming. A store-level counter rather than a sum over sessions on scrape, because
    ///     scraping is not the moment to walk tens of thousands of them.
    /// </remarks>
    public int PendingHandlerCount => Volatile.Read(ref _pendingHandlerCount);

    internal void SocketAttached() => Interlocked.Increment(ref _connectedCount);

    internal void SocketDetached() => Interlocked.Decrement(ref _connectedCount);

    internal void HandlerQueued() => Interlocked.Increment(ref _pendingHandlerCount);

    internal void HandlerDequeued() => Interlocked.Decrement(ref _pendingHandlerCount);

    /// <summary>The metrics sink threaded into the WS loop for frame/handler instrumentation (may be null).</summary>
    internal RaskMetrics? Metrics => _metrics;

    /// <summary>
    ///     Hard cap on concurrent sessions (<c>0</c> = unlimited). Set from
    ///     <see cref="Rask.Core.Live.RaskLiveOptions.MaxSessions" /> (bound from <c>Rask:Live</c>) when the
    ///     store is first resolved. Enforced
    ///     atomically by <see cref="TryCreate" /> (a reservation taken before the component tree
    ///     is built), so a concurrent GET burst cannot exceed it. Tests set it directly on the
    ///     resolved singleton.
    /// </summary>
    public int MaxSessions { get; set; }

    /// <summary>
    ///     The wire-payload shape (<see cref="LiveDiffMode" />) every session this store mints is
    ///     built with. Seeded once from <see cref="Rask.Core.Live.RaskLiveOptions.DiffMode" /> at
    ///     registration and handed to each <see cref="LiveSession" /> at construction — a per-host
    ///     value, not a process-global static, so concurrent hosts and parallel tests each render in
    ///     their own mode. Defaults to <see cref="LiveDiffMode.Auto" /> (diff codec on).
    /// </summary>
    public LiveDiffMode DiffMode { get; init; } = LiveDiffMode.Auto;

    /// <summary>
    ///     True when a new session would exceed <see cref="MaxSessions" />. A fast advisory
    ///     pre-check; the authoritative gate is <see cref="TryCreate" />'s atomic reservation.
    /// </summary>
    internal bool AtCapacity => MaxSessions > 0 && Volatile.Read(ref _liveCount) >= MaxSessions;

    /// <summary>
    ///     Tears down every session and its DI scope. Runs once — repeat calls are no-ops — so a host
    ///     shutting down cannot dispose the same session twice.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        // Runs once. The store is a DI singleton, so the container disposes it — and a host or a test that
        // disposes it too would otherwise reach a Cancel() on an already-disposed token source. Salvaged
        // from #572, which found it; the rest of that PR is superseded by this drain.
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        CancelAllPending();

        // Cancelled, the removals still waiting end at once; one already removing finishes before the store goes.
        await _removals.Ended().ConfigureAwait(false);
        foreach (var key in _sessions.Keys.ToArray())
        {
            if (Detach(key, SessionRemoval.Shutdown, TimeSpan.Zero) is { } session)
            {
                await session.DisposeAsync().ConfigureAwait(false);
            }
        }
    }

    // The single removal point all three paths (Remove / RemoveAsync / DisposeAsync) funnel through:
    // atomically take the session out of the map, drop the live-count reservation, and record the
    // eviction metric exactly once. Returns the detached session for the caller to dispose (sync or
    // async), or null if another thread already removed it.
    private LiveSession? Detach(string id, SessionRemoval why, TimeSpan limit)
    {
        if (_sessions.TryRemove(id, out var session))
        {
            Interlocked.Decrement(ref _liveCount);
            _metrics?.SessionEvicted();
            if (why == SessionRemoval.Hibernated)
            {
                _metrics?.SessionHibernated(session.Hibernation.Trigger);
            }

            RecentRemovals.Add(id, why, limit, Clock.GetTimestamp());
            Lifecycle.Removed(session, why, limit, _sessions.Count);
            return session;
        }

        return null;
    }

    private void CancelAllPending()
    {
        foreach (var key in _pendingRemovals.Keys.ToArray())
        {
            if (_pendingRemovals.TryRemove(key, out var cts))
            {
                cts.Cancel();
                cts.Dispose();
            }
        }
    }

    /// <summary>
    ///     Creates a session unconditionally (no capacity check). Used internally and by tests.
    ///     The GET endpoint uses <see cref="TryCreate" /> so the cap is enforced.
    /// </summary>
    internal LiveSession Create(Func<IServiceProvider, Component> factory)
    {
        Interlocked.Increment(ref _liveCount);
        try
        {
            var session = CreateDetached(factory);
            Publish(session);
            return session;
        }
        catch
        {
            Interlocked.Decrement(ref _liveCount);
            throw;
        }
    }

    /// <summary>
    ///     Atomically reserves a capacity slot, then creates the session. Returns <c>null</c>
    ///     (reserving nothing) when the session would exceed <see cref="MaxSessions" /> — the
    ///     reservation is taken BEFORE the component tree is built, so a burst of concurrent GETs
    ///     can never push past the cap (the old check-then-create gate could admit a handful).
    /// </summary>
    internal LiveSession? TryCreate(Func<IServiceProvider, Component> factory)
    {
        // Reserve first, build second. Composing this the other way round — build the tree, then
        // ask for a slot — would read more naturally and would silently drop the property the
        // paragraph above promises, because the tree is the expensive part a flood is trying to
        // make us allocate.
        if (!TryReserve())
        {
            return null;
        }

        try
        {
            var session = CreateDetached(factory);
            Publish(session);
            return session;
        }
        catch
        {
            Interlocked.Decrement(ref _liveCount);
            throw;
        }
    }

    /// <summary>
    ///     Builds a session — DI scope, session id, component tree — WITHOUT reserving a capacity
    ///     slot or publishing it into the store. <see cref="Create" /> and <see cref="TryCreate" />
    ///     publish what this builds; dropping the reference leaks the DI scope.
    /// </summary>
    private LiveSession CreateDetached(Func<IServiceProvider, Component> factory)
    {
        var scope = _scopeFactory.CreateScope();
        // Cryptographically-random id: it is the bearer secret for the WS / upload / download
        // endpoints (see SecureToken), so it must not be a v4 GUID.
        var sessionId = SecureToken.Create();
        if (scope.ServiceProvider.GetService<RaskSessionContext>() is { } sessionCtx)
        {
            sessionCtx.Id = sessionId;
        }

        Component view;
        try
        {
            view = factory(scope.ServiceProvider);
        }
        catch
        {
            scope.Dispose();
            throw;
        }

        var session = new LiveSession(sessionId, view, scope, DiffMode, _metrics);
        // Bind the per-scope LiveSessionAccessor so RaskJSRuntime (resolved from the same
        // scope) can find this session when components inject IJSRuntime.
        if (scope.ServiceProvider.GetService<LiveSessionAccessor>() is { } accessor)
        {
            accessor.Session = session;
        }

        return session;
    }

    /// <summary>
    ///     Takes a capacity slot for a data channel (<c>DataMode.DataChannel</c>): it counts against
    ///     <see cref="MaxSessions" /> as a live session does, and is refused the same way — at capacity, or while the
    ///     host drains. Handed back with <see cref="ReleaseSlot" />.
    /// </summary>
    internal bool TryReserveSlot() => TryReserve();

    /// <summary>Hands back a data channel's slot when the channel goes, counted as a session's eviction is.</summary>
    internal void ReleaseSlot()
    {
        Interlocked.Decrement(ref _liveCount);
        _metrics?.SessionEvicted();
    }

    // The draining refusal and the atomic cap reservation.
    private bool TryReserve()
    {
        // Refuse before reserving anything: a session minted during the drain is one the drain has
        // already snapshotted past, so it would be built (component tree + DI scope) only to be torn
        // down moments later — and the client would be handed a page whose session is already dead.
        if (IsDraining)
        {
            _metrics?.SessionRejected();
            return false;
        }

        var reserved = Interlocked.Increment(ref _liveCount);
        if (MaxSessions > 0 && reserved > MaxSessions)
        {
            Interlocked.Decrement(ref _liveCount);
            _metrics?.SessionRejected();
            // A flood at capacity is refused every time; its line is written a handful of times a window.
            if (RefusedSessionLines.Admit())
            {
                Lifecycle.RefusedAtCapacity(MaxSessions);
            }

            return false;
        }

        return true;
    }

    // Publish into the map and record the creation. Split from the reservation so a session built
    // detached can be admitted later without re-running the cap logic.
    private void Publish(LiveSession session)
    {
        session.CreatedAt = Clock.GetTimestamp();
        _sessions[session.Id] = session;
        _metrics?.SessionCreated();
        Lifecycle.Created(session, _sessions.Count, MaxSessions);
    }

    internal LiveSession? Get(string id)
    {
        CancelPendingRemoval(id);
        return _sessions.TryGetValue(id, out var session) ? session : null;
    }

    /// <summary>Looks a session up WITHOUT cancelling its pending removal, unlike <see cref="Get" />.</summary>
    /// <remarks>
    ///     For a caller that still has to decide whether the lookup is allowed to keep the session alive: a
    ///     hello refused by the ownership check must leave an abandoned session on its removal clock.
    /// </remarks>
    internal LiveSession? Peek(string id) => _sessions.TryGetValue(id, out var session) ? session : null;

    /// <summary>Whether the session is on its removal clock: detached, and gone when its grace period ends.</summary>
    internal bool HasPendingRemoval(string id) => _pendingRemovals.ContainsKey(id);

    internal void Remove(string id, SessionRemoval why = SessionRemoval.Ended)
    {
        CancelPendingRemoval(id);
        Detach(id, why, TimeSpan.Zero)?.Dispose();
    }

    internal Task RemoveAsync(string id, SessionRemoval why = SessionRemoval.Ended) => RemoveAsync(id, why, TimeSpan.Zero);

    private async Task RemoveAsync(string id, SessionRemoval why, TimeSpan limit)
    {
        CancelPendingRemoval(id);
        if (Detach(id, why, limit) is { } session)
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>The clock a removal's grace period is counted on. A test stops it.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    /// <summary>How many refused attaches this host still writes to the log in the current window.</summary>
    internal RefusedAttachLines RefusedAttachLines => _refusedAttachLines ??= new RefusedAttachLines(() => Clock);

    private RefusedAttachLines? _refusedAttachLines;

    // The same allowance for the capacity refusal's line, which a flood can ask for as often as the refused attach's.
    private RefusedAttachLines RefusedSessionLines => field ??= new RefusedAttachLines(() => Clock);

    /// <summary>
    ///     Where the session lifecycle is logged (<c>Rask.Live</c>): set by <c>AddRask()</c>; a store built directly
    ///     writes nothing.
    /// </summary>
    internal SessionLifecycleLog Lifecycle { get; set; } = SessionLifecycleLog.None;

    /// <summary>The sessions this host removed lately, so a tab that comes back to one can be told why it is gone.</summary>
    internal RecentRemovals RecentRemovals { get; } = new();

    private long _connections;

    /// <summary>Numbers a connection that has just opened and logs it, so its attach and close lines can be paired.</summary>
    internal ConnectionRecord OpenConnection(string transport)
    {
        var connection = new ConnectionRecord(Interlocked.Increment(ref _connections), transport, Clock.GetTimestamp());
        Lifecycle.Opened(connection);
        return connection;
    }

    /// <summary>
    ///     A connection that was the session's has gone: uncounts it, starts the session's removal clock — at once for a
    ///     tab that left — and logs why it went.
    /// </summary>
    internal void Disconnected(LiveSession session, ILiveTransport transport, TimeSpan grace)
    {
        session.DetachedAt = Clock.GetTimestamp();
        SocketDetached();
        Lifecycle.Detached(transport.Record, session, grace);
        if (session.Leaving)
        {
            ScheduleRemoval(session.Id, TimeSpan.Zero, SessionRemoval.Left);
            return;
        }

        // The tab is out of sight and holds the page's record: the memory goes now, and the page comes back from the
        // record when the tab is looked at again (SessionHibernation).
        if (session.Hibernation.Agreed)
        {
            ScheduleRemoval(session.Id, TimeSpan.Zero, SessionRemoval.Hibernated);
            return;
        }

        ScheduleRemoval(session.Id, grace, SessionRemoval.Detached);
    }

    internal void ScheduleRemoval(string id, TimeSpan delay, SessionRemoval why = SessionRemoval.Detached)
    {
        // Draining: the drain owns teardown and disposes every session awaited, inside the shutdown
        // window. Doing anything here would be worse than nothing — this used to fire off an unawaited
        // RemoveAsync, so a component's async unmount raced process exit with nobody observing it.
        if (IsDraining)
        {
            return;
        }

        if (_stopping.IsCancellationRequested)
        {
            _removals.Track(RemoveAsync(id, SessionRemoval.Shutdown));
            return;
        }

        if (!_sessions.ContainsKey(id))
        {
            return;
        }

        // The token is read BEFORE the CTS is published, the one moment it is provably not disposed. Once
        // InstallPendingRemoval has made it reachable, a hello (Get -> CancelPendingRemoval) or a newer schedule may
        // cancel and dispose it at any instant — even inside InstallPendingRemoval, from a callback of the removal it
        // retires — and the getter then throws ObjectDisposedException out of here, after the page was written,
        // which cut its chunked response. A token read from a CTS disposed later still works: it is cancelled, and
        // RemoveAfterAsync returns at once.
        var cts = CancellationTokenSource.CreateLinkedTokenSource(_stopping);
        var token = cts.Token;
        InstallPendingRemoval(id, cts);
        _removals.Track(Task.Run(() => RemoveAfterAsync(id, cts, delay, why, token), CancellationToken.None));
    }

    // Install the new CTS, retiring any prior pending removal for this id. A CTS must
    // never be cancelled/disposed while it is still reachable through _pendingRemovals:
    // a concurrent CancelPendingRemoval / CancelAllPending could TryRemove the same
    // instance and race us into a double-dispose (ObjectDisposedException out of Cancel).
    // So swap atomically and retire the prior CTS only after our CAS has made it
    // unreachable — never from inside an AddOrUpdate factory, whose side effects mutate a
    // value other threads can still observe in the dictionary. The thread whose
    // TryUpdate/TryRemove wins is the single owner responsible for disposing that value.
    private void InstallPendingRemoval(string id, CancellationTokenSource cts)
    {
        while (true)
        {
            if (_pendingRemovals.TryGetValue(id, out var existing))
            {
                if (_pendingRemovals.TryUpdate(id, cts, existing))
                {
                    existing.Cancel();
                    existing.Dispose();
                    break;
                }
            }
            else if (_pendingRemovals.TryAdd(id, cts))
            {
                break;
            }
        }
    }

    private async Task RemoveAfterAsync(
        string id, CancellationTokenSource cts, TimeSpan delay, SessionRemoval why, CancellationToken token)
    {
        try
        {
            await Task.Delay(delay, Clock, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (ObjectDisposedException)
        {
            // The CTS was retired (a newer ScheduleRemoval) or cancelled and disposed
            // concurrently. Either way this removal is obsolete — the owning thread handles it.
            return;
        }

        var entry = new KeyValuePair<string, CancellationTokenSource>(id, cts);
        if (!((ICollection<KeyValuePair<string, CancellationTokenSource>>)_pendingRemovals).Remove(entry))
        {
            return;
        }

        cts.Dispose();

        // A connection attached after this removal was armed. The attach cancels pending removal once it has
        // published its transport, but a stale connection's cleanup can arm one in between (#1076's race,
        // one step later) — and removing a session under a connected tab is the one outcome that must not
        // happen. Its own disconnect will arm a fresh removal.
        if (_sessions.TryGetValue(id, out var live))
        {
            if (live.HasOpenTransport)
            {
                return;
            }

            // A tab that left still has what it sent run to the end — a command mid-write keeps the services it began
            // with, as a request the visitor walked away from finishes on its server — and only then goes. A shutdown
            // ends the wait: the drain owns that teardown.
            await live.CommandsSending.WaitAsync(_stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (live.HasOpenTransport)
            {
                return;
            }
        }

        await RemoveAsync(id, why, delay).ConfigureAwait(false);
    }

    /// <summary>The removals scheduled and not yet run to their end: none once <see cref="DisposeAsync" /> has returned.</summary>
    internal int RemovalsRunning => _removals.Count;

    internal void CancelPendingRemoval(string id)
    {
        if (_pendingRemovals.TryRemove(id, out var cts))
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    /// <summary>
    ///     Re-render every live session from scratch. Used by <see cref="ScopedAssetRepaint" /> when a scoped asset a
    ///     page may be showing is replaced.
    ///     <para>
    ///         Marks each tree dirty before requesting the render: <c>Redraw</c> alone
    ///         only dirties the root, so a cached child subtree replays its previous frame and an edit
    ///         inside it never appears. A module initializer's FIRST registration never gets here — an
    ///         assembly loaded lazily mid-run registers assets no page can be showing yet — so in production
    ///         only an explicit re-registration or removal repaints.
    ///     </para>
    ///     <para>Best-effort: a session whose tree walk or render faults is skipped, not propagated.</para>
    /// </summary>
    public async Task RerenderAll()
    {
        if (_sessions.IsEmpty)
        {
            return;
        }

        // Bounded-concurrent for the same reason as Broadcast: sequentially, one session stuck on a
        // send holds up every session behind it. Rendering distinct sessions on distinct threads is not a
        // new property — independent handler dispatches already do it — because each session serialises
        // itself on its own render lock and the render walk's ambient scopes are thread-static.
        await Parallel.ForEachAsync(
            _sessions.Values,
            new ParallelOptions { MaxDegreeOfParallelism = FanOutConcurrency },
            async (session, _) =>
            {
                try
                {
                    Component.MarkSubtreeDirtyInternal(session.View);
                    await session.View.Redraw().ConfigureAwait(false);
                }
                catch
                {
                    // One bad tree must not stop the rest — matches RerenderAllForHotReloadAsync.
                }
            }).ConfigureAwait(false);
    }

    /// <summary>
    ///     Pushes a pre-encoded control frame to every connected session. Used for the dev-only
    ///     "hot reload applied" signal; the payload rides the existing socket through
    ///     <see cref="LiveSession.SendOutOfBandAsync" />, which takes the render lock so it cannot
    ///     interleave with an in-flight frame. Detached sessions are skipped.
    /// </summary>
    public async Task Broadcast(ReadOnlyMemory<byte> payload)
    {
        if (_sessions.IsEmpty)
        {
            return;
        }

        // Concurrently, with a bounded degree. Sequentially, the cost of a broadcast is the SUM of every
        // session's send rather than the slowest one — and each of those sends waits on that session's
        // render lock behind whatever frame is already in flight. One session on a stalled link would
        // hold up delivery to everyone behind it in the dictionary's enumeration order. The bound keeps a
        // large fan-out from saturating the pool; a session whose send faults is skipped, not propagated.
        await Parallel.ForEachAsync(
            _sessions.Values,
            new ParallelOptions { MaxDegreeOfParallelism = FanOutConcurrency },
            async (session, _) =>
            {
                try
                {
                    await session.SendOutOfBandAsync(payload).ConfigureAwait(false);
                }
                catch
                {
                    // A closed/faulted socket must not stop the broadcast.
                }
            }).ConfigureAwait(false);
    }
}
