using System.Runtime.CompilerServices;

namespace Rask.Core.Live;

internal sealed class LifecycleSyncContext : SynchronizationContext, ICancellingContext, IHookContext
{
    private readonly Component _component;

    /// <summary>The component whose hook runs under this context.</summary>
    internal Component Component => _component;

    // The quiescence pass this hook belongs to, CAPTURED BY THE RENDER WALK that started it —
    // never resolved from inside Post.
    //
    // Post cannot resolve it. The runtime restores the awaiter's captured ExecutionContext around
    // the CONTINUATION, not around the SynchronizationContext.Post that schedules it, so an
    // AsyncLocal read here sees whatever the completing thread happened to carry — which is the
    // timer or pool thread that finished the awaited task, not the render. What that produced:
    //
    //   * usually null, so the paint gate below was never registered at all and the wave loop was
    //     free to snapshot in the one-line window the gate exists to close (#932); or
    //   * a STRANGER — QuiescenceScope's thread-static fallback holding another request's scope on
    //     that pool thread — so this render's work was registered against someone else's pass.
    //
    // Both are silent: the page answers 200 carrying its placeholder, nothing is marked timed out
    // and no fault is raised anywhere. Handing the scope in from the walk, where it is a fact
    // rather than an inference, is what makes the gate reliable. The field is the eight bytes that
    // buys it.
    private readonly QuiescenceScope? _quiescence;

    public LifecycleSyncContext(Component component, QuiescenceScope? quiescence)
    {
        PageReads.Register();
        _component = component;
        _quiescence = quiescence;
    }

    // A lifecycle hook — Mount, Updated — runs its synchronous part and every continuation under this context, so it is
    // where a static call made from one finds the component it is cancelled with (Ambient.CancellationToken). Read on
    // demand, rather than pushed per mount: most hooks are the empty default.
    CancellationToken ICancellingContext.CancellationToken => _component.LifetimeTokenInternal;

    // Set the first time Post runs. InvokeAsyncLifecycleWithRendering's terminal
    // ContinueWith reads this to suppress its own StateHasChanged when Post already
    // fired one for the in-method await — otherwise the Post path and the terminal
    // ContinueWith both render back-to-back whenever the last statement of the user
    // hook is an await.
    internal bool PostFired { get; private set; }

    /// <summary>
    ///     Whether the hook itself has finished: a continuation through this context from then on is work it detached,
    ///     coming back, and gets none of the hook's services once its part is done (<see cref="EventServices" />). A bool
    ///     beside the two above, so the context is no bigger for it.
    /// </summary>
    internal bool HookDone
    {
        get => Volatile.Read(ref _hookDone);
        set => Volatile.Write(ref _hookDone, value);
    }

    private bool _hookDone;

    /// <summary>Whether the hook is one that loads — <c>OnMount</c>, <c>OnUpdated</c> — which a recovered boundary runs again.</summary>
    internal bool IsLoad { get; init; }

    /// <summary>
    ///     How many renders in a row the walk that started the hook was (<see cref="IRenderHandle.RendersInARow" />): the
    ///     one the hook asks for is one more. Two bytes in the context's padding.
    /// </summary>
    internal ushort Depth { get; init; }

    int IHookContext.Depth => Depth;

    PageTurn? IHookContext.Turn => _component.RenderHandle?.Turn;

    // How often the hook has asked for a render, up to where it polls: the last byte of the padding. A hook's stretches come
    // one after another; two that a WhenAll let overlap may count as one, which only makes a poll of it a moment later.
    private byte _asked;

    /// <inheritdoc />
    public bool Polls()
    {
        if (_asked >= RenderPace.Streak)
        {
            return true;
        }

        _asked++;
        return false;
    }

    /// <summary>
    ///     Whether the walk that started the hook has yet to hold the hook's part of its event: until it has
    ///     (<see cref="Held" />), what comes back through this context waits. A bool in the context's padding: the
    ///     context is no bigger for it.
    /// </summary>
    /// <remarks>
    ///     A hook's first await can come back on another thread before the walk, one statement on, has held the event:
    ///     what the continuation resolved then belonged to a part nothing held, and an event that ended in that moment
    ///     disposed its scope under the running hook — <c>ObjectDisposedException: IServiceProvider</c> from
    ///     <c>Current.Service&lt;T&gt;()</c>. Waiting the moment out puts the hold first, always.
    /// </remarks>
    internal bool AwaitsHold
    {
        get => Volatile.Read(ref _awaitsHold);
        init => _awaitsHold = value;
    }

    private bool _awaitsHold;

    // The continuations that came back before the walk had held the event, waiting for it. Beside the context, as
    // the event's own tables are: a field there would cost every hook for what a few, on a loaded machine, ever need.
    private static readonly ConditionalWeakTable<LifecycleSyncContext, Waiting> WaitingForHold = new();

    // Whether a continuation of this hook has waited: until one has, its hold costs no lookup. The hook's own, beside the
    // two bools above in the context's padding — a process-wide flag would make every hook's hold look its table up once
    // any hook anywhere had waited, so what one session's hold did would hang on what another's did.
    private bool _waited;

    /// <summary>Whether a continuation of this hook has waited for its hold.</summary>
    internal bool Waited => Volatile.Read(ref _waited);

    // CreateCopy is invoked along ExecutionContext capture paths; our Post explicitly
    // SuppressFlow()s ExecutionContext propagation, so the runtime never reaches this
    // along the await chains we care about. A fresh copy with PostFired=false is safe —
    // but it must carry the same pass, or a copy would lose the gate exactly as Post used to.
    public override SynchronizationContext CreateCopy() =>
        new LifecycleSyncContext(_component, _quiescence) { IsLoad = IsLoad, Depth = Depth };

    public override void Post(SendOrPostCallback d, object? state)
    {
        if (AwaitsHold && WaitForHold(this, d, state))
        {
            return;
        }

        PostNow(d, state);
    }

    /// <summary>
    ///     The walk has held the hook's part of its event, or has nothing to hold: what came back through this context
    ///     before then goes on now.
    /// </summary>
    internal void Held()
    {
        // Nothing waits on a context no walk holds for: the hook of a render no session is making.
        if (!AwaitsHold)
        {
            return;
        }

        Volatile.Write(ref _awaitsHold, false);

        // Between the write and the read: the other half is WaitForHold's, so at least one of the two sees the other.
        Interlocked.MemoryBarrier();
        if (Waited)
        {
            GoOn();
        }
    }

    // Parks a continuation until Held: false when the hold has come since, and it goes on now.
    internal static bool WaitForHold(LifecycleSyncContext hook, SendOrPostCallback d, object? state)
    {
        Volatile.Write(ref hook._waited, true);
        var waiting = WaitingForHold.GetValue(hook, static _ => new Waiting());
        lock (waiting)
        {
            if (waiting.Released)
            {
                return false;
            }

            waiting.Posts.Add((d, state));
        }

        // A hold that came between the check in Post and the park above may have found nothing parked yet.
        Interlocked.MemoryBarrier();
        if (!hook.AwaitsHold)
        {
            hook.GoOn();
        }

        return true;
    }

    private void GoOn()
    {
        if (!WaitingForHold.TryGetValue(this, out var waiting))
        {
            return;
        }

        List<(SendOrPostCallback Callback, object? State)> posts;
        lock (waiting)
        {
            waiting.Released = true;
            posts = waiting.Posts;
            waiting.Posts = [];
        }

        foreach (var (callback, state) in posts)
        {
            PostNow(callback, state);
        }
    }

    private void PostNow(SendOrPostCallback d, object? state)
    {
        // Set before scheduling Task.Run: the user's continuation can transition the
        // hook's Task to Completed inline, which inline-fires the terminal ContinueWith
        // BEFORE we return to the line that calls StateHasChanged below. The terminal
        // callback reads PostFired to decide whether to skip — so the flag must already
        // be true by the time d(state) runs.
        PostFired = true;

        // Handed in by the walk. Never QuiescenceScope.Current — see the field.
        var quiescence = _quiescence;

        // A gate the quiescence loop can wait on, registered HERE — before anything can complete.
        //
        // The hook's own Task is not enough, and the gap is exactly one line wide. The user's method
        // body returns inside d(state) below, which transitions that Task to Completed while still
        // inside this lambda — one line BEFORE StateHasChanged() runs. QuiescentRender.Run waits
        // on the hook Task, so it can wake in that window, re-render, find nothing pending and serve
        // the page. The data resolved; the render that would have shown it had not happened yet.
        //
        // What that produced was a page served with its placeholder, at 200, well inside the budget,
        // with nothing marked as timed out and no fault anywhere — a server-rendered page whose data
        // silently did not make it (#932). It reproduced as roughly one run in six under load and never
        // in isolation, because it needs this Task.Run to be scheduled late.
        //
        // Registering before Task.Run is what makes it airtight: Post always runs before the
        // continuation it schedules, so the loop cannot snapshot between the two. TrackExternal is a
        // no-op on a scope that has already been disposed.
        var rendered = quiescence is null
            ? null
            : new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        if (rendered is not null)
        {
            quiescence!.TrackExternal(rendered.Task, _component);
        }

        // Suppress ExecutionContext flow so the continuation thread does NOT inherit
        // LiveSession.InHandlerScope=true. If it did, RequestRender() would render
        // inline without acquiring the lock — re-entering an in-progress render.
        using (ExecutionContext.SuppressFlow())
        {
            // Discarded on purpose: this is the continuation itself, with nothing to await it (RASK093).
            // Never skipped, so no token: its finally is what opens the render gate.
            _ = Task.Run(() => RunContinuation(d, state, quiescence, rendered), CancellationToken.None);
        }
    }

    private void RunContinuation(
        SendOrPostCallback d, object? state, QuiescenceScope? quiescence, TaskCompletionSource? rendered)
    {
        try
        {
            // Restore ONLY the quiescence scope, never the whole ExecutionContext: the
            // suppression in Post exists to keep InHandlerScope from crossing, and undoing it
            // would reintroduce the lock-bypassing re-entrant render it was added to prevent.
            using var scope = QuiescenceScope.Enter(quiescence);
            Continue(d, state);
            _component.StateHasChangedAfter(this);
        }
        finally
        {
            // In a finally, and unconditionally: a hook that throws must not leave the initial
            // render waiting on a gate nothing will ever open. The fault is already routed to
            // the nearest ErrorBoundary by the caller.
            rendered?.TrySetResult();
        }
    }

    // One stretch of the hook, up to its next await, in the page's turn: no repaint draws what it is halfway through.
    private void Continue(SendOrPostCallback d, object? state)
    {
        using var turn = PageTurn.Take(_component.RenderHandle?.Turn, _component.GetType(), "a lifecycle hook");
        var prev = Current;
        SetSynchronizationContext(this);
        try { d(state); }
        finally { SetSynchronizationContext(prev); }
    }

    public override void Send(SendOrPostCallback d, object? state) => d(state);

    private sealed class Waiting
    {
        public List<(SendOrPostCallback Callback, object? State)> Posts { get; set; } = [];

        public bool Released { get; set; }
    }
}
