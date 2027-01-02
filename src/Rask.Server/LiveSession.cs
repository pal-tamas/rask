using System.Buffers;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Diagnostics;
using Rask.Core.Diagnostics.DevTools;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Server.Authentication;
using Rask.Server.Diagnostics;
using Rask.Server.Files;
using Rask.Server.JSInterop;
using Rask.Server.Forms;
using Rask.Server.Transport;

namespace Rask.Server;

// Render/diff/payload pipeline + the IJSRuntime queue live in LiveSessionBase (Core), shared with
// the WASM host. LiveSession adds the WebSocket transport: the socket lifecycle, reconnect/force-
// resend, the dispatch lock, out-of-band sends, and the zero-copy double-buffered send dedup.
internal sealed partial class LiveSession : LiveSessionBase, IAsyncDisposable
{
    // Serialises individual RenderAndSendAsync calls within one handler dispatch. The dispatcher's
    // outer Lock pins single-handler-at-a-time; this inner gate keeps the mid-await render (on the
    // handler thread) from racing the HandlerSyncContext.RunWithRendersAsync renders (fired on
    // thread-pool workers from a user `await Task.Yield()` posting back through the captured
    // sync context). Two concurrent View.RenderAsLiveRoot walks on different threads otherwise
    // mutate the same Component state — _children, _stateDirty, _cachedRenderResult — and one
    // wins, dropping the other's payload, or both send on the same transport at once.
    private readonly SemaphoreSlim _renderLock = new(1, 1);

    // Set by AttachSocket on a reconnect to force the next render to bypass the HTML/buffer
    // dedup and re-emit even when the rendered bytes match the prior socket's last frame.
    // The dedup baselines (_lastSentBuffer/_lastSentHtml) are owned by the RenderAndSendAsync
    // critical section, which can run on a background thread (a StateHasChanged from an async
    // lifecycle continuation). Resetting them directly from AttachSocket would race that send,
    // so the reset is deferred into the render lock: RenderAndSendAsync reads-and-clears this
    // flag under _renderLock. Volatile so the cross-thread write is visible without the lock.
    private volatile bool _forceResend;

    // True after the first socket has ever attached to this session. Lets AttachSocket
    // distinguish the GET→hello first attach (where the browser's HTML is guaranteed to
    // match the session's state because the browser literally just rendered the GET
    // response) from a subsequent reconnect (where the browser may have missed the prior
    // socket's last frame due to a partial send, a tab background, or any other transport
    // gap we can't observe from this side). First-attach skips the redundant render, and a
    // reconnect always renders.
    private bool _hasAttachedBefore;

    // Set true whenever a render request lands with no live socket — async lifecycle
    // continuations from Mount / OnRendered that resolve during the HTTP-GET-
    // to-WS-hello handoff window, or while a session is between sockets across a
    // reconnect. AttachSocket reads it from the hello handler to decide whether a
    // catch-up render is actually needed: when nothing was dropped, the HTML the browser
    // already has from the GET response (or the prior socket) still matches the session
    // state and the hello-time render is redundant. Skipping the redundant render is
    // what aligns Server's initial-mount OnRendered count with WASM's.
    // Volatile: written lock-free by AttachSocket (WS-accept thread) and RequestRenderInternalAsync
    // (handler-dispatch thread), read lock-free by FlushPendingRenderAsync at hello time. Pairs with
    // the already-volatile _forceResend in the same reconnect handoff — both must be reliably visible
    // across threads or a dropped render goes unrecovered.
    private volatile bool _renderRequestedWhileDetached;

    // The same request, as the initial GET's waves see it: cleared when a wave starts, so what is left after
    // one is a render asked for while it ran.
    private volatile bool _renderRequestedInWave;

    // The connection this session writes its frames to: a WebSocket today, and whatever else a client
    // negotiated tomorrow. Published with Volatile.Write so AttachTransport's "publish the transport last"
    // carries release semantics — the preceding _renderRequestedWhileDetached / _forceResend writes are
    // visible before the new connection is, and a reader's acquiring read sees them in lockstep. Without
    // that, the store-store order holds on x86 (TSO) but not on weaker models (ARM64), where a concurrent
    // render could observe the fresh connection yet miss the resend flags and drop the catch-up frame.
    //
    // Written only under _socketGate, read lock-free through Volatile.Read — the same fence a volatile
    // modifier gives, kept explicit so every read site says so.
    private ILiveTransport? _transport;
    private CancellationToken _socketCt;
    private CancellationTokenSource? _sendCts;
    private CancellationToken _sendCtsSocket;

    // Serialises AttachTransport against DetachTransport, so a detach can compare the connection and clear
    // the pair (_transport, _socketCt) as one step. Readers stay lock-free, as above. Without it a
    // reconnect's attach could land between an old connection's compare and its clear, and _socketCt would
    // end up defaulted under the new one (#1076).
    private readonly Lock _socketGate = new();

    // Set once disposal begins. Read by RequestRenderInternalAsync so a StateHasChanged fired
    // from a component's Unmount/Dispose callback can't re-enter the render path and deadlock on
    // the _renderLock that DisposeAsync/Dispose hold while tearing the tree down. Volatile because
    // disposal (store/host thread) and the render request (async lifecycle continuation on a
    // thread-pool worker) run on different threads. Mirrors the detached-socket early-return.
    private volatile bool _disposed;

    // How long one outbound frame may take before we give up on the client. Read from the per-host limits
    // when the host has them (a bare test store built straight from a ServiceCollection does not), so the
    // value is fixed for the session's lifetime rather than resolved on every send.
    private readonly TimeSpan _sendTimeout;

    // The host's meter, or null for a store built without one (tests, a bare harness). Held per session
    // so the render path records without resolving anything.
    private readonly RaskMetrics? _metrics;

    public LiveSession(
        string id, Component view, IServiceScope scope, LiveDiffMode diffMode, RaskMetrics? metrics = null)
        : base(view, scope.ServiceProvider, diffMode)
    {
        Id = id;
        Scope = scope;
        var limits = scope.ServiceProvider.GetService<RaskServerLimits>();
        _sendTimeout = limits?.SendTimeout ?? TimeSpan.Zero;
        HandlerBudget = limits?.HandlerQuiescenceTimeout ?? TimeSpan.Zero;
        _metrics = metrics;
        _clock = scope.ServiceProvider.GetService<TimeProvider>() ?? TimeProvider.System;
        _batchWindowStart = _clock.GetTimestamp();

        _tenant = Rask.Data.ResolvedTenant.For(scope.ServiceProvider);
        if (_tenant is not null)
        {
            _tenantRoute = scope.ServiceProvider.GetRequiredService<RouteState>();
            _tenantRoute.Changed += OnRouteMoved;
        }
    }

    public bool SuppressEventsUntilReconnect { get; set; }

    // A sign-in/out returnUrl parked by the handler-dispatch auth handoff and applied on the NEXT hello,
    // AFTER SessionUserProvider is re-seeded with the redeemed principal. Deferring the route change means
    // the destination page mounts fresh under the new identity (its Mount sees the new principal),
    // instead of mounting now under the pre-SignIn snapshot and never remounting on the reconnect
    // (children reconcile by (Type, position), not Key, so a same-position page instance is reused and
    // its Mount never re-runs — leaving data loaded for the old identity/tenant).
    public string? PendingAuthNavigation { get; set; }

    // Whether a path belongs to the application on this host the session was opened for — the host's own, or one
    // mounted under its prefix. Null for a session built outside the page endpoint (tests, a bare store), which
    // owns every path, as before (#1094).
    internal Func<string, bool>? OwnsPath { get; set; }

    // The route table of the application on this host that owns a path: whether a reader nobody signed in has a sign-in page
    // of this mapping to go to. Null as OwnsPath is: the session's own table answers.
    internal Func<string, Func<IReadOnlyList<Rask.Core.Routing.Route>>>? TableFor { get; set; }

    // Where such a reader is sent, looked up once (SignInPlaceOfAsync).
    internal SignInPlace? SignIn { get; set; }

    // The route the session's path last resolved to, which the guard asks for twice per event.
    internal SessionRouteMemo Routes { get; } = new();

    // The principal the auth handoff's reconnect is expected to carry: the signed-in user for a sign-in,
    // an unauthenticated principal for a sign-out, null when no handoff is in flight. The hello admission
    // check lets exactly that principal attach besides the owner, because the reconnect deliberately
    // arrives as someone the session does not belong to yet (#1075). Written by the handler that issued
    // the ticket and read by the next socket's receive loop, which runs on another thread, hence volatile.
    // Cleared by AttachSocket.
    private volatile ClaimsPrincipal? _pendingAuthHandoff;

    internal ClaimsPrincipal? PendingAuthHandoff
    {
        get => _pendingAuthHandoff;
        set => _pendingAuthHandoff = value;
    }

    // Who the session acts for, and what asks whether they still are. Held, so an event resolves neither.
    private SessionUserProvider? _users;
    private ISessionRevalidator? _revalidator;
    private bool _revalidatorResolved;

    internal SessionUserProvider Users => _users ??= Services.GetRequiredService<SessionUserProvider>();

    internal ISessionRevalidator? Revalidator
    {
        get
        {
            if (!_revalidatorResolved)
            {
                _revalidator = Services.GetService<ISessionRevalidator>();
                _revalidatorResolved = true;
            }

            return _revalidator;
        }
    }

    // The app's tenant choice (MapRaskTenantChoice), which an open page follows; held like the revalidator.
    private TenantChoices? _tenantChoices;

    internal ITenantChoice? TenantChoice =>
        (_tenantChoices ??= Services.GetService<TenantChoices>() ?? NoTenantChoices).Mapped;

    private static readonly TenantChoices NoTenantChoices = new();

    // The app's tenant resolver's answer for this session (AddRaskTenant), or null when it registered none.
    private readonly Rask.Data.ResolvedTenant? _tenant;
    private readonly RouteState? _tenantRoute;

    // Who and where the resolver was last asked for. A resolver that named a tenant and names none for the same
    // user on the same page read something this session's connection does not carry (ResolvedTenant.AskAgain).
    private string? _tenantPath;
    private bool _readerChanged;

    /// <summary>
    ///     Asks the app's tenant resolver again — as an event starts, and as the page's address moves — so a tab
    ///     opened before its user chose another tenant works in the one they chose from its next action. What
    ///     the session read for the old one is dropped.
    /// </summary>
    internal void AskTenantAgain()
    {
        if (_tenant is not { } tenant)
        {
            return;
        }

        var path = _tenantRoute!.Path;
        var sameReader = !_readerChanged && (_tenantPath is null || string.Equals(_tenantPath, path, StringComparison.Ordinal));
        _readerChanged = false;
        _tenantPath = path;

        if (Rask.SessionDataScope.AskAgain(tenant, Services, sameReader))
        {
            ForgetReads(readerChanged: false);
        }
    }

    // The address moved: a resolver that reads the tenant from it has another answer now. One that throws is
    // asked again by whatever reads the tenant next, which is where its failure belongs.
    private void OnRouteMoved(object? sender, EventArgs e)
    {
        try
        {
            AskTenantAgain();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Warning, "Rask.Live", "Rask Live: the tenant resolver threw as the page's address moved", ex);
        }
    }

    /// <summary>Drops what the session's queries hold: it was read for a user or a tenant that has changed.</summary>
    internal void ForgetReads(bool readerChanged = true)
    {
        _readerChanged |= readerChanged;
        Rask.Core.Querying.QueryChanges.Forget(this);
    }

    // Whether the next event asks who the user is: always, except for the later events of a frame that carried
    // several — one task of the browser, and one request's worth of asking.
    internal WhoAnswer WhoAnswered { get; set; }

    // When the user was last asked about, as a timestamp of the host's clock. Every event asks; a render nobody
    // asked for asks only when this is older than RaskEndpointExtensions.PushedRenderTrusts.
    internal long LastUserCheck { get; set; }

    internal void NoteUserChecked() => LastUserCheck = _clock.GetTimestamp();

    internal bool UserCheckedWithin(TimeSpan span) => _clock.GetElapsedTime(LastUserCheck) < span;

    // Whether the principal the session holds has passed its own exp claim, by the host's clock: a comparison of the
    // expiry worked out as it was set (SignInExpiry), so every event can ask.
    internal bool SignInLapsed => SignInExpiry.HasLapsed(Users.LapsesAt, _clock);

    // Whether a principal a connection brought has passed its own exp claim, by the host's clock.
    internal bool HasLapsed(ClaimsPrincipal user) => SignInExpiry.HasLapsed(SignInExpiry.LapsesAt(user), _clock);

    // How many attaches have finished with this session: the principal asked about and adopted (or held behind a
    // running dispatch), and what the attach owed the connection sent.
    private int _attachesSettled;

    internal int AttachesSettled => Volatile.Read(ref _attachesSettled);

    internal void AttachSettled() => Interlocked.Increment(ref _attachesSettled);

    // The session had a user and the revalidator said their sign-in has ended. Set until the page has been sent
    // to the sign-in page, which is where such a session goes whether its page was guarded or not.
    internal bool SignInEnded { get; set; }

    // The principal the attached connection carried, as its request authenticated it: what the browser's
    // credential said when the transport opened, before any revalidator replaced it.
    internal ClaimsPrincipal? ConnectionUser { get; set; }

    // A credential that arrived while a dispatch ran, with the revalidator's answer about it: adopted when that
    // dispatch has finished (RaskEndpointExtensions.AdoptUserAsync). One slot, so the latest to arrive wins.
    private ArrivedUser? _arrivedUser;

    internal ArrivedUser? ArrivedUser => Volatile.Read(ref _arrivedUser);

    internal void HoldArrived(ArrivedUser arrived) => Volatile.Write(ref _arrivedUser, arrived);

    internal ArrivedUser? TakeArrived() => Interlocked.Exchange(ref _arrivedUser, null);

    // How many times the browser asked whether its credential still names this session's user in the current
    // second: the question is cheap and is still not free to ask in a loop.
    private long _whoWindowStart;
    private int _whoAsked;

    internal bool AdmitWhoQuestion(int maxPerSecond)
    {
        var now = Environment.TickCount64;
        if (now - Volatile.Read(ref _whoWindowStart) >= 1000)
        {
            Volatile.Write(ref _whoWindowStart, now);
            Volatile.Write(ref _whoAsked, 0);
        }

        return Interlocked.Increment(ref _whoAsked) <= maxPerSecond;
    }

    // What the client's current resume record was built from. -1 means it has none, so the first payload
    // always carries one. The URL is tracked alongside the version because a navigation moves the page
    // without touching the bag: version alone would leave the client holding a record that rebuilds the
    // route they were on two pages ago. Touched only from TakeResumeToken, which WritePayload calls under
    // the render lock.
    private int _lastResumeVersion = -1;
    private string? _lastResumeUrl;

    // The route's URL, rebuilt only when the route moves. RouteState swaps Path and Query for new
    // instances rather than changing them in place, so their identity is the whole question.
    private string? _routePath;
    private IQueryCollection? _routeQuery;
    private string? _routeUrl;

    public string Id { get; }

    internal override string? DevToolsSessionId => Id;

    // The inner gate, not Lock: a render that runs mid-handler holds only this one.
    internal override SemaphoreSlim? DevToolsRenderGate => _renderLock;

    public IServiceScope Scope { get; }
    public SemaphoreSlim Lock { get; } = new(1, 1);

    private Task _lastHandlerTask = Task.CompletedTask;

    /// <summary>
    ///     Tail of the WS-message handler chain. Each inbound handler dispatch awaits
    ///     this task before running, then assigns its own continuation back here, so
    ///     handlers run strictly in WS-arrival order. <see cref="Task.CompletedTask" />
    ///     initially so the first handler runs immediately.
    ///     <para>
    ///         The WS receive loop is this property's sole <em>writer</em> and is single-threaded per
    ///         session, so writes never race each other. It gained a second <em>reader</em> on another
    ///         thread when the shutdown drain began awaiting the chain
    ///         (<see cref="RaskDrainService" />), hence the volatile accessors: reference assignment is
    ///         already atomic, but without the fence the drain thread can observe a stale tail on a weak
    ///         memory model and conclude a still-running handler had finished.
    ///     </para>
    /// </summary>
    internal Task LastHandlerTask
    {
        get => Volatile.Read(ref _lastHandlerTask);
        set => Volatile.Write(ref _lastHandlerTask, value);
    }

    /// <summary>Action dispatches queued on the chain but not yet complete. Read by the drain to settle.</summary>
    internal int PendingHandlers => Volatile.Read(ref _pendingHandlers);

    // Number of handler dispatches queued on the LastHandlerTask chain but not yet completed.
    // Each queued dispatch retains a cloned JsonElement, so an unbounded chain (a flood of input
    // arriving faster than handlers drain, or a single hung handler stalling the head) is a
    // memory-exhaustion vector. The receive loop reads this to apply backpressure. Interlocked
    // because the increment (receive loop) and decrement (dispatch continuation) can run on
    // different ThreadPool threads.
    private int _pendingHandlers;

    internal int IncrementPendingHandlers() => Interlocked.Increment(ref _pendingHandlers);

    internal void DecrementPendingHandlers() => Interlocked.Decrement(ref _pendingHandlers);

    // Queued behind the handler running now, which counts itself while its scope is open.
    protected override bool EventsWaitingCore => PendingHandlers > (InHandlerScope ? 1 : 0);

    // Read by a batch of deliveries, which holds the lock: no handler of the reader's is running, so each one counted waits.
    protected override bool ReaderEventsQueuedCore => PendingHandlers > 0;

    // Made as the first submit arrives: most pages have no form, and every event passes here.
    private SubmitsInFlight? _submits;

    /// <summary>Notes the form submits a frame carries, as it is read (<see cref="SubmitsInFlight" />).</summary>
    internal void SubmitsArrived(JsonElement frame)
    {
        if (SubmitsInFlight.Carries(frame))
        {
            LazyInitializer.EnsureInitialized(ref _submits, static () => new SubmitsInFlight()).Arrived(frame, Volatile.Read(ref _eventsSeen));
        }
    }

    /// <summary>Whether <paramref name="entry" /> is a submit that came while its form's was still running: it runs nothing.</summary>
    internal bool IsLateSubmit(JsonElement entry) => Volatile.Read(ref _submits)?.IsLate(entry) == true;

    /// <summary>The submits a frame carries have run, or never will.</summary>
    internal void SubmitsDone(JsonElement frame) => Volatile.Read(ref _submits)?.Done(frame);

    // The newest event seq this session has run. The browser numbers its events in the order it sends them and
    // sends again, on its next connection, every one no ack answered — some of which arrived before the old one died.
    private long _eventsSeen;

    /// <summary>
    ///     Whether an event numbered <paramref name="seq" /> is new here, and takes it as run; one already run is a
    ///     resend. An event with no seq (a client that numbers none) is always new.
    /// </summary>
    internal bool FirstSight(long seq)
    {
        if (seq <= 0)
        {
            return true;
        }

        var seen = Volatile.Read(ref _eventsSeen);
        while (seq > seen)
        {
            var was = Interlocked.CompareExchange(ref _eventsSeen, seq, seen);
            if (was == seen)
            {
                return true;
            }

            seen = was;
        }

        return false;
    }

    /// <summary>
    ///     Takes every event up to <paramref name="seq" /> as seen: a page rebuilt from its resume record cannot know
    ///     which of them its lost host ran, and running one twice is worse than its being lost.
    /// </summary>
    internal void SeenUpTo(long seq) => FirstSight(seq);

    // The events batch frames carried in the current one-second window. A batch is ONE frame to the transport's
    // rate cap, so its events are counted here against the same number. Written by whichever request is reading
    // this session's frames — one at a time for a socket, and for a browser's POSTs, which it sends one at a time.
    private long _batchWindowStart;
    private int _batchedEventsInWindow;

    // The host's clock when it registered one, so the seconds the batch window and the trust in the last answer
    // about the user measure are ones a test can own.
    private readonly TimeProvider _clock;

    /// <summary>Whether <paramref name="count" /> more batched events fit this second's allowance.</summary>
    internal bool AdmitBatchedEvents(int count, int maxPerSecond)
    {
        if (_clock.GetElapsedTime(_batchWindowStart) >= BatchWindow)
        {
            _batchWindowStart = _clock.GetTimestamp();
            _batchedEventsInWindow = 0;
        }

        _batchedEventsInWindow += count;
        return _batchedEventsInWindow <= maxPerSecond;
    }

    private static readonly TimeSpan BatchWindow = TimeSpan.FromSeconds(1);

    // Aggregate bytes of the cloned payloads currently queued — the memory companion to the count
    // above, so the receive loop can bound the queue's footprint, not just its length.
    private long _pendingHandlerBytes;

    internal long AddPendingHandlerBytes(long bytes) => Interlocked.Add(ref _pendingHandlerBytes, bytes);

    internal void SubtractPendingHandlerBytes(long bytes) => Interlocked.Add(ref _pendingHandlerBytes, -bytes);

    /// <summary>What the page was asked and has not answered yet.</summary>
    internal AskedOfThePage Asked { get; } = new();

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        Asked.End(Services.GetService<RaskJSRuntime>);
        // First, so a language switch during teardown cannot queue a render of a tree being disposed. Both
        // disposal paths do it; neither delegates to the other (#1093).
        DetachCulture();
        // Serialise teardown against any in-flight render. RenderAndSendAsync mutates the
        // component tree's child dictionaries under _renderLock (the swap+Clear in
        // Component.BuildRenderTree, then GetOrCreateChild inserts), and
        // DisposeComponentTreeAsync walks those same dictionaries. Without the lock a render
        // draining on a thread-pool thread at host shutdown races the walk and throws
        // "Collection was modified; enumeration operation may not execute" out of the dispose
        // enumeration — the very class of concurrent-tree-mutation bug _renderLock exists to
        // prevent (see its field comment). Hold it across the whole walk.
        await _renderLock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            await ComponentLifecycle.DisposeComponentTreeAsync(View).ConfigureAwait(false);
            // Inside the lock, unlike the rest of teardown: these arrays go back to a shared pool, and a
            // render that raced this would then be writing into an array another session already owns.
            // A render that waited the walk out is stopped by _disposed (RenderForAsync).
            ReleasePooledBuffers();
        }
        finally
        {
            _renderLock.Release();
        }

        ReleaseFileStores();
        EndEvents();
        Scope.Dispose();
    }

    // Neither teardown disposes Lock or _renderLock. A handler the session was disposed under still holds Lock,
    // and whatever queued behind either of them is woken only by a release: a disposed semaphore forgets its
    // waiters and refuses the release, so each of them waited for good. They hold nothing to free — no wait
    // handle is ever asked of them — and whoever they wake finds the session gone (_disposed).
    protected override void Dispose(bool disposing)
    {
        _disposed = true;
        Asked.End(Services.GetService<RaskJSRuntime>);
        DetachCulture();
        // See DisposeAsync: take the render lock so the synchronous tree walk can't race an
        // in-flight render mutating the same child dictionaries.
        _renderLock.Wait(CancellationToken.None);
        try
        {
            ComponentLifecycle.DisposeComponentTree(View);
            // See DisposeAsync: returned under the lock so a racing render cannot write into an array
            // that now belongs to another session.
            ReleasePooledBuffers();
        }
        finally
        {
            _renderLock.Release();
        }

        ReleaseFileStores();
        EndEvents();
        Scope.Dispose();
    }

    // A handler that has navigated is not repainted mid-flight: the destination would go out before the dispatch
    // has taken its address, as a page of its own. The dispatch's render carries both.
    protected override Task RenderInScopeCoreAsync()
    {
        RepaintOwed = false;
        return _disposed || (_navigator ??= Services.GetRequiredService<Navigator>()).NavigationPending
            ? Task.CompletedTask
            : RepaintMidFlightAsync();
    }

    // A CALL FOR THE BROWSER THAT A HANDLER WAITS ON LEAVES WHILE THE HANDLER WAITS. The dispatch's own render
    // comes when the handler has ended, and a handler that awaits `element.Focus()` ends when the browser has
    // answered — so the call cannot ride that render. It rides a repaint of the page as it stands: the one the
    // handler's budget buys (Component.InvokeWithRenderingAsync), then one before and after each continuation
    // that comes back through the handler's context (HandlerSyncContext).
    //
    // A continuation that left that context — every `ConfigureAwait(false)`, so all of the kit — is repainted by
    // nobody. Its call sat in the queue, the handler waited on the call, and the dispatch waited on the handler:
    // a pick that awaited two calls in a row wrote its text and then held its session for as long as the
    // connection lasted (no handler is timed out unless the app asks). It was only ever seen when the browser's
    // answer to the first call came back after the budget's repaint had returned — over a real line, every time.
    //
    //   * before the budget's repaint: nothing is sent here. That repaint is still to come and carries the
    //     call, and until it does no state the handler only passes through is shown.
    //   * after it, from code on the handler's context: nothing either. The repaint that follows that
    //     continuation carries the call, with everything the continuation went on to change.
    //   * after it, from code that left the context: the page as it stands, now, with the call — drawn in the flow
    //     the handler was dispatched in, not in the scope that code is in (RepaintMidHandler).
    private Task SendWhatTheHandlerWaitsOnAsync() =>
        _repaintedMidFlight && JsInvokes.HasPending && SynchronizationContext.Current is not HandlerSyncContext
            ? RepaintMidHandler()
            : Task.CompletedTask;

    // The page of the dispatch in hand has gone out once while its handler was still working. Until then the
    // budget's repaint is still to come and carries whatever was queued before it.
    private volatile bool _repaintedMidFlight;

    // A handler outlives its connection, and its session when a shutdown's drain gives up on it. Its repaint
    // then has nobody to reach, which is not the handler failing: it runs on, and nothing is thrown at it.
    internal async Task RepaintMidFlightAsync()
    {
        // Before the walk: a call queued while it runs may have missed its drain, and is sent after it.
        _repaintedMidFlight = true;
        try
        {
            await RenderAndSendAsync(null, false, midFlight: true).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_disposed || _socketCt.IsCancellationRequested || !HasOpenTransport)
        {
            // The connection closed under the repaint.
        }
        catch (ObjectDisposedException) when (_disposed)
        {
            // The session was disposed under the repaint.
        }
    }

    private string RouteUrl(RouteState route)
    {
        if (_routeUrl is null || !ReferenceEquals(route.Path, _routePath) || !ReferenceEquals(route.Query, _routeQuery))
        {
            _routePath = route.Path;
            _routeQuery = route.Query;
            _routeUrl = QueryString.Build(route.Path, route.Query);
        }

        return _routeUrl;
    }

    /// <summary>
    ///     Seals a resume record for this session when the page has moved since the last one.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         This is the only host that overrides it: a server session can outlive neither a restart nor
    ///         a redeploy, so the client has to be able to hand its page back to whatever process answers
    ///         next. Riding the render payload rather than its own frame means a handler that writes twenty
    ///         keys produces one record, and a render that changed nothing produces none.
    ///     </para>
    ///     <para>
    ///         A session whose bag has overflowed its budget is skipped — it has declared itself
    ///         unresumable, and a record it can never redeem is wire cost for nothing.
    ///     </para>
    /// </remarks>
    protected override string? TakeResumeToken()
    {
        if (ResumeProtector() is not { } protector)
        {
            return null;
        }

        var state = Scope.ServiceProvider.GetRequiredService<PersistentState>();
        var url = RouteUrl(Scope.ServiceProvider.GetRequiredService<RouteState>());
        if (state.Version == _lastResumeVersion && string.Equals(url, _lastResumeUrl, StringComparison.Ordinal))
        {
            return null;
        }

        // Mark issued before attempting the seal, not after: a protector that throws will throw again on
        // the next render too, and retrying it per frame would turn a broken key ring into a per-render
        // cost for a record that is never going to be produced.
        _lastResumeVersion = state.Version;
        _lastResumeUrl = url;
        return Seal(protector, url, state, firstPage: false);
    }

    /// <summary>
    ///     The resume record the page's GET carries, bound to this session: a tab whose connection reaches the host
    ///     only after the session was removed — a starved browser past the unconnected grace — is rebuilt where it
    ///     stood instead of reloading.
    /// </summary>
    /// <remarks>
    ///     It leaves the frames' own records as they were: the first frame still carries one, so what a connected tab
    ///     holds is the record it always held.
    /// </remarks>
    internal string? FirstPageResumeToken()
    {
        if (ResumeProtector() is not { } protector)
        {
            return null;
        }

        var state = Scope.ServiceProvider.GetRequiredService<PersistentState>();
        var url = RouteUrl(Scope.ServiceProvider.GetRequiredService<RouteState>());
        return Seal(protector, url, state, firstPage: true);
    }

    // The protector, when this host seals records and this session can be resumed: a bag over its budget has
    // declared itself unresumable, and a record it can never redeem is wire cost for nothing.
    private SessionHandoffProtector? ResumeProtector() =>
        !_disposed
        && Scope.ServiceProvider.GetService<SessionResumeSupport>()?.Protector is { } protector
        && !Scope.ServiceProvider.GetRequiredService<PersistentState>().Overflowed
            ? protector
            : null;

    // No lambda: TakeResumeToken runs on every render, and a closure over its locals is allocated on entry, before
    // the early returns — bytes on every live update for a record most renders never issue.
    private string? Seal(SessionHandoffProtector protector, string url, PersistentState state, bool firstPage)
    {
        try
        {
            var user = Scope.ServiceProvider.GetRequiredService<SessionUserProvider>().Current;
            return firstPage
                ? protector.ProtectFirstPage(Id, url, user, state.Entries)
                : protector.Protect(url, user, state.Entries);
        }
        catch (CryptographicException)
        {
            // No usable key ring (unwritable directory, revoked keys). Resume simply doesn't happen on this
            // host; it must not take the render down with it.
            return null;
        }
    }

    // Nobody to send to: the request is noted for the connection that attaches next, which renders it at its hello.
    //
    // The connection is re-read after the write, as the scope is: one that attached in between has read the flag
    // as it was and will not look again, so the request renders itself instead of waiting for the next reconnect.
    private bool LeftForTheNextConnection()
    {
        if (!_disposed && Volatile.Read(ref _transport) is { IsOpen: true })
        {
            return false;
        }

        _renderRequestedWhileDetached = true;
        _renderRequestedInWave = true;
        return _disposed || Volatile.Read(ref _transport) is not { IsOpen: true };
    }

    protected override async Task RequestRenderInternalAsync(bool publishOnly)
    {
        // _disposed short-circuits a StateHasChanged raised from a Unmount/Dispose callback during
        // teardown: the tree walk runs under _renderLock, so re-entering RenderAndSendAsync (which
        // also waits on _renderLock) would deadlock disposal against itself.
        if (LeftForTheNextConnection())
        {
            return;
        }

        // Defer to the dispatch's final RenderAndSendCoalescingAsync so a single
        // coalesced payload (carrying the captured historyUrl/replace/auth) reaches
        // the wire — multiple in-handler StateHasChanged calls would otherwise emit
        // intermediate payloads, double-morphing <head> and momentarily orphaning
        // the scoped-css <link> during navigation. publishOnly intentionally
        // dissolves into the dispatch's outer render flags, matching WASM
        // (Rask.Wasm/WasmLiveSession.cs:79-87).
        // A dispatch that finished its coalescing loop and cleared the scope in between will not look at the flag
        // again, so this request then renders itself instead of being dropped.
        if (InHandlerScope && LeaveRenderToTheScope())
        {
            await SendWhatTheHandlerWaitsOnAsync().ConfigureAwait(false);
            return;
        }

        if (RenderIsHeldBack())
        {
            return;
        }

        await Lock.WaitAsync(_socketCt).ConfigureAwait(false);
        EnterRequestedRender();
        try
        {
            // Nobody asked for this render, so nothing has asked who it is for: a page that only ever listens
            // would otherwise go on drawing for a user whose sign-in ended.
            if (await RaskEndpointExtensions.MayPushAsync(this).ConfigureAwait(false))
            {
                await RenderAndSendAsync(null, false, publishOnly: publishOnly).ConfigureAwait(false);
            }
        }
        finally
        {
            InHandlerScope = false;
            Lock.Release();
            _ = DrainRenderRequestedAfterScope(afterRequestedRender: true);
        }
    }

    private protected override bool HasReader => HasOpenTransport;

    // As a render nobody asked for is made (RequestRenderInternalAsync), up to the render: nothing is read for a user whose
    // sign-in ended, nor for a page nobody is connected to.
    private protected override async Task RunReadsAsync(Func<Task> read, Action leave)
    {
        if (_disposed)
        {
            return;
        }

        await Lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        EnterReads();
        try
        {
            if (!HasOpenTransport)
            {
                leave();
                if (LeftForTheNextConnection())
                {
                    return;
                }
            }

            if (await RaskEndpointExtensions.MayPushAsync(this).ConfigureAwait(false))
            {
                await read().ConfigureAwait(false);
            }
            else
            {
                leave();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or WebSocketException
                                   && (_disposed || !HasOpenTransport))
        {
            // The connection went while the user was asked about: the next one's first render reads.
            leave();
            _renderRequestedWhileDetached = true;
        }
        finally
        {
            InHandlerScope = false;
            Lock.Release();
        }
    }

    // As a render nobody asked for is made, with the event's work first: the user asked about when the answer is
    // old, and a page between connections renders for the next one — nothing is dropped.
    protected override async Task RunAsEventAsync(Func<Task> work)
    {
        if (_disposed)
        {
            return;
        }

        await Lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        if (_disposed)
        {
            Lock.Release();
            return;
        }

        InHandlerScope = true;
        try
        {
            using var scope = EnterWorkScope();
            if (!await RaskEndpointExtensions.MayPushAsync(this).ConfigureAwait(false))
            {
                return;
            }

            await work().ConfigureAwait(false);
            if (!HasOpenTransport)
            {
                _renderRequestedWhileDetached = true;
                return;
            }

            await RenderAndSendCoalescingAsync(null, false).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or WebSocketException
                                   && (_disposed || !HasOpenTransport))
        {
            // The connection went under the render; the next one is sent what the work changed.
            _renderRequestedWhileDetached = true;
        }
        finally
        {
            InHandlerScope = false;
            Lock.Release();
            _ = DrainRenderRequestedAfterScope(afterRequestedRender: true);
        }
    }

    /// <summary>
    ///     Sends what the reads a page went out without have brought, for the ack that follows them: behind the
    ///     render their own hook has just asked for, which holds the session's lock, and then as a render of its
    ///     own when nothing has shown them yet (a query's value). Nothing is sent twice.
    /// </summary>
    internal async Task RenderAfterReadsAsync()
    {
        await Lock.WaitAsync(_socketCt).ConfigureAwait(false);
        Lock.Release();
        await RequestPublishRender().ConfigureAwait(false);
    }

    private readonly Lock _handlerChainGate = new();

    /// <summary>
    ///     Appends to <see cref="LastHandlerTask" /> atomically. Whatever extends the chain from another thread than the
    ///     receive loop would otherwise race it: a read-then-write by each could drop one link, and with it the ordering
    ///     and the shutdown drain's wait on that dispatch.
    /// </summary>
    internal void EnqueueOnHandlerChain(Func<Task, Task> link)
    {
        lock (_handlerChainGate)
        {
            LastHandlerTask = link(LastHandlerTask);
        }
    }

    // A scoped script's callback arrives on the socket reader like a dotNetInvoke, not as an event, so it is queued
    // behind the handlers already on the chain rather than run beside them on whatever thread read it. Its faults
    // are reported by the component that ran it; the chain is for ordering only.
    //
    // Its synchronous part runs under the session's lock, as a handler's does: a render — and the OnRendered hooks it
    // fires — may be under way when it arrives, and reads what the callback writes. An editor's callback that set its
    // "shown" text beside a render's OnRendered reading the model one keystroke behind put the older text back in the
    // editor. What the callback does after its first await runs as a lifecycle hook's continuation does.
    protected override void RunInOrderCore(Func<Task> work) =>
        EnqueueOnHandlerChain(async previous =>
        {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            // Not the socket's token: a callback the reader sent is not dropped when the connection is replaced.
            await Lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            Task running;
            try
            {
                running = Started(work);
            }
            finally
            {
                Lock.Release();
            }

            await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        });

    // A navigation a lifecycle hook asked for with no dispatch waiting for it — after an await, or as its page
    // mounted on a reconnect. Queued like a link the reader clicked, so it runs behind what they did before it.
    protected override bool TryNavigateCore(Action navigate)
    {
        EnqueueOnHandlerChain(async previous =>
        {
            // Never inline: the hook asking may be inside the very render this navigation has to wait for.
            await Task.Yield();
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            await RaskEndpointExtensions.NavigateFromHookAsync(this, navigate)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        });
        return true;
    }

    // The work's task, with a synchronous throw carried in it like an asynchronous one.
    private static Task Started(Func<Task> work)
    {
        try
        {
            return work();
        }
        catch (Exception ex)
        {
            return Task.FromException(ex);
        }
    }

    internal bool IsDisposed => _disposed;

    /// <summary>Drops a render requested in scope, for a dispatch that has handed the browser to another page.</summary>
    internal void DiscardPendingRender() => _pendingRenderInScope = false;


    /// <summary>
    ///     Hands this session's pooled arrays back to <see cref="ArrayPool{T}" />.
    /// </summary>
    /// <remarks>
    ///     The rendered-HTML buffer pair and the two frame writers behind the render cache are all pool
    ///     rentals held for the session's whole life. Dropping the references collects them but never
    ///     returns them, so every session teardown quietly cost the pool the arrays it had just warmed —
    ///     and the next session paid to allocate them again. On a large page these are the dominant
    ///     per-session term, so the cost scaled with page size.
    /// </remarks>
    private void ReleasePooledBuffers()
    {
        _htmlBuffers.Dispose();
        _renderCache?.Dispose();
        _sendCts?.Dispose();
        _sendCts = null;
    }

    private void ReleaseFileStores()
    {
        try
        {
            Services.GetService<SessionUploadStore>()?.ReleaseSession(Id);
            Services.GetService<SessionDownloadStore>()?.ReleaseSession(Id);
        }
        catch
        {
            // best-effort cleanup; do not let store errors mask disposal
        }
    }

    /// <summary>
    ///     Called by the HTTP-GET endpoint after the initial server-side render to seed
    ///     this session's dedup baseline with the HTML the browser is about to receive.
    ///     Without this, the first WS frame after hello has no baseline to compare
    ///     against and a no-op handler click would re-send the GET HTML verbatim;
    ///     seeding lets the HTML-level dedup in <see cref="RenderAndSendAsync" /> catch
    ///     identical-state renders the same way WASM's <c>InitialRenderAsync</c> does
    ///     via <c>_lastAppliedHtml</c>.
    /// </summary>
    internal void SeedInitialHtml(string html) => _htmlBuffers.SeedPrevious(html);

    /// <summary>
    ///     Render the initial root for the HTTP-GET response, seeding BOTH the dedup
    ///     baseline (<c>_lastSentHtml</c> via <see cref="SeedInitialHtml" />) and — when the
    ///     diff codec is on — the render-cache FRAME baseline. Capturing the GET render's
    ///     <c>RenderFrame</c> stream and <see cref="SessionRenderCache.Snapshot" />-ing it
    ///     means the FIRST interactive WS render diffs against the HTML the browser already
    ///     holds, instead of re-shipping the whole document. Without this the frame cache is
    ///     seeded only by the first full-HTML interactive send, so the first state change
    ///     after page load always ships the body in full.
    /// </summary>
    internal string RenderInitialRoot()
    {
        var html = RenderRootWave(publishOnly: false);
        CommitInitialRoot(html);
        return html;
    }

    /// <summary>
    ///     Render the shell, waiting up to <paramref name="budget" /> for the async lifecycle work
    ///     it starts to settle, so the HTML carries the page's data rather than its placeholders.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Runs in waves: render, wait for what that render started, render again. A wave is the
    ///         right unit because resolved data mounts new components, which start their own work —
    ///         a page whose list loads and whose rows then load is two waves, not one longer wait.
    ///     </para>
    ///     <para>
    ///         Waves after the first are <c>publishOnly</c>. That is not an optimisation: every
    ///         component has already rendered once, so a normal wave would re-fire
    ///         <c>OnRendered</c> on all of them, once per wave, each enqueuing another round of JS
    ///         interop.
    ///     </para>
    ///     <para>
    ///         The budget is one deadline for the whole response, not one per wave — otherwise ten
    ///         waves of five seconds is a fifty-second page. On expiry the pending work is deliberately
    ///         NOT cancelled, because the page's live session finishes the load.
    ///     </para>
    ///     <para>
    ///         A print (<paramref name="forPrint" />) has no live session to finish what the waves leave out, so the
    ///         result says what they gave up on, and the printer refuses the page. It waits for work queued behind a
    ///         JavaScript call too — a print never sends one, so a queued call is no reason to stop waiting for the
    ///         page's data — and a budget of zero still renders in waves, so work the first render starts is reported
    ///         rather than printed as its placeholder.
    ///     </para>
    /// </remarks>
    internal async Task<InitialRender> RenderInitialRootAsync(
        TimeSpan budget, bool forPrint, bool forPost = false, CancellationToken cancellationToken = default)
    {
        using var work = EnterWorkScope();

        if (budget <= TimeSpan.Zero && !forPrint)
        {
            var whole = RenderRootWave(publishOnly: false);
            var (drawn, rows) = FormsOf(whole, forPost);
            CommitInitialRoot(whole);
            EndEvent();
            return new InitialRender(whole, Unsettled: null, BrowserCallQueued: false) { Forms = drawn, Rows = rows };
        }

        // The waves themselves are host-agnostic and live in Core, so a build-time prerender of an app
        // with no server at all runs the same loop. What is server-specific is the two arguments below.
        // A page that navigated is not rendered again: the response is a redirect, and its destination is the
        // next request's to render, behind that route's own guard.
        var navigator = _navigator ??= Services.GetRequiredService<Navigator>();
        var served = string.Empty;
        var result = await QuiescentRender.Run(
            publishOnly =>
            {
                if (!navigator.NavigationPending)
                {
                    served = RenderRootWave(publishOnly);
                }

                return served;
            },
            budget,
            // Work blocked on JavaScript cannot finish here, so waiting for it only burns the
            // budget. A JS call made during a render queues onto a frame, and during the GET there
            // is no client to send that frame to — the awaiting task completes once the connection is
            // up, never before. A hook that reads browser storage to restore a session is exactly
            // this shape, and it is idiomatic enough to appear in the framework's own auth sample.
            // Stopping there costs nothing: the page's live session finishes the load.
            isBlocked: forPrint ? null : () => JsInvokes.HasPending,
            // A StateHasChanged raised while a wave walks the tree — a page naming itself to the layout
            // above it as it mounts — lands on a component that wave has already rendered. Without another
            // wave the response is one render behind, and only the socket's catch-up frame corrects it.
            renderRequested: () => _renderRequestedInWave,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var html = result.Html;
        var (forms, shown) = forPrint ? ([], null) : FormsOf(html, forPost);

        CommitInitialRoot(html);

        // The first response is an event of its own: what it opened of the app's ends with it.
        EndEvent();
        return new InitialRender(html, result.Stalled, result.Stalled is not null && JsInvokes.HasPending) { Forms = forms, Rows = shown };
    }

    // What a post of one of its forms without the runtime is judged by: read while the frames of the served wave are the current ones.
    private (IReadOnlyList<PageForm> Forms, ShownRows? Rows) FormsOf(string html, bool forPost)
    {
        var forms = _renderCache is null || DiffMode == LiveDiffMode.DisabledFull ? [] : PageForms.Read(html, _renderCache.CurrentFrames, View, forPost);
        return (forms, forms.Count > 0 ? ShownRows.Of(View) : null);
    }

    /// <summary>What comes of the form that runs in this session with no browser behind it; null for a live page.</summary>
    internal SubmitTaken? Taking { get; set; }

    /// <summary>A first render, and what it gave up waiting for.</summary>
    /// <param name="Html">The markup served.</param>
    /// <param name="Unsettled">What was still out when the waves stopped; null when the page settled.</param>
    /// <param name="BrowserCallQueued">A JavaScript call was waiting for a browser when they stopped.</param>
    internal readonly record struct InitialRender(string Html, StalledWork? Unsettled, bool BrowserCallQueued)
    {
        /// <summary>Its forms with a handler.</summary>
        internal IReadOnlyList<PageForm> Forms { get; init; } = [];

        /// <summary>The rows it shows; null where no form of it can be posted without the runtime.</summary>
        internal ShownRows? Rows { get; init; }
    }

    // A single render into the frame sink, WITHOUT promoting anything. Intermediate waves must not
    // touch either baseline: only the HTML actually served is what the browser will hold, so
    // committing a wave that is about to be superseded would leave the first live render diffing
    // against a document that never existed. Same discipline as the coalescing render loop's
    // deferred rotation.
    private string RenderRootWave(bool publishOnly)
    {
        // Whatever asked before this wave is answered by it; only a request made while it runs is news.
        _renderRequestedInWave = false;

        // The served render is this session's first walk, and the one a devtools panel opened before any interaction has
        // to show — it reaches the page through the GET rather than through RenderTreeToHtml, which says so for the rest.
        RaskDevToolsHook.Active?.WalkStarted(this, publishOnly);
        PageIsWalked();

        if (DiffMode == LiveDiffMode.DisabledFull)
        {
            return View.RenderAsLiveRoot(Services, publishOnly);
        }

        _renderCache ??= new SessionRenderCache { Development = IsDevelopment };
        var frameWriter = _renderCache.PrepareCurrentBuffer();
        using (FrameSinkScope.Push(frameWriter))
        {
            return View.RenderAsLiveRoot(Services, publishOnly);
        }
    }

    // Promote the served render to both baselines, exactly once.
    private void CommitInitialRoot(string html)
    {
        _renderCache?.Snapshot(); // promote GET frames to the diff baseline
        View.HandlersDelivered(); // the document is the page a browser's first events are read from
        SeedInitialHtml(html);
    }

    /// <summary>
    ///     What the last render fell back to the framework's error page for, or null when it rendered the app.
    /// </summary>
    /// <remarks>
    ///     The root boundary catches the exception, so a crashed page returns perfectly ordinary HTML
    ///     and the GET used to answer <c>200 OK</c> — telling every cache, crawler and uptime check that
    ///     the page was fine (#607).
    /// </remarks>
    internal Exception? LastRenderFault =>
        View is RootErrorBoundary { RenderedFallback: true, FallbackError: { } fault } ? fault : null;

    /// <summary>Attaches a WebSocket — the transport a browser is served first.</summary>
    /// <returns>See <see cref="AttachTransport" />.</returns>
    public bool AttachSocket(WebSocket socket, CancellationToken ct) =>
        AttachTransport(new WebSocketTransport(socket), ct);

    /// <summary>Makes <paramref name="transport" /> the session's connection, replacing any it had.</summary>
    /// <returns>
    ///     <c>true</c> when the session had no connection, so the store's connected count should go up;
    ///     <c>false</c> when this replaced one that was still attached, which was already counted.
    /// </returns>
    public bool AttachTransport(ILiveTransport transport, CancellationToken ct)
    {
        lock (_socketGate)
        {
            var wasDetached = Volatile.Read(ref _transport) is null;
            _socketCt = ct;
            SuppressEventsUntilReconnect = false;
            PendingAuthHandoff = null;

            if (_hasAttachedBefore)
            {
                // Reconnect path — possibly a different browser tab/window — needs the current
                // HTML even when it byte-matches the prior connection's last frame, since the prior
                // send chain may have lost a frame. Force a catch-up and drop the dedup baselines
                // so the recovery render reliably emits. The baseline reset is deferred into the
                // render lock (see _forceResend) to avoid racing a background RenderAndSendAsync.
                _renderRequestedWhileDetached = true;
                _forceResend = true;
            }

            // Publish the transport last, with release semantics: the resend flags set above are visible
            // before the new connection is — a concurrent background render either reads the old null/closed
            // one (early-returns, having recorded the drop) or reads the new one and sees the flags set. The
            // ordering holds on weak memory models too (see the _transport field note).
            Volatile.Write(ref _transport, transport);
            _hasAttachedBefore = true;
            Connections++;
            return wasDetached;
        }
    }

    /// <summary>How many connections have attached to this session, the one attached now included.</summary>
    internal int Connections { get; private set; }

    /// <summary>When the store published this session, on the store's clock.</summary>
    internal long CreatedAt { get; set; }

    /// <summary>When its last connection detached, on the store's clock; zero while none has.</summary>
    internal long DetachedAt { get; set; }

    /// <summary>What the log calls this session — a fingerprint of the id, made the first time a line names it.</summary>
    internal string Fingerprint => _fingerprint ??= SessionFingerprint.Of(Id);

    private string? _fingerprint;

    /// <summary>Every byte of every frame this session has sent, so an attach can say what its catch-up cost.</summary>
    internal long BytesSent { get; private set; }

    /// <summary>Whether the last frame sent was a diff rather than the whole page.</summary>
    internal bool LastFrameWasDiff { get; private set; }

    /// <summary>Whether a connection is attached and still open — the one state a session must never be removed in.</summary>
    internal bool HasOpenTransport => Volatile.Read(ref _transport)?.IsOpen == true;

    /// <summary>Set by a leave request: the tab has gone for good, so the session goes when its stream does.</summary>
    internal bool Leaving { get; set; }

    /// <summary>The generation of the last HTTP stream that detached, so a leave arriving after it can still name it.</summary>
    internal int LastStreamGeneration { get; set; }

    /// <summary>
    ///     Catch-up render at WS-hello time: emit a frame only if at least one render
    ///     request was dropped while the session had no live socket. Without a drop, the
    ///     HTML the browser already has (from the HTTP GET response, or the prior socket's
    ///     last frame on reconnect) still matches the session's state, so the hello-time
    ///     render is redundant — it would re-fire <c>OnRendered</c> on every alive
    ///     component for no observable change. Skipping it aligns Server's initial-mount
    ///     hook count with WASM's.
    /// </summary>
    internal Task FlushPendingRenderAsync()
    {
        // Render at hello whenever something needs to flow over WS that the GET response
        // couldn't carry: a dropped StateHasChanged from the handoff window, or a pending
        // IJSRuntime.InvokeAsync queued by an OnRendered / Mount sync path during
        // the GET render walk (the invoke sits in _pendingJsInvokes until the next outbound
        // frame). When neither is true, the browser's GET HTML still matches and there's
        // nothing for the WS to ship — skip the redundant render.
        var jsPending = JsInvokes.HasPending;

        if (!_renderRequestedWhileDetached && !jsPending)
        {
            return Task.CompletedTask;
        }

        // When the catch-up is only there to ship a queued js.InvokeVoidAsync (e.g. the
        // sibling-of-CodeSample case: CodeSample.OnRendered awaits IJSRuntime during
        // the GET render walk, queuing the invoke), use a publish-only render so already-
        // rendered components don't re-fire OnRendered. On WASM the same scenario routes
        // through OnRendered's RequestPublishRender after the JS call completes
        // — no extra OnRendered on siblings — so this keeps the initial-mount hook
        // sequence aligned across hosts. A genuine dropped StateHasChanged still triggers
        // a normal render (fires OnRendered) since that's the contract for state mutations.
        var publishOnly = !_renderRequestedWhileDetached && jsPending;
        _renderRequestedWhileDetached = false;
        return publishOnly ? RequestPublishRender() : RequestRender();
    }

    /// <summary>The connection that has just attached is owed a render: its user's rights are not the ones the page shows.</summary>
    internal void OweAttachedRender() => _renderRequestedWhileDetached = true;

    /// <summary>The render asked for while detached is being made by the caller, as a page reached in place.</summary>
    internal void DetachedRenderAnswered() => _renderRequestedWhileDetached = false;

    /// <summary>Whether <paramref name="transport" /> is the session's current connection.</summary>
    internal bool IsAttached(ILiveTransport transport) => ReferenceEquals(Volatile.Read(ref _transport), transport);

    /// <summary>Detaches <paramref name="expected" />, if it is still the session's connection.</summary>
    /// <returns>
    ///     <c>true</c> when it was, and the caller should count the disconnect and arm removal;
    ///     <c>false</c> when a reconnect has already replaced it, which leaves the live connection alone.
    /// </returns>
    /// <remarks>
    ///     A tab that reconnects before the server notices its old connection died attaches the new one
    ///     first, and only then does the old one's cleanup run. An unconditional detach there cut the
    ///     live connection off, drove the connected count low and scheduled an open tab's session for
    ///     removal (#1076).
    /// </remarks>
    public bool DetachTransport(ILiveTransport expected)
    {
        lock (_socketGate)
        {
            if (!ReferenceEquals(Volatile.Read(ref _transport), expected))
            {
                return false;
            }

            Volatile.Write(ref _transport, null);
            _socketCt = default;
            return true;
        }
    }

    /// <summary>
    ///     Out-of-band WS send for messages that aren't part of a render frame — currently
    ///     just <c>[JSInvokable]</c> .NET-call results pushed from
    ///     <see cref="JSInterop.RaskJSRuntime.EndInvokeDotNet" />. Single-writer-at-a-time via
    ///     the render lock so we don't interleave with an in-flight SendAsync.
    /// </summary>
    /// <returns><c>false</c> when no connection was open to send it to.</returns>
    internal Task<bool> SendOutOfBandAsync(ReadOnlyMemory<byte> payload) => SendOutOfBandCoreAsync(payload, keepPage: false);

    /// <summary>
    ///     Tells the browser it holds every page sent to it (<paramref name="payload" /> is the <c>caughtUp</c>
    ///     answer), and keeps that page's handlers for the press it makes again from it (Component.KeptPage.cs).
    /// </summary>
    internal Task<bool> AnswerCaughtUpAsync(ReadOnlyMemory<byte> payload) => SendOutOfBandCoreAsync(payload, keepPage: true);

    private async Task<bool> SendOutOfBandCoreAsync(ReadOnlyMemory<byte> payload, bool keepPage)
    {
        if (Volatile.Read(ref _transport) is not { IsOpen: true })
        {
            return false;
        }

        await _renderLock.WaitAsync(_socketCt).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _transport) is not { IsOpen: true })
            {
                return false;
            }

            // Under the render lock: the page kept is the last one sent, the one this answer follows.
            if (keepPage)
            {
                View.KeepPageForPress();
            }

            await SendGuardedAsync(payload).ConfigureAwait(false);
            return true;
        }
        catch (Exception ex) when (ConnectionWentUnder(ex))
        {
            // It went between the look and the send.
            return false;
        }
        finally
        {
            _renderLock.Release();
        }
    }

    /// <summary>
    ///     Sends the WebSocket close frame for a graceful shutdown: status 1001
    ///     (<see cref="WebSocketCloseStatus.EndpointUnavailable" />, "going away") with a reason the
    ///     client can read. Best-effort — a socket already closing or faulted is not an error here.
    ///     <para>
    ///         <b>Why <c>CloseOutputAsync</c> and not <c>CloseAsync</c>.</b> This is called from the drain,
    ///         not from the receive loop, and the receive loop is parked in <c>ReceiveAsync</c> at the
    ///         time. <c>CloseAsync</c> sends the close frame <em>and then receives</em> until the peer
    ///         echoes, which would be a second concurrent receive and throws. <c>CloseOutputAsync</c> is
    ///         send-only: the parked <c>ReceiveAsync</c> then observes the browser's echo as an ordinary
    ///         close message and the loop unwinds through its own <c>finally</c>.
    ///     </para>
    ///     <para>
    ///         <b>Why not just cancel the socket token.</b> Cancelling a token a <c>ReceiveAsync</c> is
    ///         using <em>aborts</em> the WebSocket — no close frame, and the browser sees 1006. That is
    ///         precisely the behaviour this method exists to replace, so the cancellation path must stay
    ///         the deadline backstop and never the ordinary route.
    ///     </para>
    /// </summary>
    /// <param name="ct">
    ///     The drain's deadline — the same one that aborts the socket, so the close is tried for exactly as
    ///     long as it could still reach the client.
    /// </param>
    internal Task CloseForShutdownAsync(CancellationToken ct) =>
        CloseTransportAsync(LiveTransportClose.GoingAway, "server-shutdown", ct);

    // Ends the open connection politely, behind the render lock — see CloseForShutdownAsync.
    private async Task CloseTransportAsync(LiveTransportClose reason, string description, CancellationToken ct)
    {
        if (Volatile.Read(ref _transport) is not { IsOpen: true })
        {
            return;
        }

        // Behind the render lock so the close frame cannot interleave a render's SendAsync — the same
        // discipline SendOutOfBandAsync uses, and the reason the shutdown announcement is guaranteed to
        // reach the wire before this close does.
        await _renderLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (Volatile.Read(ref _transport) is not { IsOpen: true } transport)
            {
                return;
            }

            await transport.CloseAsync(reason, description, ct).ConfigureAwait(false);
        }
        finally
        {
            _renderLock.Release();
        }
    }

    // Host transport for LiveSessionBase.TryEmitFrameAsync: write the frame's bytes to the connection
    // (ReadOnlyMemory<byte>, zero-copy). RenderAndSendAsync guards the transport open before the shared
    // send runs, and the render lock serialises teardown, so it is still valid here.
    protected override ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame) => SendGuardedAsync(frame);

    /// <summary>
    ///     Writes one frame to the socket, giving up on a client that has stopped reading.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         <c>SendAsync</c> completes when the frame reaches the transport, not when the client reads
    ///         it. A client that stops reading fills the send buffer and the send simply never returns —
    ///         and because every send here happens under <c>_renderLock</c>, which also guards teardown,
    ///         that one client would pin its session forever: no further renders, and a <c>Dispose</c> that
    ///         can never take the lock.
    ///     </para>
    ///     <para>
    ///         On timeout the socket is aborted, which is what unwinds the receive loop and releases the
    ///         lock. The <em>session</em> is left alone: it lives out its normal grace period, so a client
    ///         whose link stalled briefly reconnects to the page it already had.
    ///     </para>
    /// </remarks>
    // The send timeout's source, one per connection rather than a linked source and timer per send. Only touched
    // under _renderLock, which every send holds; rebuilt when a reconnect attaches a new socket token.
    private CancellationTokenSource SendTimeoutSource()
    {
        if (_sendCts is { IsCancellationRequested: false } cts && _sendCtsSocket == _socketCt)
        {
            return cts;
        }

        _sendCts?.Dispose();
        _sendCtsSocket = _socketCt;
        return _sendCts = CancellationTokenSource.CreateLinkedTokenSource(_socketCt);
    }

    private async ValueTask SendGuardedAsync(ReadOnlyMemory<byte> payload)
    {
        // Read once: a connection's cleanup clears it on its own thread, at any point of a render that checked it
        // before the walk. Gone by now, the frame is the next connection's (RenderAndSendAsync), never a
        // NullReferenceException in the handler that asked for it (#1258).
        if (Volatile.Read(ref _transport) is not { IsOpen: true } transport)
        {
            throw new WebSocketException(WebSocketError.InvalidState, "The connection went while its frame was made.");
        }

        if (_sendTimeout <= TimeSpan.Zero)
        {
            await transport.SendAsync(payload, _socketCt).ConfigureAwait(false);
            return;
        }

        var cts = SendTimeoutSource();
        cts.CancelAfter(_sendTimeout);
        try
        {
            await transport.SendAsync(payload, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException timedOut) when (!_socketCt.IsCancellationRequested)
        {
            // Ours, not the caller's: the send timed out rather than the session being torn down. Abort so
            // the receive loop unwinds, then report it as a transport failure — which is what it is, and
            // what every caller here already handles.
            RaskDiagnostics.Report(
                RaskLogLevel.Warning, "Rask.Live",
                $"Aborting a socket whose send did not complete within {_sendTimeout}. The client stopped "
                + "reading; its session is kept for the reconnect grace period.");
            transport.Record.Ended(ClosedBy.Timeout, "send timeout");
            transport.Abort();

            throw new WebSocketException(WebSocketError.ConnectionClosedPrematurely, "Send timed out.", timedOut);
        }
        finally
        {
            // Disarm the timer for the next send, however this one ended; a source that fired is replaced.
            if (!cts.TryReset())
            {
                cts.Dispose();
                _sendCts = null;
            }
        }
    }

    private Navigator? _navigator;

    // Whether a connection is open to send to. An address that could not be sent is kept, and the first render
    // that can be sent carries it, replacing the one the browser holds.
    private bool HasSomeoneToTell(ref string? historyUrl, ref bool replace)
    {
        if (Volatile.Read(ref _transport) is not { IsOpen: true })
        {
            _undeliveredAddress = historyUrl ?? _undeliveredAddress;
            return false;
        }

        if (_undeliveredAddress is { } undelivered)
        {
            _undeliveredAddress = null;
            if (historyUrl is null)
            {
                historyUrl = undelivered;
                replace = true;
            }
        }

        return true;
    }

    // The page outside the app (Go.Out) a hook sent the reader to while no connection was attached — a sign-in page
    // whose check outlasted the first response. The next connection loads it before anything else.
    private LeavingFor? _undeliveredExit;

    /// <summary>Keeps a page outside the app for the next connection to load: none is open to tell now.</summary>
    internal void LeaveOnAttach(LeavingFor exit) => Volatile.Write(ref _undeliveredExit, exit);

    /// <summary>The page outside the app no connection has been told to load yet, taken by the one that tells it.</summary>
    internal LeavingFor? TakeUndeliveredExit() => Interlocked.Exchange(ref _undeliveredExit, null);

    /// <summary>Puts back an exit taken and not told, unless a newer one has been kept since.</summary>
    internal void GiveBackUndeliveredExit(LeavingFor exit) => Interlocked.CompareExchange(ref _undeliveredExit, exit, null);

    // The address of a navigation made while no connection was attached — a page whose load outlasted the first
    // response and then sent the reader on. Only the session's own dispatches write it, one at a time.
    private string? _undeliveredAddress;

    /// <summary>
    ///     Whether the page just rendered navigated as it mounted or updated. Its frame is withheld — the reader
    ///     sees nothing of a page that sent them on — and the dispatch renders the destination instead.
    /// </summary>
    private bool RedirectPending => (_navigator ??= Services.GetRequiredService<Navigator>()).RedirectPending;

    // The navigate frames read and not yet started. While one is queued, nothing else of this session is sent.
    private readonly NavigationArrivals _arrivals = new();

    /// <summary>
    ///     Whether the last frame that carried a navigation was dropped for a newer one: the reader pressed
    ///     another link before its page was sent, so nothing of it is sent and nothing follows it.
    /// </summary>
    internal bool ArrivalSuperseded { get; private set; }

    /// <summary>A navigate frame was read, and waits its turn on the handler chain.</summary>
    internal void NavigationRead() => _arrivals.Read();

    /// <summary>The navigation read earliest takes its turn. False when a newer one is already waiting behind it.</summary>
    internal bool NavigationStarts() => _arrivals.Starts();

    protected override bool LeavingThePage() => RedirectPending;

    // midFlight: the repaint of a page whose handler is still working. That handler navigates on its own thread,
    // so the walk takes its turn with the navigation: made first, the page is the dispatch's to render and
    // nothing is walked here — a walk that saw the moved route would mount the destination with nobody waiting
    // for it. Null then.
    //
    // The page's turn first, then the navigator, as the handler takes them (PageTurn). A repaint whose turn does not come
    // is not made: the page would show half a change, and take what the handler has just raised with it — the render after
    // the handler draws it all. Unless a call waits to leave with it, whose answer the handler may be blocked on.
    private (ReadOnlyMemory<char> Html, FrameWriter? Frames)? RenderOnce(bool publishOnly, bool midFlight)
    {
        if (!midFlight)
        {
            return (RenderTreeToHtml(publishOnly, out var frames), frames);
        }

        var navigator = _navigator ??= Services.GetRequiredService<Navigator>();
        using var turn = PageTurn.Take(WhoseTurn, by: null, "a repaint");
        if (turn.Missed && !JsInvokes.HasPending)
        {
            RepaintOwed = true;
            return null;
        }

        lock (navigator.Moving)
        {
            return navigator.NavigationPending ? null : (RenderTreeToHtml(publishOnly, out var frames), frames);
        }
    }

    // The render a dispatch ends with, waiting for the reads the handler's change started: a child that loads
    // again in OnUpdated, a query whose key moved. One that started none is rendered once and sent at once.
    private async ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)?> RenderSettledAsync(bool publishOnly) =>
        await RenderInWavesAsync(publishOnly, HandlerBudget, _socketCt).ConfigureAwait(false);

    // One render, of the kind its frame calls for. A navigation's page is sent at once; its loads follow.
    private ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)?> RenderForAsync(
        bool publishOnly, bool settling, bool midFlight)
    {
        // A render that waited out the teardown has the render lock and no page: the tree is disposed and its
        // buffers are back in the pool, another session's by now.
        if (_disposed)
        {
            return default;
        }

        return settling && HandlerBudget > TimeSpan.Zero
            ? RenderSettledAsync(publishOnly)
            : RenderForWhoeverAsked(publishOnly, midFlight);
    }

    // At once where the page's turn is free. Where it is not, on a thread of its own: this one is the asker's — a service
    // raising its event inside a lock of its own, another page's hook saving — and the code whose turn it is may be waiting
    // for just what the asker holds.
    private ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)?> RenderForWhoeverAsked(bool publishOnly, bool midFlight) =>
        RendersHere(publishOnly, midFlight, out var rendered)
            ? new ValueTask<(ReadOnlyMemory<char>, FrameWriter?)?>(rendered)
            : RenderApartAsync(publishOnly, midFlight);

    private bool RendersHere(bool publishOnly, bool midFlight, out (ReadOnlyMemory<char> Html, FrameWriter? Frames)? rendered)
    {
        using var turn = PageTurn.TryTake(WhoseTurn, "a render");
        rendered = turn.Missed ? null : RenderOnce(publishOnly, midFlight);
        return !turn.Missed;
    }

    private async ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)?> RenderApartAsync(bool publishOnly, bool midFlight)
    {
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        return _disposed ? null : RenderOnce(publishOnly, midFlight);
    }

    // Whether a render now would reach nobody, or show a page the reader has already asked to leave.
    private bool NothingToSend(ref string? historyUrl, ref bool replace, AuthInstruction? auth, bool arriving)
    {
        if (arriving)
        {
            ArrivalSuperseded = false;
        }

        if (!HasSomeoneToTell(ref historyUrl, ref replace))
        {
            return true;
        }

        // A link pressed since is waiting its turn, and its page is the one the reader asked for: what this
        // render would show is on its way out, and whatever it carries besides rides that page's frame.
        // But for a call into the browser: the handler that made it is awaiting its answer, and the navigation
        // waits its turn BEHIND that handler — held back for the navigation's frame, the call was never sent,
        // the handler never finished and the link went unanswered. A frame that carries one goes now.
        if (auth is null && _arrivals.AnyQueued && !JsInvokes.HasPending)
        {
            ArrivalSuperseded = arriving;
            return true;
        }

        return false;
    }

    // Answers whether a frame went out: false when it was withheld, repeated the last one, or had no one to go to.
    // arriving: the frame carries a navigation, which a newer one queued behind it replaces.
    // settling: the frame ends a handler's dispatch, so it waits for the reads the handler started (RenderSettledAsync).
    // midFlight: the handler behind this repaint is still working, and may navigate beside it (RenderOnce).
    internal async Task<bool> RenderAndSendAsync(string? historyUrl, bool replace, AuthInstruction? auth = null,
        bool publishOnly = false, bool arriving = false, bool settling = false, bool midFlight = false)
    {
        if (NothingToSend(ref historyUrl, ref replace, auth, arriving))
        {
            return false;
        }

        using var work = EnterWorkScope();

        await _renderLock.WaitAsync(_socketCt).ConfigureAwait(false);
        try
        {
            ConsumeForcedResend();

            // Render + decide diff-vs-full + write the frame — shared with the WASM host (LiveSessionBase).
            var rendered = await RenderForAsync(publishOnly, settling, midFlight).ConfigureAwait(false);
            if (rendered is not var (html, frameWriter) || (auth is null && RedirectPending))
            {
                return false;
            }

            var download = ConsumeDownload();
            var jsInvokes = JsInvokes.Drain();

            if (RepeatsLastFrame(jsInvokes, historyUrl, auth, download))
            {
                return false;
            }

            var renderStarted = Stopwatch.GetTimestamp();
            var force = WriteFrame(html, frameWriter, download, jsInvokes, historyUrl, replace, auth, out var payloadBytes);
            var sent = await EmitAsync(force, jsInvokes, historyUrl).ConfigureAwait(false);
            if (sent)
            {
                RecordSent(renderStarted, payloadBytes);
            }

            return sent;
        }
        finally
        {
            _renderLock.Release();
        }
    }

    // Sends the frame just written. One the connection went under is kept for the next connection; any other failure
    // fails the calls it carried, which nothing would otherwise answer, and is the caller's.
    private async ValueTask<bool> EmitAsync(bool force, PendingJsInvoke[]? jsInvokes, string? historyUrl)
    {
        try
        {
            return await TryEmitFrameAsync(force).ConfigureAwait(false);
        }
        catch (Exception ex) when (ConnectionWentUnder(ex))
        {
            KeepForTheNextConnection(jsInvokes, historyUrl);
            return false;
        }
        catch (Exception ex) when (jsInvokes is not null)
        {
            // The queue was already drained, so any taskIds in this batch would otherwise hang their awaiting
            // Task<T> forever — the JS side never received the request, so no jsResult is coming back. Fail them
            // locally with the send error before letting the exception propagate so callers see a meaningful
            // JSException instead of an infinite await.
            FailPendingJsInvokes(jsInvokes, ex);
            throw;
        }
    }

    // The send failed because the connection went or closed under the render: what the reader has not been sent is
    // the next connection's to send, not an error of the handler that asked for it.
    private bool ConnectionWentUnder(Exception ex) =>
        ex is WebSocketException or IOException or OperationCanceledException or ObjectDisposedException
        && !_disposed
        && Volatile.Read(ref _transport) is not { IsOpen: true };

    // A frame that could not be sent is made again for the connection that attaches next, with the calls it carried
    // and the address it moved to: the reader is shown it then, as a render asked for while detached would be.
    private void KeepForTheNextConnection(PendingJsInvoke[]? jsInvokes, string? historyUrl)
    {
        if (jsInvokes is not null)
        {
            JsInvokes.PutBack(jsInvokes);
        }

        _undeliveredAddress = historyUrl ?? _undeliveredAddress;
        _renderRequestedWhileDetached = true;
        _forceResend = true;
    }

    // Consume a reconnect's resend request inside the lock that owns the dedup
    // baselines, so AttachSocket never has to touch them from another thread. Clearing
    // both forces this render past the HTML dedup (below) and the buffer dedup (line
    // ~530), guaranteeing the catch-up frame reaches the freshly attached socket.
    private void ConsumeForcedResend()
    {
        if (_forceResend)
        {
            _forceResend = false;
            ForgetWhatTheBrowserHas();
        }
    }

    // HTML-level dedup: when the rendered HTML matches the last sent (or the GET-seeded
    // baseline) and there's nothing out-of-band to flow, the payload would be byte-identical
    // to the last send — skip before building. Preserves JS-applied DOM state (hljs's `.hljs`
    // class) across noop publish-renders, and lets a fresh socket dedup against the GET HTML.
    // HasPendingDevError defeats this deliberately: a handler that threw and changed nothing
    // renders byte-identical HTML, so without it the overlay would never reach the browser in
    // exactly the simplest case — a click whose only effect was the exception.
    private bool RepeatsLastFrame(
        PendingJsInvoke[]? jsInvokes, string? historyUrl, AuthInstruction? auth, PendingDownload? download) =>
        jsInvokes is null
        && historyUrl is null && auth is null && download is null
        && !HasPendingDevError
        && _htmlBuffers.CurrentEqualsPrevious();

    // Writes the payload and answers whether it must be sent even when its bytes repeat the last frame.
    private bool WriteFrame(
        ReadOnlyMemory<char> html,
        FrameWriter? frameWriter,
        PendingDownload? download,
        PendingJsInvoke[]? jsInvokes,
        string? historyUrl,
        bool replace,
        AuthInstruction? auth,
        out int payloadBytes)
    {
        // Read before WritePayload consumes it — the byte-level dedup below needs to know too.
        var devErrorPending = HasPendingDevError;

        WritePayload(html, frameWriter, download, jsInvokes, historyUrl, replace,
            commitCache: true, auth, Id);

        // Emit via the shared double-buffered send (dedup + swap in LiveSessionBase). Force the
        // send when something out-of-band (navigation, auth, download) must flow even if the
        // rendered bytes are byte-identical to the previous frame — otherwise the dedup skips it.
        // Read BEFORE the emit: TryEmitFrameAsync swaps _writeBuffer with the previous-frame buffer
        // for the zero-copy dedup, so afterwards this field is the OTHER buffer and its count is the
        // reset one. Measuring it there silently records zero for every frame.
        payloadBytes = _writeBuffer.WrittenCount;

        return historyUrl is not null || auth is not null || download is not null || devErrorPending;
    }

    private void RecordSent(long renderStarted, int payloadBytes)
    {
        _htmlBuffers.Commit();
        BytesSent += payloadBytes;
        LastFrameWasDiff = WroteDiff;

        // Only when a frame actually went out. Recording a deduped render — one whose bytes
        // matched the last frame and was suppressed — would put a zero-byte sample in the payload
        // histogram and count work the client never saw, which is precisely the case these two
        // signals exist to distinguish from a real one.
        _metrics?.RecordRenderDuration(Stopwatch.GetElapsedTime(renderStarted).TotalMilliseconds);
        _metrics?.RecordPayloadBytes(payloadBytes);
    }

    /// <summary>
    ///     Dispatch-tail render that coalesces in-handler StateHasChanged calls. The first send carries the
    ///     captured navigation and auth state; if a StateHasChanged inside the dispatch set
    ///     <c>_pendingRenderInScope</c> (a <c>RouteState.Changed</c> subscriber on a layout above the Router, a
    ///     lifecycle hook that finished its await while the dispatch was still rendering, a followed source
    ///     raising its event from another thread), it renders again, up to twice. A request that lands after
    ///     that stays parked for the render the scope's end makes.
    /// </summary>
    /// <remarks>
    ///     The address is re-threaded into a rebuild only until a frame has carried it: a frame that was withheld
    ///     or repeated the last one took nothing to the browser, so the next one still owes it. Once it has gone
    ///     out, a rebuild whose HTML differs is a frame of its own, and repeating the address in it would push the
    ///     same history entry a second time — Back then lands on the page the reader is already on.
    /// </remarks>
    // settle: whether a render that carries no navigation waits for the reads it starts. False between two
    // events of a batch, where the handler that follows is what the reader is waiting for.
    internal async Task RenderAndSendCoalescingAsync(
        string? historyUrl, bool replace, AuthInstruction? auth = null, bool arriving = false, bool settle = true)
    {
        _pendingRenderInScope = false;
        _repaintedMidFlight = false;
        var addressed = await RenderAndSendAsync(
            historyUrl, replace, auth, arriving: arriving, settling: settle && auth is null && !arriving)
            .ConfigureAwait(false);
        if (auth is null && (RedirectPending || (arriving && ArrivalSuperseded)))
        {
            // The route moving asked for a render of its own; the caller's render of the destination is it.
            _pendingRenderInScope = false;
            return;
        }

        var budget = 2;
        while (_pendingRenderInScope && budget-- > 0)
        {
            _pendingRenderInScope = false;
            if (addressed)
            {
                await RenderAndSendAsync(null, false, auth).ConfigureAwait(false);
            }
            else
            {
                addressed = await RenderAndSendAsync(historyUrl, replace, auth).ConfigureAwait(false);
            }
        }

        // A request still parked here is past the budget, and is NOT dropped: the scope's end hands it to
        // DrainRenderRequestedAfterScope, which makes it a render of its own. Dropping it left the state last
        // written undrawn until the next event — three bursts of a followed source inside one dispatch, and the
        // reader looked at a page one render behind. The budget bounds what one dispatch renders while it holds
        // the session's lock; what comes without end after it is slowed and named by RenderPace.
    }

    // Synthesises a [taskId, false, error] reply for every drained invoke and feeds it
    // back into DotNetDispatcher.EndInvokeJS — same shape RaskEndpointExtensions.HandleJsResult
    // uses for an honest browser-supplied jsResult. Used when the WS send fails after the
    // queue is already cleared. Best-effort: a missing runtime / dispatcher throw means we
    // log and move on; the original send exception is the meaningful one for the caller, so
    // a fault in here must never mask it (the catch re-establishes that contract — without it
    // a throwing Fail would propagate from RenderAndSendAsync in place of the send error, and
    // the awaiting Task<T> the Fail was meant to complete would still hang).
    private void FailPendingJsInvokes(PendingJsInvoke[] invokes, Exception cause)
    {
        try
        {
            if (Services.GetService<RaskJSRuntime>() is { } runtime)
            {
                foreach (var invoke in invokes)
                {
                    Asked.Answered(invoke.TaskId);
                }

                LiveJsInvokeQueue.Fail(runtime, invokes,
                    string.IsNullOrEmpty(cause.Message)
                        ? "Rask: WebSocket send failed before JS invoke could be dispatched"
                        : cause.Message);
            }
        }
        catch (Exception failEx)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error, "Rask.Live",
                $"[Rask.LiveSession] Failed to fault {invokes.Length} pending JS invoke(s) for " +
                $"session {Id} after a send error", failEx);
        }
    }
}
