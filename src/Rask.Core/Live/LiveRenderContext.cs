using System.Runtime.CompilerServices;
using Rask.Core.Forms;
using Rask.Core.HeadAssets;
using Rask.Core.ScopedAssets;
using ErrorBoundary = Rask.Core.Components.ErrorBoundary;
using RouteRenderState = Rask.Core.Routing.RouteRenderState;

namespace Rask.Core.Live;

public sealed class LiveRenderContext : IDisposable
{
    private static readonly AsyncLocal<LiveRenderContext?> _current = new();

    // Thread-local fast mirror of _current, valid only during the synchronous render walk.
    // AsyncLocal.Value reads walk the execution context and are markedly slower than a field
    // read; the per-element attribute path reads "the current context" several times per
    // element. Serialize() and WriteAttributes() run synchronously on one thread between this
    // context's construction and disposal, so a ThreadStatic mirror is exact there. The
    // AsyncLocal _current stays authoritative for async continuations (which may resume on a
    // different thread and must still observe Current / IsActive) — those keep reading _current.
    [ThreadStatic] private static LiveRenderContext? _syncCurrent;

    /// <summary>
    ///     What a static call made while a component renders or mounts — <c>Cache.Remember(…)</c> — reaches: this session's
    ///     services, as one made from a handler does (<see cref="Ambient.FallbackServices" />, set once by
    ///     <see cref="AmbientSources" />).
    /// </summary>
    internal static readonly Func<IServiceProvider?> RenderServices = static () => _current.Value?.AmbientServices;

    /// <summary>
    ///     What a static call made while this render runs reaches: the services of the session's event in progress,
    ///     whose app-scoped services are the event's own — not <see cref="Services" />, which builds components that
    ///     outlive the event.
    /// </summary>
    internal IServiceProvider? AmbientServices => _handle is LiveSessionBase session ? session.EventServices : Services;

    private readonly LiveRenderContext? _previousSync;
    private readonly System.Globalization.CultureInfo? _pinnedCulture;
    private readonly System.Globalization.CultureInfo? _pinnedUICulture;
    private readonly Stack<ErrorBoundary> _boundaryStack = new();
    private readonly Dictionary<ObjectKey, EditContext> _currentEditContexts;
    private readonly IRenderHandle? _handle;

    // The session this render belongs to — what a node without a handle of its own (a plain tag) reaches it by.
    internal IRenderHandle? Handle => _handle;
    private readonly Stack<Component> _parentStack = new();
    private readonly LiveRenderContext? _previous;
    private readonly Dictionary<ObjectKey, EditContext> _previousEditContexts;

    private readonly Component _root;

    private readonly Stack<string> _scopeStack = new();

    // Distinguishes "we're inside the synchronous render walk" from "we're in an async
    // continuation that captured this ctx via AsyncLocal but the walk already finished".
    // AsyncLocal-captured ctx refs survive past Dispose: a continuation that fires after
    // the using-block exits still observes `Current == this`. Callers that need the
    // narrower meaning (e.g. RaskJSRuntime.BeginInvokeJS deciding whether the current
    // frame will drain a queued invoke for them) check IsActive instead of Current.

    private LiveRenderContext(
        Component root,
        Dictionary<ObjectKey, EditContext> previousEditContexts,
        Dictionary<ObjectKey, EditContext> currentEditContexts,
        IServiceProvider? services,
        HeadAssetRegistry headAssets,
        HashSet<Type> mountedTypes)
    {
        _root = root;
        _previousEditContexts = previousEditContexts;
        _currentEditContexts = currentEditContexts;
        Services = services;
        HeadAssets = headAssets;
        _mountedTypes = mountedTypes;
        _handle = root.RenderHandle;
        // One context IS one render pass, and a pass is exactly the scope over which each component
        // numbers its handler slots from 0. Stamping the generation here rather than in
        // RenderAsLiveRootCore covers every path that can register a handler — Begin is public, and a
        // caller driving a root through it repeatedly would otherwise never see its slot counters reset.
        root.BeginHandlerGeneration();
        _previous = _current.Value;
        _previousSync = _syncCurrent;
        _current.Value = this;
        InstallSync(this);

        // A render with no session — a build-time prerender — takes the culture its caller pushed for it.
        var pushed = _handle is null ? Globalization.RaskCultureScope.Current : null;
        // Values are written in the language's country's culture: "en" names no currency, and wrote ¤19.99 (#1305). A
        // render that is nobody's stays in its thread's culture, untouched.
        Culture = (_handle?.Culture ?? pushed?.Culture) is { } culture
            ? Globalization.FormattingCulture.Of(culture)
            : System.Globalization.CultureInfo.CurrentCulture;
        UICulture = _handle?.UICulture ?? pushed?.UICulture ?? System.Globalization.CultureInfo.CurrentUICulture;
        HasCulture = _handle?.HasCulture ?? pushed is not null;

        // Pin the ambient culture for the walk, so code that formats through CultureInfo.CurrentCulture
        // — including code Rask does not own, and a grid's linguistic string sort, which reaches
        // Comparer<T>.Default and has no seam to route through — agrees with the session. Written only where it differs:
        // an app alone in its process is in its own language already, and pays two reads.
        var ambient = System.Globalization.CultureInfo.CurrentCulture;
        if (!ReferenceEquals(ambient, Culture))
        {
            _pinnedCulture = ambient;
            System.Globalization.CultureInfo.CurrentCulture = Culture;
        }

        var ambientUI = System.Globalization.CultureInfo.CurrentUICulture;
        if (!ReferenceEquals(ambientUI, UICulture))
        {
            _pinnedUICulture = ambientUI;
            System.Globalization.CultureInfo.CurrentUICulture = UICulture;
        }
    }

    internal bool IsActive { get; private set; } = true;

    public static LiveRenderContext? Current => _current.Value;

    // Fast, synchronous-walk-only accessor for the hot attribute path. Equals Current on the
    // render thread; null outside an active render. Do NOT use from async continuations — read
    // Current there.
    //
    // The IsActive guard enforces the "null outside an active render" contract even when the
    // ThreadStatic was not restored on this thread: an async render sets _syncCurrent in its ctor,
    // runs the synchronous walk, then awaits — releasing this pool thread with _syncCurrent still
    // pointing at the context (Dispose runs on whatever thread the continuation resumes on). A
    // later synchronous render reusing this thread would otherwise observe that stale context.
    // Reading through IsActive makes a disposed context read as "no context", which is correct.
    internal static LiveRenderContext? CurrentSync => _syncCurrent is { IsActive: true } ? _syncCurrent : null;

    /// <summary>
    ///     The walk this very thread is inside: where Render and the synchronous part of a hook run. Null in a hook's
    ///     continuation, which still carries the walk's context after an await (<see cref="Current" />) but is no
    ///     longer inside it — and may be running beside the session's next walk on another thread. Null too on a
    ///     thread whose walk belongs to another flow (a continuation run inline inside a stranger's walk).
    /// </summary>
    /// <remarks>
    ///     What files into the tree asks this, not <see cref="Current" />: a chain built after an await filed into
    ///     the context it captured would write a parent's child map while a walk enumerates it —
    ///     <c>Collection was modified</c> in a live session, and a stray row in the tree at best.
    /// </remarks>
    internal static LiveRenderContext? Walking =>
        _syncCurrent is { IsActive: true } walk && ReferenceEquals(walk, _current.Value) ? walk : null;

    /// <summary>
    ///     Runs <paramref name="build" /> as if no walk were under way on this thread: what its chains build is a fresh
    ///     instance filed nowhere, as it is when built after an await.
    /// </summary>
    /// <remarks>
    ///     For what a component builds in a hook and keeps past the render it was built in — a select's answer, asked as
    ///     it mounts and answered at once by a SQLite read. Filed under the walk's parent by position, those rows were the
    ///     instances that parent's next render handed to the next chains of their type: another select's options, whose
    ///     values the first select's list then held. The walk's context (<see cref="Current" />) still
    ///     answers, so the services a chain takes are there.
    /// </remarks>
    /// <param name="build">What to build; for an async one, only its part before the first await runs here.</param>
    /// <typeparam name="T">What it hands back.</typeparam>
    /// <returns>What <paramref name="build" /> handed back.</returns>
    internal static T OutsideTheWalk<T>(Func<T> build)
    {
        var walk = _syncCurrent;
        InstallSync(null);
        try
        {
            return build();
        }
        finally
        {
            InstallSync(walk);
        }
    }

    // Test-only: clears this thread's sync mirror. xUnit reuses pool threads across tests; an
    // async render can release a thread at an await with _syncCurrent still set, so a later
    // synchronous test on that thread would otherwise observe a leftover context. Tests call
    // this before each test (see ResetLiveSyncContextAttribute). Not used by product code.
    internal static void ResetSyncForTests() => InstallSync(null);

    private static void InstallSync(LiveRenderContext? context) => _syncCurrent = context;

    internal RouteRenderState? Route { get; set; }

    /// <summary>Publishes the title the pages of this walk declared.</summary>
    /// <remarks>
    ///     A page is mounted where its layout places the Outlet, so its title is only known once the walk has
    ///     passed the page — after every component above it has rendered. It is collected as the walk goes
    ///     and settled here, when the walk ends. The title belongs to the FIRST router of the walk, which is
    ///     the outermost route: reached through <see cref="Route" /> rather than kept in a field of its own,
    ///     because this object is allocated by every render of every app and only a routed one has a title.
    /// </remarks>
    /// <returns>Whether a component rendered with the old title, so the tree has to be walked again.</returns>
    internal bool SettleRouteTitle()
    {
        var route = Route;
        while (route?.Outer is { } outer)
        {
            route = outer;
        }

        return route?.Title?.Settle() == true;
    }

    // The render engine, forwarded from the owning session (the render handle) and surfaced to components via
    // Component.HostEngine. Constant for the session → safe to read from Render() without the render-cache
    // ambient-state opt-out.
    internal RenderEngine Engine => _handle?.Engine ?? RenderEngine.Server;

    // The culture for this walk, snapshotted in the constructor from the session. A field, not a
    // forward to the handle: one walk must render in ONE culture even if a handler switches it
    // mid-flight, or a page could come out half-translated.
    internal System.Globalization.CultureInfo Culture { get; }

    internal System.Globalization.CultureInfo UICulture { get; }

    // Whether Culture/UICulture above came from the session rather than from the thread. See
    // IRenderHandle.HasCulture.
    internal bool HasCulture { get; }

    public IServiceProvider? Services { get; }

    internal string? CurrentScopeId => _scopeStack.Count > 0 ? _scopeStack.Peek() : null;

    /// <summary>
    ///     Per-render collector for <see cref="Component.HeadAssets" /> contributions. The
    ///     <c>Generated.RaskHeadAssets</c> placeholder is replaced with this
    ///     registry's content during <see cref="Component.RenderAsLiveRoot()" />.
    /// </summary>
    internal HeadAssetRegistry HeadAssets { get; }

    /// <summary>
    ///     Byte offset of the <see cref="HeadAssetRegistry.Sentinel" /> within the freshly
    ///     serialized page, recorded by <c>HtmlSerializer</c> the moment it emits the sentinel
    ///     (the <c>&lt;head&gt;</c> branch). <see cref="Component.RenderAsLiveRoot()" /> reads it
    ///     to splice the head-asset block in place without a second whole-body <c>IndexOf</c>
    ///     scan. <c>-1</c> when no framework-managed <c>&lt;head&gt;</c> was serialized (e.g. the
    ///     partial-tree test path), matching an absent sentinel.
    /// </summary>
    internal int HeadSentinelIndex { get; set; } = -1;

    // Whether the document being serialized has written its <body> yet: reset at <html>, set at </body>, read at
    // </html> (HtmlSerializer.CloseShellElement, #1234).
    internal bool BodyWritten { get; set; }

    /// <summary>
    ///     Hands a development-only error to the session, to paint <em>over</em> the app. Called during
    ///     the render walk by <see cref="RootErrorBoundary" /> when a handler or async lifecycle hook threw.
    /// </summary>
    /// <remarks>
    ///     It goes to the handle rather than being held here because this context is disposed when the
    ///     walk ends and the frame is built afterwards. The session then rides it inside the render
    ///     payload rather than sending its own control frame — the same reasoning as <c>resume</c>,
    ///     <c>history</c> and <c>auth</c>: the frame stream is a contract, and an extra frame is
    ///     observable in ways an extra field is not.
    /// </remarks>
    internal void ReportDevError(DevErrorInfo error) => _handle?.ReportDevError(error);

    /// <summary>
    ///     Every user-component type observed during this render walk. Populated
    ///     unconditionally by <see cref="PushScope" /> on each component entry — covers
    ///     components with scoped CSS, scoped JS, both, and neither. Read by
    ///     <c>HeadAssetRegistry.ApplyTo</c> to emit one
    ///     <c>&lt;link&gt;</c>/<c>&lt;script&gt;</c> per mounted component that has a
    ///     registered scoped asset; types with neither contribute nothing.
    ///     <para>
    ///         A regression-prone shape: until the mounted-set was unconditional, only
    ///         components with CSS pushed onto the scope stack, so JS-only components
    ///         silently dropped out of head emission. The set must record types whether or
    ///         not <see cref="ScopedAssetRegistry.TryGetScopeId" /> finds a scope id.
    ///     </para>
    /// </summary>
    public IReadOnlySet<Type> MountedTypes => _mountedTypes;

    private readonly HashSet<Type> _mountedTypes;

    internal ErrorBoundary? CurrentBoundary => _boundaryStack.Count > 0 ? _boundaryStack.Peek() : null;

    private Component CurrentParent => _parentStack.Count > 0 ? _parentStack.Peek() : _root;

    // The keyed item the walk is inside, which every handler it registers belongs to (HandlerItem).
    private HandlerItem _item;

    /// <summary>The walk enters the item <paramref name="key" /> names: says the one it was in, for <see cref="LeaveItem" />.</summary>
    internal HandlerItem EnterItem(object key)
    {
        var outside = _item;
        _item = outside.Inside(key);
        return outside;
    }

    /// <summary>The walk leaves an item, back into <paramref name="outside" />.</summary>
    internal void LeaveItem(HandlerItem outside) => _item = outside;

    /// <summary>The component this walk renders the page from: the same one for every walk of a live page.</summary>
    internal Component Root => _root;

    /// <summary>
    ///     The component whose subtree the walk is inside — where a component sits on the PAGE, which is not always the
    ///     component that constructed it. Read by the devtools before the walk pushes the next one.
    /// </summary>
    internal Component WalkParent => CurrentParent;

    public void Dispose()
    {
        IsActive = false;
        _current.Value = _previous;
        InstallSync(_previousSync);

        // Restore the pin only if this walk's culture is still the one in effect. An async render can
        // release its thread at an await and resume elsewhere, so Dispose may run on a thread this
        // context never pinned — writing there would stamp a foreign value onto an unrelated thread.
        if (_pinnedCulture is not null
            && ReferenceEquals(System.Globalization.CultureInfo.CurrentCulture, Culture))
        {
            System.Globalization.CultureInfo.CurrentCulture = _pinnedCulture;
        }

        if (_pinnedUICulture is not null
            && ReferenceEquals(System.Globalization.CultureInfo.CurrentUICulture, UICulture))
        {
            System.Globalization.CultureInfo.CurrentUICulture = _pinnedUICulture;
        }
    }

    internal ContextScope PushScope(Component instance)
    {
        var type = instance.GetType();
        // Record the type unconditionally — MountedTypes is a public per-render contract populated for
        // every user component (with or without assets), so it can't be short-circuited.
        _mountedTypes.Add(type);

        // The by-type scope lookup, however, always misses when no component has registered scoped CSS
        // (the common case), so skip the ConcurrentDictionary probe behind a cheap IsEmpty check.
        if (!ScopedAssetRegistry.HasAnyScopedCss || !ScopedAssetRegistry.TryGetScopeId(type, out var scopeId))
        {
            return default;
        }

        _scopeStack.Push(scopeId);
        return new ContextScope(this, ContextScopeKind.Scope);
    }

    internal ContextScope EnterParentScope(Component parent)
    {
        _parentStack.Push(parent);
        return new ContextScope(this, ContextScopeKind.Parent);
    }

    internal ContextScope PushBoundary(ErrorBoundary boundary)
    {
        // Stamp the boundary's own ancestor on first push, so an error in the boundary's
        // *fallback* (or its own async lifecycle) can still propagate to an outer boundary.
        boundary.SetParentBoundary(CurrentBoundary);
        _boundaryStack.Push(boundary);
        return new ContextScope(this, ContextScopeKind.Boundary);
    }

    public static LiveRenderContext Begin(Component root) =>
        new(root, new Dictionary<ObjectKey, EditContext>(), new Dictionary<ObjectKey, EditContext>(), null,
            new HeadAssetRegistry(), new HashSet<Type>());

    public static LiveRenderContext Begin(Component root, IServiceProvider? services) =>
        new(root, new Dictionary<ObjectKey, EditContext>(), new Dictionary<ObjectKey, EditContext>(), services,
            new HeadAssetRegistry(), new HashSet<Type>());

    // RenderAsLiveRootCore swaps two dictionaries it owns and passes both in here, so neither
    // the current nor the previous dict is allocated per render after warmup. It likewise
    // supplies a reused HeadAssetRegistry + MountedTypes set (cleared per render) so head
    // emission stops allocating ~5 collections every frame on the otherwise zero-alloc diff path.
    internal static LiveRenderContext Begin(
        Component root,
        Dictionary<ObjectKey, EditContext> previousEditContexts,
        Dictionary<ObjectKey, EditContext> currentEditContexts,
        IServiceProvider? services,
        HeadAssetRegistry headAssets,
        HashSet<Type> mountedTypes) =>
        new(root, previousEditContexts, currentEditContexts, services, headAssets, mountedTypes);

    // Every data-rask-on-* attribute in the document is minted through here.
    public string RegisterHandler(Delegate handler) => RegisterHandlerCore(handler);

    // A disabled form control's handlers are refused as they are registered (DisabledWalk, DisabledHandler): one check
    // for every other element, so an enabled control registers exactly what it was handed.
    private string RegisterHandlerCore(Delegate handler) =>
        // Owner = the component currently rendering (top of parent stack). The root stores
        // every handler in its dictionary (TryInvokeHandlerAsync runs on the root), but the
        // owner association is what lets the post-handler dirty-mark land on the right node.
        _root.RegisterHandler(
            DisabledWalk.Refusing is { } control ? DisabledHandler.For(handler, control, CurrentParent) : handler, CurrentParent,
            _item);

    // The handler map lives on the root; the clean-subtree frame cache has to re-establish a skipped
    // walk's registrations in it, and only this context knows which root that is. The slot ids come
    // from the cached component itself. See Component.CachedSubtree.Handlers.

    /// <summary>Snapshot the run <paramref name="component" /> just registered (null if it registered none).</summary>
    internal (Component Owner, Delegate Handler)[]? CaptureHandlerRun(Component component) =>
        component.CaptureHandlerRun(_root);

    /// <summary>Re-register a captured run under its component's own slot ids, as the skipped walk would.</summary>
    internal void ReplayHandlerRun(Component component, (Component Owner, Delegate Handler)[] run) =>
        component.ReplayHandlerRun(_root, run);

    public T GetOrCreate<T>(Func<IServiceProvider, T> factory) where T : Component
    {
        var parent = CurrentParent;
        return parent.GetOrCreateChild(factory, Services, _handle);
    }

    public Component GetOrCreate(Type type, Func<IServiceProvider, Component> factory)
    {
        var parent = CurrentParent;
        return parent.GetOrCreateChild(type, factory, Services, _handle);
    }

    // The builder surface's GetOrCreate. Identical identity rules — same positional GetOrCreateChild —
    // but it also arms the parent's deferred commit, because an entry cannot call NotifyParameters the
    // way a factory does: its props arrive afterwards, through the setter chain. The parent fires it
    // for every entry-built child the moment its Render() returns (Component.RenderForLive).
    internal T GetOrCreateEntry<T>(
        Func<IServiceProvider, T> factory,
        Action<Component, ulong> pendingReset,
        ulong pending,
        bool hasLifecycle,
        Action<Component, Component, ulong>? copy = null)
        where T : Component
    {
        var parent = CurrentParent;
        var child = parent.GetOrCreateChild(factory, Services, _handle);
        parent.ArmEntryCommitInternal();

        // The commit reads a missing LiveState as "this child never reached GetOrCreate, so there is
        // nothing to notify" — which is true of the tree the serializer builds inline, and false of
        // everything that comes through here. It only LOOKED true because a live session gives every
        // GetOrCreate'd child a render handle, and setting one allocates the state; a handle-less render
        // (ToHtml, a server-rendered first paint) does not, and a chain that names no FOLDING prop never
        // calls Track either, so nothing else allocated it. The child then silently skipped its whole
        // lifecycle — `Authorize()[content]` wires its IUserProvider in Mount and rendered as if nobody
        // were signed in.
        //
        // So the state is claimed here, for the components that have something to run. Not for all of
        // them: a plain tag has no hook to fire and no mount to remember, and giving one a LiveState
        // apiece is the per-node cost the entry surface exists to avoid (the factory pays it — it calls
        // NotifyParameters unconditionally). `hasLifecycle` is the generator's answer, computed from
        // whether the component overrides any of Component's own On* hooks, and it defaults to TRUE so
        // that anything not generated by this version is correct rather than fast.
        if (hasLifecycle)
        {
            child.EnsureLiveStateInternal();
        }

        // A COMPONENT is recorded even with no folding prop to leave behind (`copy` is null only for an element):
        // the slot is what a Key step, or the keyed row it is written in (#1309), settles its identity through.
        // Without one, a component whose props are all callbacks — a row's delete button — kept the instance
        // position gave it whatever key it was written under.
        if (pending != 0UL || copy is not null)
        {
            if (copy is not null)
            {
                child.HandStepsBeganInternal();
            }

            // The folding props this entry may leave behind. Recorded against the PARENT so the drain
            // at the end of its Render() knows which slots are its own — see BuilderRuntime.
            BuilderRuntime.PushSlot(parent, child, pendingReset, pending, copy, parent.LastChildSlotInternal, factory);
        }

        return child;
    }

    public static void NotifyParameters(Component component, bool propsChanged) =>
        component.RaiseLifecycleBeforeRender(propsChanged);

    // A component the walk met that nothing registered: registers it under the component whose subtree it sits
    // in, and starts its lifecycle the first time. The root is the walk's own starting point, never anyone's child.
    internal void AdoptUnregistered(Component component)
    {
        var parent = CurrentParent;
        if (ReferenceEquals(parent, component))
        {
            return;
        }

        // The walk's parent can be a plain tag, which keeps no handle of its own (OwnsRenderHandle): the
        // session's is the one the adopted component re-renders through either way.
        parent.AdoptChild(component, parent.RenderHandle ?? _handle);
        if (!component.HasInitializedInternal)
        {
            component.MarkAdoptedByWalkInternal();
            NotifyParameters(component, propsChanged: false);
        }
    }

    // Called from Context.Get/Required and EditContext.MarkReader while a component is mid-Render (so
    // the component sits on top of the parent stack). Flags it as reading untracked ambient state,
    // which permanently opts it out of the render cache — a later change to a provided context value or
    // to the EditContext's validation state must re-execute its Render() for it to observe the change
    // (same rationale as Router/ErrorBoundary's BypassRenderCache).
    internal void MarkCurrentReadsAmbientState() => CurrentParent.MarkReadsAmbientStateInternal();

    // Completes chains a CHILDREN-FUNCTION built. Those run during the serializer walk, after the
    // owning component's render already passed its commit point, so nothing else would drain their
    // pending resets or fire NotifyParameters on what they built (#1050). The owner is the current
    // parent because an element pushes no parent scope of its own.
    internal void CommitPendingEntryChildren() => CurrentParent.CommitEntryChildrenIfPending();

    /// <summary>How far the walk's enclosing component has counted its chain-built children.</summary>
    internal int WalkParentChildPositions => CurrentParent.ChildPositionsInternal;

    /// <summary>
    ///     Records that the walk built entries on its enclosing component — a children function ran — when
    ///     its child count moved past <paramref name="positionsBefore" />.
    /// </summary>
    /// <remarks>
    ///     The component then renders for real on every walk instead of serving its cache, because only a
    ///     real render rewinds the count those entries are matched by; and it is kept out of the clean-subtree
    ///     replay, which would skip the function altogether.
    /// </remarks>
    internal void NoteEntriesBuiltDuringWalk(int positionsBefore)
    {
        var parent = CurrentParent;
        if (parent.ChildPositionsInternal == positionsBefore)
        {
            return;
        }

        parent.MarkBuildsChildrenInWalk();
        HtmlSerializer.MarkNestedComponent();
    }

    /// <summary>
    ///     Hand the current server render a task it must wait for before serving its HTML.
    /// </summary>
    /// <remarks>
    ///     For work that a render depends on but no lifecycle hook returns — a data-cache fetch
    ///     started inside a client and observed through a property read, where the host has no other
    ///     way to see it. Outside a server render this is a no-op, so a caller need not know whether
    ///     one is running.
    ///     <para>
    ///         The caller decides what is worth waiting for. Registering work whose result is already
    ///         on screen would make every cache hit pay full latency to change nothing.
    ///     </para>
    /// </remarks>
    /// <param name="work">The work the render waits for.</param>
    /// <param name="reader">The component that reads it, named if the render gives up on it.</param>
    internal static void AwaitBeforeFirstPaint(Task work, Component reader)
    {
        if (work is { IsCompleted: false })
        {
            QuiescenceScope.Current?.TrackExternal(work, reader, PendingKind.Read);
        }
    }

    /// <summary>
    ///     The component rendering now and the render pass it is in, for state that belongs to one
    ///     component's render the way a handler slot does — numbered afresh each pass, kept for its lifetime.
    /// </summary>
    /// <remarks>
    ///     The pass is the root's handler generation, which is drawn from one process-wide sequence, so a
    ///     component reached from two roots can never mistake one root's pass for the other's.
    /// </remarks>
    /// <param name="generation">The render pass, or zero outside a render.</param>
    /// <returns>The rendering component, or null outside a render.</returns>
    internal static Component? RenderOwner(out long generation)
    {
        var context = CurrentSync;
        if (context is null)
        {
            generation = 0;
            return null;
        }

        generation = context._root.RenderGenerationInternal;
        return context.CurrentParent;
    }

    public EditContext GetOrCreateEditContext(object model, Func<EditContext>? factory = null)
    {
        var key = new ObjectKey(model);
        if (_currentEditContexts.TryGetValue(key, out var current))
        {
            return current;
        }

        if (_previousEditContexts.TryGetValue(key, out var existing))
        {
            AttachRenderRequest(existing);
            _currentEditContexts[key] = existing;
            return existing;
        }

        var ctx = factory?.Invoke() ?? new EditContext(model);
        AttachRenderRequest(ctx);
        _currentEditContexts[key] = ctx;
        return ctx;
    }

    // Used by Form when a caller passes an explicit Context: so sibling input bound factories
    // (which run before Form.EnterChildrenScope pushes the scope) resolve to the same instance
    // via GetOrCreateEditContext(model) instead of auto-creating a fresh one.
    internal void RegisterEditContext(EditContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);

        AttachRenderRequest(ctx);
        _currentEditContexts[new ObjectKey(ctx.Model)] = ctx;
    }

    // Wire EditContext's RequestRender hook to the root component's handle so
    // background events inside the context (currently the sticky-dismissal
    // timer the Validation.Indicator depends on) can ask the live render to
    // re-paint. Idempotent — once attached, re-registering the same context
    // across renders skips. Skipped entirely for contexts created outside a
    // live render (unit tests build their own RenderingHandle and wire it
    // manually if they want the sticky-driven render).
    private void AttachRenderRequest(EditContext ctx)
    {
        if (_handle is null || ctx.RequestRender is not null)
        {
            return;
        }

        var handle = _handle;
        ctx.Turn = handle.Turn;
        ctx.RequestRender = () => _ = handle.RequestRender();
    }

    // Used by Form to make a sub-object reachable through the same EditContext as its root
    // model, so a nested binding like Input.Bind(() => model.Address.Street) — whose acc.Target is
    // model.Address — resolves to the form's EditContext rather than auto-creating a separate
    // sub-object context. Last-write-wins: when a Form receives both Model and Context, the
    // generated factory's setter order is Model-then-Context, so the Model setter runs first
    // (auto-creating a stray ctx and registering subs against it), and the Context setter
    // must be able to overwrite those subs to point at the user-supplied Context.
    internal void RegisterEditContextForKey(object subModel, EditContext ctx)
    {
        ArgumentNullException.ThrowIfNull(subModel);
        ArgumentNullException.ThrowIfNull(ctx);

        _currentEditContexts[new ObjectKey(subModel)] = ctx;
    }

    internal Dictionary<ObjectKey, EditContext> SnapshotEditContexts() => _currentEditContexts;

    // Extension-style entry points that handle a null receiver. Lets HtmlSerializer's
    // `using (liveCtx?.PushScope(...))` pattern survive the rewrite from class-based
    // pop disposables to a ref struct — `?.` can't return a ref struct (no Nullable<T>
    // for ref structs), but a non-extension static taking `LiveRenderContext?` can.
    internal static ContextScope PushScopeOrNone(LiveRenderContext? ctx, Component instance)
        => ctx is null ? default : ctx.PushScope(instance);

    internal static ContextScope EnterParentScopeOrNone(LiveRenderContext? ctx, Component parent)
        => ctx is null ? default : ctx.EnterParentScope(parent);

    internal static ContextScope PushBoundaryOrNone(LiveRenderContext? ctx, ErrorBoundary boundary)
        => ctx is null ? default : ctx.PushBoundary(boundary);

    internal readonly struct ObjectKey : IEquatable<ObjectKey>
    {
        public ObjectKey(object value) => Value = value;
        public object Value { get; }
        public bool Equals(ObjectKey other) => ReferenceEquals(Value, other.Value);
        public override bool Equals(object? obj) => obj is ObjectKey k && Equals(k);
        public override int GetHashCode() => RuntimeHelpers.GetHashCode(Value);
    }

    // Pops the matching stack on Dispose. Was three separate sealed-class IDisposables
    // (ScopePopper / ParentPopper / BoundaryPopper), each allocated on the heap per
    // PushScope / EnterParentScope / PushBoundary call. For a 100-component render
    // that's 100+ small allocations per frame just for scope bookkeeping. Unifying
    // into one ref struct with a kind discriminator drops that to zero — the struct
    // lives on the caller's stack frame.
    internal enum ContextScopeKind : byte
    {
        None = 0,
        Scope = 1,
        Parent = 2,
        Boundary = 3
    }

    internal readonly ref struct ContextScope
    {
        private readonly LiveRenderContext? _ctx;
        private readonly ContextScopeKind _kind;

        internal ContextScope(LiveRenderContext ctx, ContextScopeKind kind)
        {
            _ctx = ctx;
            _kind = kind;
        }

        public void Dispose()
        {
            if (_ctx is not { } ctx)
            {
                return;
            }

            switch (_kind)
            {
                case ContextScopeKind.Scope:
                    if (ctx._scopeStack.Count > 0)
                    {
                        ctx._scopeStack.Pop();
                    }

                    break;
                case ContextScopeKind.Parent:
                    if (ctx._parentStack.Count > 0)
                    {
                        ctx._parentStack.Pop();
                    }

                    break;
                case ContextScopeKind.Boundary:
                    if (ctx._boundaryStack.Count > 0)
                    {
                        ctx._boundaryStack.Pop();
                    }

                    break;
            }
        }
    }
}
