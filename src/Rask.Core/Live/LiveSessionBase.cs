using System.Buffers;
using System.Reflection.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Diagnostics;
using Rask.Core.Routing;

namespace Rask.Core.Live;

// The transport-independent half of a live session, shared by Rask.Server's LiveSession (WebSocket)
// and Rask.Wasm's WasmLiveSession (in-process JSImport). It owns the render→payload pipeline both
// hosts run identically: render the component tree (capturing the diff frame stream), then decide
// diff-vs-full and write the frame into WriteBuffer. The hosts keep what genuinely differs — their
// transport (WS push vs ApplyRender), their locking, reconnect/dispatch lifecycle, and the dedup
// strategy around the send (Server double-buffers; WASM returns a byte[] each frame).
internal abstract partial class LiveSessionBase : IRenderHandle, ILiveJsHost, ILiveEventHost, IDisposable
{
    // Pooled across the session lifetime; ResetWrittenCount between frames keeps the rented backing
    // array hot. Non-readonly: TryEmitFrameAsync swaps it with the previous-frame buffer for zero-copy dedup.
    //
    // Sized on demand rather than pre-sized: this is retained per session, and the first payload grows it
    // to the page's real size regardless, so a fixed pre-size only ever mattered for pages small enough
    // not to need it — while costing every concurrent session, including the ones that never send a frame.
    protected ArrayBufferWriter<byte> _writeBuffer = new();

    // The buffer holding the last frame we sent — the double-buffer dedup baseline. TryEmitFrameAsync
    // swaps it with _writeBuffer after each send, so neither the baseline nor the emit copies a byte[].
    protected ArrayBufferWriter<byte>? _lastSentBuffer;

    // Diff-codec state, lazily allocated only when DiffMode opts in — the DisabledFull path pays
    // nothing for these.
    protected List<EditOp>? _diffOps;
    protected SessionRenderCache? _renderCache;

    // Double-buffered rendered-page chars: the current render + the last-applied baseline. Backs the
    // noop-render dedup (suppresses re-morphing identical HTML, which would strip JS-applied DOM state
    // like hljs's `.hljs` class) and the diff-vs-full head-compare, both read-only over the chars — so
    // the page is rendered into a reused buffer instead of a fresh per-update string. Committed (swapped)
    // by the hosts only when a frame is actually sent, mirroring _writeBuffer/_lastSentBuffer.
    protected readonly RenderedHtmlBuffers _htmlBuffers = new();

    /// <summary>
    ///     Tears the session down. Each host owns the order — the Server host returns <see cref="_htmlBuffers" />
    ///     to the pool inside its render lock, so a racing render cannot write into an array another session owns.
    /// </summary>
    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    /// <summary>The host's teardown; <paramref name="disposing" /> is always true — sessions have no finalizer.</summary>
    /// <param name="disposing">Whether this is an explicit <see cref="Dispose()" />.</param>
    protected abstract void Dispose(bool disposing);

    // Set when an in-handler StateHasChanged lands mid-dispatch (InHandlerScope=true); the coalescing
    // loop reads and clears it to rebuild the payload before releasing the dispatch lock.
    //
    // With InHandlerScope, a handoff between two threads: a server session's background request (a timer, a query or
    // subscription value landing) sets this flag and re-reads the scope (LeaveRenderToTheScope); the dispatch clears
    // the scope and re-reads this flag (DrainRenderRequestedAfterScope). The render is lost only if BOTH reads miss the
    // other side's write. Volatile does not rule that out: it orders loads after loads and stores after stores, but a
    // store followed by a load of another field may still be reordered (on x86 too, through the store buffer). So each
    // side puts a full fence between its write and its read, and then at least one of them sees the other's write.
    protected volatile bool _pendingRenderInScope;

    /// <summary>
    ///     Leaves a render to the scope that holds the session, and says whether one still does. False: the scope
    ///     ended in between and will not look at the flag again, so the caller renders itself.
    /// </summary>
    protected bool LeaveRenderToTheScope()
    {
        _pendingRenderInScope = true;
        Interlocked.MemoryBarrier();
        return InHandlerScope;
    }

    // The wire-payload shape for THIS session, snapshotted from the host's RaskLiveOptions at
    // construction and read on the render hot path (RenderTreeToHtml / WritePayload) instead of the
    // former process-global LiveOptions.DiffMode static. Per-session so two hosts in one process — and
    // parallel tests — each render in their own mode instead of racing a shared mutable static. Mirrors
    // the per-host RaskServerLimits pattern.
    protected LiveDiffMode DiffMode { get; }

    // The render engine, surfaced to components (Component.HostEngine → LiveRenderContext → here). The
    // IRenderHandle member forwards to a protected virtual so the per-host sessions override with plain
    // virtual dispatch. The base default describes the server host; WasmLiveSession sets Wasm. Constant for
    // the session lifetime.
    RenderEngine IRenderHandle.Engine => EngineCore;

    protected virtual RenderEngine EngineCore => RenderEngine.Server;

    // Whether this session's host runs in Development — its own host's answer, asked once, never another's.
    private bool? _isDevelopment;

    internal bool IsDevelopment => _isDevelopment ??= HostMode.Of(Services) == true;

    bool IRenderHandle.IsDevelopment => IsDevelopment;

    bool IRenderHandle.EventsWaiting => EventsWaitingCore;

    // A single-threaded host (WASM) runs each event as it comes; the Server session has a handler line to wait in.
    protected virtual bool EventsWaitingCore => false;

    void IRenderHandle.RunInOrder(Func<Task> work) => RunInOrderCore(work);

    // A single-threaded host (WASM) has nothing to order against; the Server session queues on its handler chain.
    protected virtual void RunInOrderCore(Func<Task> work) => _ = work();

    bool IRenderHandle.TryNavigate(Action navigate) => TryNavigateCore(navigate);

    // Each host makes the navigation the way it makes one a link asked for; a session with no host cannot.
    protected virtual bool TryNavigateCore(Action navigate) => false;

    // How Rask DevTools names this session in its feed. Null on a host that has only one session per
    // process (WASM); the Server session answers with its id. A virtual rather than a type test in the
    // devtools, so that package needs no reference to Rask.Server.
    internal virtual string? DevToolsSessionId => null;

    // The gate this session's render walks run under, so Rask DevTools can read what the last walk left behind from
    // another thread without reading it halfway through the next. Null where no such gate exists.
    internal virtual SemaphoreSlim? DevToolsRenderGate => null;

    // The session's culture, read by LiveRenderContext at the top of every render walk. Resolved once in
    // the constructor rather than per walk: the service is scoped to this session, so the instance never
    // changes — only the culture inside it does.
    System.Globalization.CultureInfo IRenderHandle.Culture =>
        _culture?.Culture ?? _appCulture ?? System.Globalization.CultureInfo.CurrentCulture;

    System.Globalization.CultureInfo IRenderHandle.UICulture =>
        _culture?.UICulture ?? _appCulture ?? System.Globalization.CultureInfo.CurrentUICulture;

    // Only once the app has actually named a language. An unconfigured culture service reports no
    // supported cultures and sits on the invariant culture, which is not a document language.
    bool IRenderHandle.HasCulture => _culture is { Supported.Count: > 0 };

    // Called at the very start of each render walk (before the tree is serialized). Base is a no-op.
    protected virtual void OnBeforeRenderWalk() { }

    // A language switch has to repaint everything, so the whole tree is marked dirty before re-rendering.
    //
    // Belt AND braces, deliberately. Reading Component.Culture already marks that component as depending
    // on ambient state, which alone would invalidate its cache entry — but only for components that read
    // culture THROUGH Rask. A component formatting with CultureInfo.CurrentCulture directly is invisible
    // to that marking and would otherwise keep serving a cached subtree in the previous language.
    private void OnCultureChanged(object? sender, EventArgs e)
    {
        Component.MarkSubtreeDirtyInternal(View);
        _ = RequestRender();
    }

    // Unhooks the culture subscription. Called by each host's Dispose: the service outlives a
    // per-session tree on WASM (where it is a singleton), so leaving the handler attached would keep a
    // disposed session's tree reachable and re-render it.
    protected void DetachCulture()
    {
        // With the session goes what its controls chose and never wrote.
        _pendingBinds?.Drop();

        if (_culture is not null)
        {
            _culture.Changed -= OnCultureChanged;
        }
    }

    // The session's culture service, or null when the app configured no cultures. Held so the session
    // can unsubscribe on dispose, and so the render walk never pays a service resolution.
    private readonly Globalization.IRaskCulture? _culture;

    // The language of a host that names none to choose from: the page's for as long as it is open, whatever host starts
    // beside it and sets the process's default culture. Null for a session with no host, which is in its caller's.
    private readonly System.Globalization.CultureInfo? _appCulture;

    // Entered around this session's work so ambient state follows its flow — the tenant of the signed-in
    // user, and the session's data scope. Optional and held per session: the render path resolves nothing,
    // and a host that registers none pays one null check.
    private readonly ISessionWorkScope? _workScope;

    protected LiveSessionBase(Component view, IServiceProvider services, LiveDiffMode diffMode)
    {
        View = view;
        Services = services;
        DiffMode = diffMode;
        view.RenderHandle = this;
        _workScope = services.GetService<ISessionWorkScope>();

        // Who the session works for as it begins — in an app, nobody explicit: its scope's principal decides. Every
        // render it is asked for is made for this, never for the flow that asked (SpawnedWork.StartFor).
        _who = SpawnedWork.Who?.Invoke();
        _clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
        _pace = new RenderPace(_clock, services);
        _turn = new PageTurn(services);
        _turn.Precedes(_treeGate, "the page's tree");
        if (services.GetService(typeof(Navigator)) is Navigator navigator)
        {
            navigator.TakesTurnsOn(_turn);
        }

        // Asked of the host, never of the process: whether some other host in it names languages says nothing of this one.
        var hostCulture = Globalization.HostCulture.Of(services);
        _appCulture = hostCulture?.App;
        if (hostCulture?.Visitor is { } culture)
        {
            _culture = culture;
            _culture.Changed += OnCultureChanged;
        }

        // RootErrorBoundary wraps the user's App; forward the handle to the inner so its
        // StateHasChanged() reaches the session even before the first GetOrCreate would attach it.
        if (view is RootErrorBoundary root)
        {
            root.Inner.RenderHandle = this;
        }

        // Track this session for C# Hot Reload re-render ONLY under `dotnet watch`
        // (MetadataUpdater.IsSupported is a feature switch: false — and constant-folded to dead code the
        // trimmer removes — in a normal/published run). So production pays nothing and the registry never
        // accumulates.
        if (MetadataUpdater.IsSupported)
        {
            RegisterForHotReload();
        }
    }

    // Live sessions tracked weakly so a component-code edit under `dotnet watch` can re-render them; weak
    // refs mean tracking never keeps a session (its DI scope, tree) alive past its normal lifetime, so no
    // explicit unregister is needed — dead entries are pruned while enumerating.
    private static readonly Lock _hotReloadLock = new();
    private static readonly List<WeakReference<LiveSessionBase>> _hotReloadSessions = new();

    // Internal (not ctor-inlined) so tests can register a session without depending on the
    // MetadataUpdater.IsSupported feature switch being on in the test host.
    internal void RegisterForHotReload()
    {
        lock (_hotReloadLock)
        {
            _hotReloadSessions.Add(new WeakReference<LiveSessionBase>(this));
        }
    }

    /// <summary>
    ///     Re-render every tracked live session after a C# Hot Reload apply. Marks each session's whole
    ///     component tree dirty — not just instances of the types the runtime reported as updated, since
    ///     an edit to a helper/static a component calls wouldn't show up there — so every component
    ///     re-executes <c>Render()</c> against the freshly-applied IL, then requests a normal render (a
    ///     diff frame ships over the existing transport). Best-effort and never throws: a faulting session
    ///     is skipped so one bad tree can't stop the rest.
    ///     <para>
    ///         Awaiting the returned task is what lets the coordinator announce "hot reload applied" only
    ///         after the DOM has actually been updated. Only invoked from <c>RaskHotReload</c> under
    ///         <c>dotnet watch</c>.
    ///     </para>
    /// </summary>
    /// <summary>
    ///     Repaints every live session after a hot-reload edit. Returns <c>false</c> when at least one
    ///     session failed to repaint.
    /// </summary>
    /// <remarks>
    ///     Hot reload must never throw — a faulting session cannot be allowed to take down the reload for
    ///     every other one — so a fault is caught per session. But swallowing it and reporting success up
    ///     the stack is what made the coordinator announce "Hot reload applied" for an edit that never
    ///     reached the page: the developer got the green pill while the browser still showed the previous
    ///     render, with the only evidence on the server's stderr (#603). Caught, and reported.
    /// </remarks>
    internal static async Task<bool> RerenderAllForHotReloadAsync()
    {
        List<LiveSessionBase> alive = new();
        lock (_hotReloadLock)
        {
            for (var i = _hotReloadSessions.Count - 1; i >= 0; i--)
            {
                if (_hotReloadSessions[i].TryGetTarget(out var session))
                {
                    alive.Add(session);
                }
                else
                {
                    _hotReloadSessions.RemoveAt(i); // prune a collected session
                }
            }
        }

        var allRepainted = true;
        foreach (var session in alive)
        {
            try
            {
                Component.MarkSubtreeDirtyInternal(session.View);
                await session.RequestRender().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Skip the session — one faulting tree must not stop the others repainting — but say so,
                // and remember it, so the caller does not announce a success that did not happen.
                allRepainted = false;
                RaskDiagnostics.Report(
                    RaskLogLevel.Error,
                    "Rask.HotReload",
                    "A live session failed to repaint after a hot-reload edit; its page still shows the "
                    + "previous render. Reload it to pick the edit up.",
                    ex);
            }
        }

        return allRepainted;
    }

    public Component View { get; }

    // What this session's controls chose and the model has not been told yet (Forms/PendingBinds).
    private Forms.PendingBinds? _pendingBinds;

    Forms.PendingBinds? IRenderHandle.PendingBinds => _pendingBinds ??= new Forms.PendingBinds(View);

    // What the browser last sent for this session's fields (Forms/HeardValues).
    private Forms.HeardValues? _heard;

    Forms.HeardValues? IRenderHandle.HeardValues => _heard ??= new Forms.HeardValues();

    /// <summary>
    ///     Whether the last render actually mounted <paramref name="pageType" />.
    /// </summary>
    /// <remarks>
    ///     The route table alone cannot answer "is the user looking at the not-found page". An app
    ///     whose root renders directly still resolves a route — the fallback is always registered —
    ///     but mounts no <c>Router</c>, so the resolved chain is never rendered and the URL is
    ///     incidental. Asking what the walk actually mounted distinguishes the two without the host
    ///     having to guess whether the app routes: the not-found page is in this set only when the
    ///     user is genuinely looking at it.
    ///     <para>
    ///         Reads the root's per-render mounted-type set, which is cleared at the top of every
    ///         walk and populated unconditionally as components mount, so it describes the render
    ///         whose HTML is about to be served.
    ///     </para>
    /// </remarks>
    internal bool LastRenderMounted(Type pageType) =>
        View.MountedTypeInLastRender(pageType);
    public IServiceProvider Services { get; }

    /// <summary>
    ///     Makes this session's services ambient for the duration of the returned scope.
    /// </summary>
    /// <remarks>
    ///     Every path that runs work for this session brackets itself with this, on both hosts: the render
    ///     entry points and the handler dispatch. Miss one and anything reading ambient session state is wrong
    ///     on that path alone; wrap something that outlives the work and it bleeds into the next session, which
    ///     for a tenant filter means reading somebody else's rows. Nesting is fine — a dispatch renders, so
    ///     this is entered inside itself, and each disposal restores exactly what it replaced.
    ///     It also makes the work the session's own (<see cref="SpawnedWork.ActAs" />): whatever tenant scope or user the
    ///     flow carried in — a job's <c>Tenant.Across()</c> that published the event, a handler's <c>Tenant.Use(other)</c>
    ///     around the render — is set aside for who the session began as, so a page never reads as anyone else.
    /// </remarks>
    internal IDisposable? EnterWorkScope()
    {
        var acting = SpawnedWork.ActAs?.Invoke(_who);
        IDisposable? scope;
        try
        {
            scope = _workScope?.Enter(EventServices);
        }
        catch
        {
            acting?.Dispose();
            throw;
        }

        return acting is null ? scope : new SessionWork(acting, scope);
    }

    // Who the session is, then its services, closed in the reverse order.
    private sealed class SessionWork(IDisposable acting, IDisposable? scope) : IDisposable
    {
        public void Dispose()
        {
            scope?.Dispose();
            acting.Dispose();
        }
    }

    // Null until something asks for the event's services, and for a host that registered no catalog (a bare test
    // store), where the session's own services answer for every event, as they always did.
    private EventServices? _eventServices;
    private bool _eventServicesResolved;

    /// <summary>
    ///     The services of the event in progress: the app's scoped services fresh for each event, in a scope opened
    ///     on first use and disposed as the event ends; the framework's from the session.
    /// </summary>
    /// <remarks>What is ambient while an event runs — a handler, a render, a navigation — and never what a component is built with: a component outlives every event.</remarks>
    internal IServiceProvider EventServices
    {
        get
        {
            if (!_eventServicesResolved)
            {
                _eventServices = Services.GetService<EventScopeCatalog>() is { } catalog
                                 && Services.GetService<IServiceScopeFactory>() is { } scopes
                    ? new EventServices(this, catalog, scopes)
                    : null;
                _eventServicesResolved = true;
            }

            return (IServiceProvider?)_eventServices ?? Services;
        }
    }

    /// <summary>The scope the event in progress has opened, or null — for tests.</summary>
    internal IServiceProvider? OpenedEventScope => _eventServices?.Opened;

    /// <summary>
    ///     Makes a scope just opened for an event this session's: the services that are the session's
    ///     (<see cref="SessionScoped" />) are answered there with its own instances — its user as revalidated for this
    ///     event, its connection, its route.
    /// </summary>
    /// <param name="eventScope">The event's own services.</param>
    internal void SeedEventScope(IServiceProvider eventScope)
    {
        if (eventScope.GetService<EventScopeLink>() is { } link)
        {
            link.Session = Services;
        }
    }

    // The published events this session's components are still to handle (LiveListeners): made on the first one, so a
    // session no event reaches pays nothing for them.
    private LiveDeliveries? _deliveries;

    private LiveDeliveries Deliveries
    {
        get
        {
            if (Volatile.Read(ref _deliveries) is { } deliveries)
            {
                return deliveries;
            }

            var made = new LiveDeliveries(this);
            return Interlocked.CompareExchange(ref _deliveries, made, null) ?? made;
        }
    }

    /// <summary>
    ///     Hands <paramref name="e" /> to <paramref name="listener" />, mounted in this session, as an event of the
    ///     session's own: in order behind what it is doing, under its lock, with the event's services, and drawn by its
    ///     batch's one render (<see cref="LiveDeliveries" />).
    /// </summary>
    /// <remarks>
    ///     Queued in the order published, and run in none of the publisher's flow: a job publishes from inside the
    ///     tenant its row recorded (<c>Tenant.Use</c>) and as the user who enqueued it (<c>Current.UseUser</c>), and
    ///     every <see cref="AsyncLocal{T}" /> it holds wins over what this session's own scope says. Inherited, a page of
    ///     one tenant drew another tenant's rows. Started bare, the delivery sees what any work of the session's own
    ///     sees: its scope (<see cref="EnterWorkScope" />), its user and the tenant they belong to.
    ///     <para>
    ///         Never queued with the reader's events: each batch takes the session's lock for its handlers and its render,
    ///         so a press waits at most for the batch in progress (queued with the presses, a page whose
    ///         listeners re-rendered it several times a second started a press 17-44 s late, behind every delivery and its
    ///         render).
    ///     </para>
    /// </remarks>
    internal void DeliverLiveEvent(Component listener, Func<object, object, Task> handle, object e)
    {
        if (ExecutionContext.IsFlowSuppressed())
        {
            Deliveries.Enqueue(listener, handle, e);
            return;
        }

        using (ExecutionContext.SuppressFlow())
        {
            Deliveries.Enqueue(listener, handle, e);
        }
    }

    /// <summary>Completes once every published event queued for this session so far has been delivered.</summary>
    internal Task LiveEventsDelivered => Volatile.Read(ref _deliveries)?.Delivered ?? Task.CompletedTask;

    /// <summary>A batch of published events is being handled: a query they outdate is read once its handlers are done.</summary>
    internal bool HandlingLiveEvents => Volatile.Read(ref _deliveries) is { Handling: true };

    /// <summary>Reads <paramref name="query" /> once the batch of published events in progress has been handled.</summary>
    internal void OweReadAfterLiveEvents(Querying.ILiveQuery query) => Deliveries.OweRead(query);

    /// <summary>Runs a batch of deliveries as one event of this session (<see cref="RunAsEventAsync" />).</summary>
    internal Task RunDeliveriesAsync(Func<Task> batch) => RunAsEventAsync(batch);

    // What LiveListeners and LiveDeliveries hand a page's published events through (ILiveEventHost): this session's own.
    IServiceProvider ILiveEventHost.EventServices => EventServices;

    bool ILiveEventHost.ReaderEventsQueued => ReaderEventsQueued;

    bool ILiveEventHost.HandlingLiveEvents => HandlingLiveEvents;

    void ILiveEventHost.DeliverLiveEvent(Component listener, Func<object, object, Task> handle, object e) =>
        DeliverLiveEvent(listener, handle, e);

    void ILiveEventHost.OweReadAfterLiveEvents(Querying.ILiveQuery query) => OweReadAfterLiveEvents(query);

    Task ILiveEventHost.RunDeliveriesAsync(Func<Task> batch) => RunDeliveriesAsync(batch);

    void ILiveEventHost.EndEvent() => EndEvent();

    bool ILiveEventHost.ListenerStaysThroughRender(Component listener) => ListenerStaysThroughRender(listener);

    /// <summary>The reader's own events wait for the session's lock: a batch of deliveries ends early for them.</summary>
    internal bool ReaderEventsQueued => ReaderEventsQueuedCore;

    // A host whose reader's events never wait behind a delivery's lock (WASM runs each as it comes) says no.
    protected virtual bool ReaderEventsQueuedCore => false;

    /// <summary>
    ///     Runs <paramref name="work" /> as an event of this session — under its lock, then one render. A host without
    ///     a lock of its own runs it and renders.
    /// </summary>
    protected virtual async Task RunAsEventAsync(Func<Task> work)
    {
        await work().ConfigureAwait(false);
        await RequestRender().ConfigureAwait(false);
    }

    /// <summary>
    ///     Ends the event in progress: the scope it opened is disposed once the hooks it started and the reads its page
    ///     left behind are done.
    /// </summary>
    internal void EndEvent()
    {
        if (_eventServices is { } events)
        {
            events.Close(Interlocked.Exchange(ref _readsStillRunning, null));
        }
    }

    /// <summary>The session has ended: every event's scope is disposed, whatever its hooks are still doing.</summary>
    protected void EndEvents() => _eventServices?.EndAll();

    /// <summary>Completes once every command this session's events sent has run to its end.</summary>
    internal Task CommandsSending => _eventServices?.Sending ?? Task.CompletedTask;

    /// <summary>
    ///     Keeps <paramref name="owner" />'s part of the event in progress, and the scope it has or will open, until
    ///     <paramref name="hook" /> — started by <paramref name="render" /> under <paramref name="context" /> — is done.
    /// </summary>
    internal void HoldEvent(Task hook, Component owner, LiveRenderContext render, LifecycleSyncContext context)
    {
        if (EventServices is EventServices events)
        {
            events.Hold(hook, owner, render, context);
        }
    }

    // Pending IJSRuntime calls, drained into each frame's jsInvokes and dispatched client-side after
    // applyDiff (post-commit ordering). Shared queue type so both hosts order interop identically.
    public LiveJsInvokeQueue JsInvokes { get; } = new();

    // Plain instance bool, NOT AsyncLocal: the dispatch lock is owned by the session as a whole, not
    // by any one async chain. AsyncLocal would flow into Timer/Task captures created during a render
    // and later report InHandlerScope=true forever, stranding background StateHasChanged calls.
    public bool InHandlerScope
    {
        get => _inHandlerScope;
        set
        {
            _inHandlerScope = value;
            _startingReads = false;
            if (value)
            {
                // Where the scope starts: the quiet that ends a row of renders is measured up to here (RenderPace).
                _pace.Began();
                _pace.AskedFromOutside();
                return;
            }

            // Every host clears it as the event that set it ends, after its last render: that is where the
            // event's scope goes.
            EndEvent();
        }
    }

    // Volatile for the handoff described at _pendingRenderInScope.
    private volatile bool _inHandlerScope;

    // What has the session only starts the reads a save asked for (EnterReads): no handler, and nothing is being drawn.
    private volatile bool _startingReads;

    /// <summary>
    ///     Enters the scope for a render the page was asked for, not for an event: as <see cref="InHandlerScope" />, but the
    ///     row of renders it may belong to goes on (<see cref="RenderPace.AskedFromOutside" />).
    /// </summary>
    protected void EnterRequestedRender()
    {
        _inHandlerScope = true;
        _pace.Began();
    }

    /// <summary>Enters the scope in which the reads a save asked for are started (<see cref="RunReadsAsync" />).</summary>
    protected void EnterReads()
    {
        _startingReads = true;
        EnterRequestedRender();
    }

    /// <summary>
    ///     Whether a render asked for outside any scope is not to be made now: the page has been asking for its own renders
    ///     without end, so this one is folded into the render that waits out the pause, or — once the page is left as it
    ///     stands — waits for an event. Asked by a host before it takes its lock.
    /// </summary>
    protected bool RenderIsHeldBack()
    {
        switch (_pace.Ask(DevToolsSessionId))
        {
            case RenderPace.Turn.Now:
                return false;
            case RenderPace.Turn.AfterAPause:
                _ = RenderAfterAPauseAsync();
                return true;
            default:
                return true;
        }
    }

    /// <summary>A walk of the page begins: what a row of renders is counted in.</summary>
    protected void PageIsWalked() => _pace.WalkStarts();

    // Every render is the session's, never the work that asked for it: a StateHasChanged said inside a Db.Transaction
    // must not render, and read, on that transaction's connection (SpawnedWork).
    // Nor the asker's tenant or user: a save in a job's Tenant.Use(other) or Tenant.Across() outdates this session's
    // queries from that job's flow, and a render made there read the other tenant's rows into this page.
    public Task RequestRender() =>
        SpawnedWork.StartFor(_who, static session => session.RequestRenderInternalAsync(false), this);

    public Task RequestPublishRender() =>
        SpawnedWork.StartFor(_who, static session => session.RequestRenderInternalAsync(true), this);

    // Who the session works for, as it began (SpawnedWork.Who): what each render it is asked for is made for.
    private readonly object? _who;

    // A StateHasChanged that lands while the scope is held and is not drawn inside it: after the coalescing loop has
    // settled — during the noop guard, the frame emit, the commit — or past the loop's budget. The in-scope branch
    // parks it in _pendingRenderInScope, and the NEXT dispatch's loop opens by clearing the flag, so left there it was
    // discarded, not deferred (#986). This is the dispatch side of that handoff, run after the scope is cleared: the
    // request becomes a render of its own, so the state last written is never left undrawn.
    //
    // A PUBLISH render, not a plain one: a plain render bypasses the noop guard and pushes the frame even when the
    // HTML is byte-identical, forcing the client to morph identical markup and stripping DOM state JS applied since
    // the last frame. It also fires no OnRendered on a component that has rendered before, which is what ends a
    // component that asks for a render from every OnRendered; one that asks from every Render is slowed by RenderPace.
    //
    // afterRequestedRender: the scope that ended was itself a render made for a request, not an event's dispatch —
    // what RenderPace counts a row of.
    internal Task DrainRenderRequestedAfterScope(bool afterRequestedRender = false)
    {
        // Between the scope's clearing and this read: the other half of the handoff at _pendingRenderInScope.
        Interlocked.MemoryBarrier();
        if (!_pendingRenderInScope)
        {
            _pace.LeftNothing();
            return Task.CompletedTask;
        }

        _pendingRenderInScope = false;
        return _pace.Next(DevToolsSessionId, afterRequestedRender) switch
        {
            RenderPace.Turn.Now => RequestPublishRender(),
            RenderPace.Turn.AfterAPause => RenderAfterAPauseAsync(),
            _ => Task.CompletedTask,
        };
    }

    // How the renders made after a scope, for requests it left undrawn, are spaced once they come without end, on
    // the session's clock.
    private readonly RenderPace _pace;
    private readonly TimeProvider _clock;

    private async Task RenderAfterAPauseAsync()
    {
        // Ended early by the page's teardown, after which the request below finds nobody to render for.
        await Task.Delay(RenderPace.Pause, _clock, View.LifetimeTokenInternal).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // Before the render: whatever asks from here on is drawn by a render of its own.
        _pace.PauseOver();
        await RequestPublishRender().ConfigureAwait(false);
    }

    void IRenderHandle.Asked(Component by, bool saved)
    {
        // Asked for by the walk itself — from a Render, or a hook before its first await —, it is a render of that walk's
        // making; asked for in so many words by a hook that has awaited, of the one that started the hook. Anything else is
        // from outside the page's own renders, another page's walk or hook among it: what is saved there asks here, on its
        // thread.
        var walk = LiveRenderContext.CurrentSync;
        if (walk is not null && (walk.Handle is null || ReferenceEquals(walk.Handle, this)))
        {
            _pace.AskedAfter(_pace.Depth);
            saved = false;
        }
        else if (walk is null && HookOfThisPage is { } hook)
        {
            _pace.AskedAfter(hook.Depth, hook.Polls());
            saved = false;
        }
        else
        {
            _pace.AskedFromOutside();
        }

        _pace.Asked(by, saved);
    }

    // The hook of this page's whose continuation is running, or null: another page's hook is as far outside as its handler.
    private IHookContext? HookOfThisPage =>
        SynchronizationContext.Current is IHookContext hook && (hook.Turn is null || ReferenceEquals(hook.Turn, _turn)) ? hook : null;

    // A walk's, a handler's or a hook's between two awaits, or a form's check: one at a time (PageTurn).
    private readonly PageTurn _turn;

    PageTurn? IRenderHandle.Turn => _turn;

    /// <summary>Whose turn it is on this page.</summary>
    private protected PageTurn WhoseTurn => _turn;

    bool IRenderHandle.RepaintOwed => RepaintOwed;

    /// <summary>Whether the last repaint of a handler at work drew nothing, the handler never giving it a turn.</summary>
    private protected bool RepaintOwed
    {
        get => Volatile.Read(ref _repaintOwed);
        set => Volatile.Write(ref _repaintOwed, value);
    }

    private bool _repaintOwed;

    // The last walk's, for the next one as deep: most are the first of their row.
    private RenderedHooksContext? _renderedHooks;

    SynchronizationContext? IRenderHandle.RenderedHooks
    {
        get
        {
            var depth = _pace.Depth;
            if (_renderedHooks is not { } kept || kept.Depth != depth)
            {
                kept = new RenderedHooksContext(_turn, depth);
                _renderedHooks = kept;
            }

            return kept;
        }
    }

    int IRenderHandle.RendersInARow => _pace.Depth;

    void IRenderHandle.AskedAfter(Component by, IHookContext hook)
    {
        _pace.AskedAfter(hook.Depth, hook.Polls());
        _pace.Asked(by);
    }

    /// <summary>
    ///     Set while a batch of events is being handled and one of them has changed the page without rendering it:
    ///     the render after the batch's last event is the one that shows it. Cleared by any walk of the tree.
    /// </summary>
    internal bool RenderOwed { get; private set; }

    /// <summary>Leaves a handler's render to the one after its batch's last event.</summary>
    /// <remarks>
    ///     A <c>StateHasChanged</c> the handler made asked for a render of its own once the scope ends. That render
    ///     is the owed one, so the request is taken back rather than answered twice.
    /// </remarks>
    internal void OweRender()
    {
        RenderOwed = true;
        _pendingRenderInScope = false;
    }

    /// <summary>Ends a batch: nothing is owed past it, even where its last render was handed to another page.</summary>
    internal void EndBatch() => RenderOwed = false;

    // The tree as last rendered, child to parent. Built for the first event of a batch that asks, and dropped by
    // the next walk, which is the only thing that changes it.
    private Dictionary<Component, Component>? _parents;
    private bool _parentsMapped;

    /// <summary>
    ///     Whether the handler <paramref name="id" /> names may run ahead of the render its batch owes — see
    ///     <see cref="Component.HandlerOutlivesRender(string, System.Text.Json.JsonElement, Dictionary{Component, Component})" />. When it may not, the host renders first.
    /// </summary>
    internal bool HandlerOutlivesRender(string id, System.Text.Json.JsonElement sent)
    {
        lock (_treeGate)
        {
            return View.HandlerOutlivesRender(id, sent, Parents());
        }
    }

    /// <summary>
    ///     Whether <paramref name="listener" /> is sure to be on the page after the render the batch of published events
    ///     in progress owes — see <see cref="Component.StaysThroughRender" />. When it may not be, the batch ends and
    ///     the render decides.
    /// </summary>
    internal bool ListenerStaysThroughRender(Component listener)
    {
        lock (_treeGate)
        {
            return View.StaysThroughRender(listener, Parents());
        }
    }

    // Asked, and its answer read, holding the tree (_treeGate): a repaint on another thread drops this map as it begins
    // (RenderOwedIsThisWalk). It is asked what will stand after the render the batch owes, and a walk under way is that
    // render — so unlike a write, which asks what its reader has before them (Component.MapParents), it waits for the walk
    // and is answered by the page it made, whose dirty marks it reads as well.
    private Dictionary<Component, Component> Parents()
    {
        _parents ??= new Dictionary<Component, Component>(ReferenceEqualityComparer.Instance);
        if (!_parentsMapped)
        {
            View.MapParents(_parents);
            _parentsMapped = true;
        }

        return _parents;
    }

    // A walk shows everything the handlers before it did, and may mount or remove anything.
    private void RenderOwedIsThisWalk()
    {
        RenderOwed = false;
        if (_parentsMapped)
        {
            _parents!.Clear();
            _parentsMapped = false;
        }
    }

    // A handler's repaint runs while the handler's work is still open, and is asked for from its continuations' flow —
    // inside whatever scope the handler opened there: a Db.Transaction, a Tenant.Across(), a Current.Service scope. It is
    // made in the flow the handler was dispatched in instead, which is the one the render after the handler is made in
    // (SpawnedWork.StartIn): a frame between two awaits never shows the page as the handler's scope would draw it.
    Task IRenderHandle.RenderInScopeAsync() => RepaintMidHandler();

    /// <summary>A repaint of the handler in progress, made in the flow it was dispatched in (<see cref="IRenderHandle.HandlerStarted" />).</summary>
    /// <returns>The repaint.</returns>
    protected Task RepaintMidHandler() =>
        SpawnedWork.StartIn(Volatile.Read(ref _handlerFlow), static session => session.RenderInScopeCoreAsync(), this);

    void IRenderHandle.HandlerStarted(ExecutionContext? flow) => Volatile.Write(ref _handlerFlow, flow);

    // Only the handler that set it clears it: one past its budget runs on beside the next event's, and the one of the
    // two that ends first must not take the flow from the other. Every handler of a session is dispatched in that
    // session's flow, so whichever of them is kept answers for both.
    void IRenderHandle.HandlerEnded(ExecutionContext? flow) =>
        Interlocked.CompareExchange(ref _handlerFlow, null, flow);

    // Written as a handler starts and ends, read by the repaints of its continuations on other threads.
    private ExecutionContext? _handlerFlow;

    TimeSpan IRenderHandle.HandlerRepaintBudget => HandlerBudget;

    /// <summary>
    ///     How long a dispatch's page is waited for: the handler's own repaints are withheld for it
    ///     (<see cref="IRenderHandle.HandlerRepaintBudget" />), and the render that follows the handler waits that
    ///     long for the reads it started (<see cref="RenderInWavesAsync" />). Zero for a session built without
    ///     its host's options, which repaints at every await and sends at once.
    /// </summary>
    protected TimeSpan HandlerBudget { get; init; }

    protected abstract Task RequestRenderInternalAsync(bool publishOnly);

    /// <summary>The framework's mid-await intermediate render (see Component.InvokeWithRenderingAsync).</summary>
    protected abstract Task RenderInScopeCoreAsync();

    /// <summary>
    ///     Double-buffered zero-copy send, shared by both hosts. Skips the frame currently in
    ///     <see cref="_writeBuffer" /> when it's byte-identical to the last one sent (dedup), otherwise
    ///     hands its bytes to the host transport via <see cref="SendFrameAsync" /> and swaps the buffers
    ///     so the sent frame becomes the next dedup baseline and the old baseline is recycled as the
    ///     next write target (<see cref="WritePayload" /> resets its <c>WrittenCount</c> before writing).
    ///     <paramref name="force" /> bypasses the dedup for frames that must flow even when the rendered
    ///     output is unchanged (navigation / auth / download). Returns whether a frame was sent.
    /// </summary>
    protected async ValueTask<bool> TryEmitFrameAsync(bool force)
    {
        if (_writeBuffer.WrittenCount == 0)
        {
            View.HandlersRepeated();
            return false;
        }

        // Only a page repeats: a diff is a change to the page the browser has, and the same change twice is two changes.
        // A swap of two neighbours and the swap back are the same ops (#16), and dropping the second lost the move.
        if (!force && !_writeIsDiff && _lastSentBuffer is not null && RepeatsLastSent())
        {
            View.HandlersRepeated();
            return false;
        }

        await SendFrameAsync(_writeBuffer.WrittenMemory).ConfigureAwait(false);

        // The browser has this page now: the number it carried is the one its events will name.
        View.HandlersSent();

        // Before the swap: the frame just sent is still the write buffer.
        if (RaskDevToolsHook.Active is { } devTools)
        {
            devTools.FrameSent(this, _writeBuffer.WrittenCount);
        }

        (_lastSentBuffer, _writeBuffer) = (_writeBuffer, _lastSentBuffer ?? new ArrayBufferWriter<byte>());
        _lastSentVersionBytes = _writeVersionBytes;
        return true;
    }

    // What each buffer's page number takes at its end. A page whose handlers were made again by its render is
    // given the next number, and is still the page the browser has when everything before the number repeats:
    // sending it would morph a document into itself, undoing whatever a script did to it since.
    private int _writeVersionBytes;

    // Whether the write buffer holds a diff rather than a page.
    private bool _writeIsDiff;

    /// <summary>Whether the last frame written was a diff rather than the whole page.</summary>
    private protected bool WroteDiff => _writeIsDiff;
    private int _lastSentVersionBytes;

    private bool RepeatsLastSent() =>
        WithoutVersion(_writeBuffer.WrittenSpan, _writeVersionBytes)
            .SequenceEqual(WithoutVersion(_lastSentBuffer!.WrittenSpan, _lastSentVersionBytes));

    // The payload up to its page number: the number is its last field, followed only by the closing brace —
    // which is left out either way, so a payload with a number and one without compare on what they carry.
    private static ReadOnlySpan<byte> WithoutVersion(ReadOnlySpan<byte> payload, int versionBytes) =>
        payload.Length > versionBytes ? payload[..^(versionBytes + 1)] : payload;

    // Says which page the payload built inside the scope is, and remembers how long its number is.
    private LivePayload.PageScope NumberedPage(bool whole)
    {
        var version = View.HandlerVersionToSend(whole);
        _writeVersionBytes = LivePayload.PageVersionBytes(version);
        return LivePayload.BeginPage(version);
    }

    /// <summary>
    ///     Forgets every baseline the next frame is measured against — the last frame sent, the last page committed and
    ///     the render the diff is taken from — so it is the whole page: a connection that replaced one may not have had
    ///     what the frames before it carried.
    /// </summary>
    protected void ForgetWhatTheBrowserHas()
    {
        _lastSentBuffer = null;
        _htmlBuffers.Invalidate();
        _renderCache?.ForgetPrevious();
    }

    /// <summary>
    ///     Push one built frame's bytes to the host transport: Server writes them to the WebSocket
    ///     (<c>ReadOnlyMemory&lt;byte&gt;</c>, zero-copy); WASM pushes them to JS via a zero-copy
    ///     <c>MemoryView</c>. WASM's is synchronous — it returns a completed <see cref="ValueTask" />.
    /// </summary>
    protected abstract ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame);

    /// <summary>
    ///     Render the component tree to HTML, capturing the parallel <c>RenderFrame</c> stream when
    ///     the diff codec is on (so <see cref="WritePayload" /> can emit a minimal edit-op payload).
    ///     Default (DisabledFull) bypasses entirely — null frame sink, a single null check per
    ///     HtmlSerializer branch.
    /// </summary>
    protected ReadOnlyMemory<char> RenderTreeToHtml(bool publishOnly, out FrameWriter? frameWriter)
    {
        // Before the tree, in this order everywhere: no handler of the page is halfway through a change it draws.
        using var turn = PageTurn.Take(_turn, by: null, "a render");

        // The walk is the only writer of the tree's child maps, so it holds the tree for its whole length.
        lock (_treeGate)
        {
            // Torn down while this waited its turn: there is no page to walk, and a walk would mount children under
            // parents already disposed, which nothing would ever unmount. The host sees its session gone.
            if (_treeTornDown)
            {
                frameWriter = null;
                return ReadOnlyMemory<char>.Empty;
            }

            return WalkTree(publishOnly, out frameWriter);
        }
    }

    // Who holds the tree: a render walk, the teardown (DisposeTree), or a batch of events asking about it (Parents). A
    // render rotates and refills every component's child maps as it goes, and the others walk those same maps; on a host
    // with more than one thread — a published event's render, a host's Dispose on another — they would overlap: the
    // teardown's copy would meet a map mid-write ("Destination array is not long enough"), a child mounted after the copy
    // would never be torn down, and a batch would read a map being cleared. A plain lock, never held across an await: all
    // of them are synchronous, and in a browser's single thread it is never contended.
    private readonly Lock _treeGate = new();
    private bool _treeTornDown;

    /// <summary>
    ///     Tears the component tree down once no render is walking it, and keeps any render from walking it after.
    ///     For a host whose teardown does not wait out its own render lock — one a handler may still hold.
    /// </summary>
    internal void DisposeTree()
    {
        using var turn = PageTurn.Take(_turn, by: null, "the page's teardown");
        lock (_treeGate)
        {
            // Set first: an unmount hook that renders on this thread re-enters the gate and must find no page.
            _treeTornDown = true;
            ComponentLifecycle.DisposeComponentTree(View);
        }
    }

    private ReadOnlyMemory<char> WalkTree(bool publishOnly, out FrameWriter? frameWriter)
    {
        PageIsWalked();
        OnBeforeRenderWalk();
        RenderOwedIsThisWalk();
        RaskDevToolsHook.Active?.WalkStarted(this, publishOnly);
        frameWriter = null;
        FrameSinkScope.Popper popper = default;
        if (DiffMode != LiveDiffMode.DisabledFull)
        {
            _renderCache ??= new SessionRenderCache { Development = IsDevelopment };
            frameWriter = _renderCache.PrepareCurrentBuffer();
            popper = FrameSinkScope.Push(frameWriter);
        }

        try
        {
            // Render into the session's reused char buffer (no per-update page string); the caller
            // consumes the chars synchronously before the next render overwrites them.
            View.RenderAsLiveRootInto(Services, publishOnly, _htmlBuffers);
            return _htmlBuffers.Current;
        }
        finally
        {
            if (frameWriter is not null)
            {
                popper.Dispose();
            }
        }
    }

    // The scope a waiting render's walk opens when it starts work, and only then.
    private readonly QuiescenceScope.OnDemand _reads = new();

    // What the last waiting render left unread when its budget ran out. Written under the host's render gate,
    // taken by the dispatch that made the render.
    private Task? _unsettledReads;

    // The same reads without the cap: what the event's scope waits for before it is disposed, since they may still be
    // using what they resolved from it when the browser has long been told the event is done.
    private Task? _readsStillRunning;

    /// <summary>
    ///     The reads the dispatch's page went out without, as one task that completes when they are all back —
    ///     or <see cref="ReadsCap" /> has passed — so whoever tells the browser the dispatch is done can say so
    ///     then. Null when it went out whole.
    /// </summary>
    internal Task? TakeUnsettledReads() => Interlocked.Exchange(ref _unsettledReads, null);

    /// <summary>
    ///     How long after a page went out without its reads the browser is told the event is done anyway: the
    ///     busy mark, the dimmed rows and the bar end then, and a read that never returns does not hold them
    ///     until the client gives up. The reads are not cancelled, and what they bring is a frame of its own.
    /// </summary>
    internal static readonly TimeSpan DefaultReadsCap = TimeSpan.FromSeconds(2);

    /// <summary>The cap this session waits. Settable so a test need not sit out two seconds.</summary>
    internal TimeSpan ReadsCap { get; set; } = DefaultReadsCap;

    /// <summary>
    ///     What an earlier dispatch left unread is not the next one's to report. Called as a dispatch starts: one
    ///     that renders nothing would otherwise answer for the navigation before it.
    /// </summary>
    internal void ForgetUnsettledReads() => Volatile.Write(ref _unsettledReads, null);

    /// <summary>Whether the page just rendered has sent the reader on, so it is neither waited for nor rendered again.</summary>
    protected virtual bool LeavingThePage() => false;

    /// <summary>
    ///     Renders, and renders again as the lifecycle work and the queries that render started come back, until
    ///     none is pending or <paramref name="budget" /> is spent — the first request's waves
    ///     (<see cref="QuiescentRender" />), for a page that is already live.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A render that started nothing returns at once, having opened no scope and armed no timer: this is
    ///         every keystroke's path. Spending the budget cancels nothing — the page goes out as it stands, the
    ///         rest follows as frames of its own, and <see cref="TakeUnsettledReads" /> says when.
    ///     </para>
    ///     <para>The host holds its render gate throughout, so the frame it sends is the last wave's.</para>
    /// </remarks>
    /// <param name="publishOnly">Whether the first render is a publish render. Every later one is.</param>
    /// <param name="budget">One deadline for all the waves.</param>
    /// <param name="cancellationToken">Ends the wait with <see cref="OperationCanceledException" />.</param>
    protected ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)> RenderInWavesAsync(
        bool publishOnly, TimeSpan budget, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ReadOnlyMemory<char> html;
        FrameWriter? frames;
        using (QuiescenceScope.Collect(_reads))
        {
            html = RenderTreeToHtml(publishOnly, out frames);
        }

        return _reads.Take() is { } started
            ? FollowTheReadsAsync(started, html, frames, budget, cancellationToken)
            : new ValueTask<(ReadOnlyMemory<char>, FrameWriter?)>((html, frames));
    }

    private async ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)> FollowTheReadsAsync(
        QuiescenceScope started,
        ReadOnlyMemory<char> html,
        FrameWriter? frames,
        TimeSpan budget,
        CancellationToken cancellationToken)
    {
        try
        {
            await QuiescentRender.Waves(
                started,
                string.Empty,
                _ =>
                {
                    // A page that has sent the reader on is not rendered again: its destination is next.
                    if (!LeavingThePage())
                    {
                        using (QuiescenceScope.Enter(started))
                        {
                            html = RenderTreeToHtml(publishOnly: true, out frames);
                        }
                    }

                    return string.Empty;
                },
                budget,
                // Work waiting on the browser cannot finish before a frame reaches it, and a page that
                // redirected is not waited for at all.
                isBlocked: () => JsInvokes.HasPending || LeavingThePage(),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            started.Dispose();
            throw;
        }

        if (started.Unsettled is { } left)
        {
            // The scope stays open until they are back: what their continuations start is theirs too.
            var settled = SettledAsync(started, left);
            Volatile.Write(ref _readsStillRunning, settled);
            Volatile.Write(ref _unsettledReads, WithinTheCapAsync(settled, ReadsCap));
        }
        else
        {
            started.Dispose();
        }

        return (html, frames);
    }

    // The reads, or the cap, whichever is first. The timer does not outlive reads that came back in time.
    private static async Task WithinTheCapAsync(Task settled, TimeSpan cap)
    {
        using var stop = new CancellationTokenSource();
        await Task.WhenAny(settled, Task.Delay(cap, stop.Token)).ConfigureAwait(false);
        await stop.CancelAsync().ConfigureAwait(false);
    }

    // Completes when the reads a page went out without are back AND the repaint each asked for has been
    // requested. The hook's own task ends one statement before that request (#932), so the scope is asked
    // again for the gate its continuation registered, a bounded number of times.
    private static async Task SettledAsync(QuiescenceScope started, Task left)
    {
        using (started)
        {
            await left.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            for (var round = 0; round < QuiescentRender.DefaultMaxWaves && started.TrySnapshotPending(out var more); round++)
            {
                await Task.WhenAll(more).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    /// <summary>Consume a one-shot download side-effect produced during the render, if any.</summary>
    protected PendingDownload? ConsumeDownload() =>
        Services.GetService<IDownloadSink>() is { } sink && sink.TryConsume(out var pd) ? pd : null;

    /// <summary>
    ///     A sealed session-resume record to attach to the payload being written, or <c>null</c> for none.
    /// </summary>
    /// <remarks>
    ///     Only the ASP.NET host overrides this. A WASM app IS the process holding its session, so there is
    ///     no other host for a record to be redeemed on and nothing to carry — the base returns null and
    ///     that host pays a null check per frame. Named "Take" because an override is expected to
    ///     mark the record as issued: it is called once per payload and must not hand out the same record
    ///     on every subsequent frame.
    /// </remarks>
    protected virtual string? TakeResumeToken() => null;

    /// <summary>Bytes the <c>"resume":"…"</c> field name, quotes and separator add around the record itself.</summary>
    private const int ResumeFieldOverhead = 12;

    private DevErrorInfo? _pendingDevError;

    /// <inheritdoc cref="IRenderHandle.ReportDevError" />
    void IRenderHandle.ReportDevError(DevErrorInfo error) => _pendingDevError = error;

    /// <summary>
    ///     True when the walk just finished recorded a development fault. Read by the host's HTML-level
    ///     dedup, which would otherwise drop the whole frame: a handler that threw and changed nothing
    ///     renders byte-identical HTML, so the overlay would never reach the browser precisely in the
    ///     simplest case — a click whose only effect was the exception.
    /// </summary>
    protected bool HasPendingDevError => _pendingDevError is not null;

    /// <summary>
    ///     Takes the development error the render walk recorded, if any, clearing it so the overlay is
    ///     shown once rather than on every subsequent frame.
    /// </summary>
    private DevErrorInfo? TakeDevError()
    {
        var error = _pendingDevError;
        _pendingDevError = null;
        return error;
    }

    private static int DevErrorCost(DevErrorInfo error) => LivePayload.DevErrorBytes(error);

    /// <summary>
    ///     Decide diff-vs-full for the just-rendered <paramref name="html" /> and write the frame
    ///     into <see cref="_writeBuffer" />. Identical on both hosts; the seams are parameters:
    ///     <paramref name="auth" /> (Server only — gates the diff path and rides the full payload;
    ///     WASM passes null), <paramref name="sessionId" /> (the data-rask-root value), and
    ///     <paramref name="commitCache" /> (false during a coalescing loop, so intermediate rebuilds
    ///     diff against the stable last-sent baseline and the caller Snapshots once after).
    /// </summary>
    protected void WritePayload(ReadOnlyMemory<char> html, FrameWriter? frameWriter, PendingDownload? download,
        PendingJsInvoke[]? jsInvokes, string? historyUrl, bool replace, bool commitCache,
        AuthInstruction? auth, string sessionId)
    {
        _writeBuffer.ResetWrittenCount();
        _writeVersionBytes = 0;

        // A session-resume record, when this host issues them and the page has moved since the last one.
        // Taken once per payload — before either branch below — so the diff and full paths carry the same
        // record and a frame that ends up discarded on size doesn't consume it twice. Null on every host
        // but the ASP.NET one, which is the only place a session can outlive the process holding it.
        var resume = TakeResumeToken();

        // A development error to paint over the app, recorded by RootErrorBoundary during the walk that
        // produced `html`. Taken once, for the same reason the resume record is: both paths must carry
        // the same one, and a frame discarded on size must not consume it.
        var devError = TakeDevError();

        // Out-of-band side effects (auth, download) and structural ops route to the full-HTML morph
        // path; in-place state changes ship a diff. Head changes (per-route <title>, a scoped-asset
        // <link>, a reactive title) ride the diff as an attached <head> fragment since the diff
        // frame stream never carries <head>. Genuine body-restructuring page swaps fall back to full
        // HTML via DiffOpsAreClientSupported. jsInvokes do NOT force full HTML — they ride the diff.
        // Timed from here, so the devtools see the diff-or-full decision and the payload build as one cost.
        var devTools = RaskDevToolsHook.Active;
        var devToolsStart = devTools is null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();

        var diffCache = frameWriter is not null && auth is null && download is null ? _renderCache : null;
        var diffPathEntered = diffCache is not null;
        var usedDiff = _writeIsDiff = diffCache is not null
                       && TryWriteDiff(diffCache, html, jsInvokes, historyUrl, replace, commitCache, resume, devError);

        // A render with a sign-in handoff or a download never reaches the differ, so the branch that names a
        // refused diff never sees it. In Development it is named here: no whole page goes out unexplained.
        if (diffCache is null && frameWriter is not null && IsDevelopment)
        {
            FullPageReply.ReportOutOfBand(auth is not null, html.Length);
        }

        if (!usedDiff)
        {
            // Full-HTML path (first render, structural change, out-of-band side effect, size fallback):
            // encoded straight from the pooled page buffer — a page-sized string here would be garbage
            // the moment the payload is written, and on the large-object heap past ~42K chars.
            using (NumberedPage(whole: true))
            {
                LivePayload.BuildPayloadUtf8WithRoot(_writeBuffer, html.Span, sessionId, historyUrl,
                    replace, auth, download, jsInvokes, resume, devError);
            }

            // Keep the cache in lockstep with the client even when shipping full HTML: promote
            // current → previous so the NEXT diff's baseline matches what the client received. Skip
            // when TryComputeDiff already rotated (diffPathEntered), or when the caller defers the
            // commit to the coalescing loop (commitCache=false).
            if (!diffPathEntered && commitCache)
            {
                _renderCache?.Snapshot();
            }
        }

        // Ops only count when they shipped: a diff that lost on size was rebuilt as full HTML above.
        devTools?.DiffComputed(this, usedDiff ? _diffOps!.Count : 0, usedDiff, devToolsStart);
    }

    // The tree the browser holds is the tree this render drew: the markup may still differ, but only in what a tree
    // does not describe — the order two attributes are written in, say — so there is nothing to patch and nothing to
    // send. A page is not the answer: it would land on whatever the reader has typed since. Not when the markup
    // baseline was dropped (a reconnect's catch-up is a page by design), nor for a level the differ gave up on.
    private bool TreeUnchanged(SessionRenderCache renderCache) =>
        _diffOps!.Count == 0 && _htmlBuffers.HasPrevious && !renderCache.LastDiffForcedFullHtml;

    // The diff path: builds the diff frame into the write buffer and reports whether the render is answered. A diff
    // that cannot carry the change, or that loses to the full body on size, leaves the buffer empty and returns false —
    // a render with nothing to say leaves it empty and returns true: the answer is no frame at all.
    private bool TryWriteDiff(SessionRenderCache renderCache, ReadOnlyMemory<char> html, PendingJsInvoke[]? jsInvokes,
        string? historyUrl, bool replace, bool commitCache, string? resume, DevErrorInfo? devError)
    {
        _diffOps ??= new List<EditOp>();
        var headChanged = _htmlBuffers.HasPrevious && !LiveDiffGate.HeadUnchanged(html.Span, _htmlBuffers.PreviousSpan);
        // Ship the diff when it carries DOM ops, OR when it carries none but a navigation, a head
        // change, a script call or a development error must still flow: a query-only nav pushes the URL,
        // a head-only change ships the head fragment, a handler that only called script changed nothing
        // else and the call used to cost the whole page. Zero ops and none of those means nothing to send.
        var compared = renderCache.TryComputeDiff(_diffOps, commitCache, html.Span);
        var carries = historyUrl is not null || headChanged || jsInvokes is not null || devError is not null;
        if (compared && !carries && TreeUnchanged(renderCache))
        {
            return true;
        }

        var diffBytes = 0;
        if (compared
            && (_diffOps.Count > 0 || carries)
            && LiveDiffGate.DiffOpsAreClientSupported(_diffOps)
            && !renderCache.LastDiffForcedFullHtml)
        {
            var headHtml = headChanged ? LiveDiffGate.ExtractHead(html.Span) : null;
            using (NumberedPage(whole: false))
            {
                LivePayload.BuildPayloadUtf8Diff(_writeBuffer, _diffOps, historyUrl, replace, jsInvokes,
                    headHtml, html.Span, resume, devError);
            }

            // Ship the diff whenever it isn't larger than re-sending the body, or unconditionally
            // under Forced. Only the pathological case (nearly every node changed on a tiny page,
            // so op-list framing exceeds the body) falls back to full HTML on size.
            //
            // The resume record is discounted from the diff's measured size because the full-HTML
            // payload would carry the identical record: it is on both sides of this comparison, so
            // letting it count only against the diff would flip small pages to full HTML purely
            // because a record happened to be due — a page whose diff is a few hundred bytes would
            // start shipping its whole body every time the declared state moved.
            // The dev-error record is discounted for exactly the reason the resume record is: the
            // full-HTML payload carries the identical record, so it sits on both sides of this
            // comparison. Letting it count only against the diff would flip a page to full HTML
            // purely because a handler threw — shipping the whole body at the moment the developer
            // most wants a minimal, legible frame.
            var resumeCost = resume is null ? 0 : resume.Length + ResumeFieldOverhead;
            var devErrorCost = devError is null ? 0 : DevErrorCost(devError);
            if (DiffMode == LiveDiffMode.Forced
                || _writeBuffer.WrittenCount - resumeCost - devErrorCost < html.Length)
            {
                return true;
            }

            diffBytes = _writeBuffer.WrittenCount;
            _writeBuffer.ResetWrittenCount();
        }

        // The whole page goes out instead. In Development, say why: nothing else names the node the differ gave up on.
        if (IsDevelopment)
        {
            FullPageReply.Report(compared, _diffOps, renderCache.LastDiffForcedFullHtml, diffBytes, html.Span);
        }

        return false;
    }
}
