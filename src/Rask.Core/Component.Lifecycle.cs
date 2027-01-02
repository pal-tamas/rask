using System.Buffers;
using System.Runtime.CompilerServices;
using Rask.Core.Components;
using Rask.Core.Diagnostics;
using Rask.Core.Live;

namespace Rask.Core;

public abstract partial class Component
{
    /// <summary>
    ///     The moments of a component. <c>OnMount</c> runs once, before it is first drawn, and reads what it shows; the first HTML waits for
    ///     it. Override a moment, make it <c>async</c>, and what it sets is drawn.
    /// </summary>
    /// <remarks>
    ///     <list type="table">
    ///         <listheader><term>Override</term><description>Runs</description></listheader>
    ///         <item><term><c>OnMount</c></term><description>once, before the first drawing</description></item>
    ///         <item><term><c>OnUpdated</c></term><description>at first, and when a caller or the address hands it another value; not for a change of its own, unless that moved the address</description></item>
    ///         <item><term><c>OnFirstRender</c></term><description>once, when its elements are in the page: for work in the browser that needs them</description></item>
    ///         <item><term><c>OnRendered</c></term><description>after every drawing</description></item>
    ///         <item><term><c>OnUnmount</c></term><description>once, as it leaves the page, its children first: let go of what it took</description></item>
    ///     </list>
    ///     <para>
    ///         What stands before the first <c>await</c> runs before the first drawing. After each <c>await</c> of a moment the component is
    ///         drawn again. A handler differs: the page is sent when it is done, or after 150 ms.
    ///     </para>
    ///     <code source="LifecycleHooks.cs">Every moment counted: https://rask.sh/docs/lifecycle/</code>
    ///     <code source="LifecycleCycle.cs">A component put in and taken out: https://rask.sh/docs/lifecycle/</code>
    ///     <para><b>How long it lives</b></para>
    ///     <para>
    ///         A component stays the same one while its parent goes on writing it in the same place, or under the same <c>Key</c>. A page
    ///         whose address changes in one of its values stays too, and gets <c>OnUpdated</c>. A tab out of sight for five minutes lets its
    ///         page go, and opens it anew when it is looked at.
    ///     </para>
    ///     <para>
    ///         <c>CancellationToken</c> ends with the component. Rask's own calls end with it by themselves; hand it to <c>HttpClient</c>
    ///         and its like. A component that is <c>IDisposable</c> or <c>IAsyncDisposable</c> is disposed after <c>OnUnmount</c>.
    ///     </para>
    ///     <code source="Cancellation.cs">Work cancelled as its component leaves: https://rask.sh/docs/lifecycle/</code>
    ///     <code source="DisposalSync.cs">Dispose as a component leaves: https://rask.sh/docs/lifecycle/</code>
    ///     <code source="DisposalAsync.cs">The same, awaited: https://rask.sh/docs/lifecycle/</code>
    ///     <code source="DisposalUnmount.cs">OnUnmount beside Dispose: https://rask.sh/docs/lifecycle/</code>
    ///     <para><b>Services in an event</b></para>
    ///     <para>
    ///         Each click gets the app's scoped services fresh, as a request does. <c>Current.Service&lt;ShopDb&gt;()</c> in a handler or a
    ///         moment is this event's; what the constructor takes is the page's, for as long as the page is open. Never keep one of an event
    ///         in a field: at the next click it is disposed.
    ///     </para>
    ///     <para><b>Not before it is seen</b></para>
    ///     <para><c>Lazy.Placeholder(P["Loading"])[SalesFigures]</c> begins a component when the reader has scrolled to it.</para>
    ///     <para><b>The common mistake</b></para>
    ///     <para>
    ///         A loop in <c>OnMount</c>. The page waits for it to end. Data that must stay fresh is a
    ///         <see href="https://rask.sh/docs/query/">query</see>, which reads again by itself after a save.
    ///     </para>
    /// </remarks>
    /// <example>
    ///     <code><![CDATA[
    /// [Route("/forecast/{Town}")]
    /// public sealed partial class ForecastPage : Component
    /// {
    ///     private string? _forecast;
    ///
    ///     public string Town { get; set; } = "";
    ///
    ///     protected override async Task OnUpdated()
    ///     {
    ///         _forecast = null;
    ///         _forecast = await Cache.Remember($"forecast-{Town}", () => Load(Town)).For(10.Minutes);
    ///     }
    ///
    ///     protected override Component? Render() => _forecast is null ? P["Loading"] : P[_forecast];
    ///
    ///     private static Task<string> Load(string town) => Task.FromResult($"Sun over {town}");
    /// }
    ///     ]]></code>
    /// </example>
    /// <page address="lifecycle" title="Lifecycle" group="Frontend" order="7" steps="none" search="Component lifecycle in C#: load, update, clean up" />
    protected virtual Task OnMount() => Task.CompletedTask;

    /// <summary>
    ///     Runs when a parent passes this component new values — and once on mount, so a component whose data
    ///     depends on a prop needs only this: <c>protected override async Task OnUpdated() =&gt; _product = await Product.Where(p =&gt; p.Id == Id).FirstOrDefault();</c>
    /// </summary>
    /// <remarks>Not for this component's own state changes, which simply render again.</remarks>
    protected virtual Task OnUpdated() => Task.CompletedTask;

    /// <summary>
    ///     Runs once, after this component is first in the page — where browser work that needs its elements
    ///     starts: <c>protected override async Task OnFirstRender() =&gt; _watch = await resize.Observe(_box, OnResize);</c>
    /// </summary>
    /// <remarks>Not while a page is prerendered: no browser is there. What the page's own HTML needs is loaded in <see cref="OnMount" />.</remarks>
    protected virtual Task OnFirstRender() => Task.CompletedTask;

    /// <summary>
    ///     Runs after every render, the first included (after <see cref="OnFirstRender" />) — to keep something
    ///     outside Rask in step with what was just rendered. Not while a page is prerendered.
    /// </summary>
    protected virtual Task OnRendered() => Task.CompletedTask;

    /// <summary>
    ///     Runs once when this component leaves the tree — navigation away, its parent's subtree torn down, or
    ///     the session ending. Symmetric with <see cref="OnMount" />.
    /// </summary>
    /// <remarks>
    ///     The component's <see cref="CancellationToken" /> is still live here and cancelled right after. Awaited
    ///     on asynchronous teardown (a session disposing); on a synchronous one it runs on, and a fault is logged.
    ///     <see cref="StateHasChanged()" /> inside it does nothing — the component is leaving.
    ///     A call to the browser ends at once when the page is closed: <c>JSDisconnectedException</c>, or <c>JSException</c> for one
    ///     already on its way. Neither is logged.
    /// </remarks>
    protected virtual Task OnUnmount() => Task.CompletedTask;

    /// <summary>
    ///     Whether this component has left the tree. Read by <c>QuiescenceScope</c> so a server
    ///     render stops waiting on work whose owner was unmounted mid-pass.
    /// </summary>
    internal bool IsUnmountedInternal => Live.IsUnmounted;

    /// <summary>
    ///     The render pass this root is in, as stamped by <see cref="BeginHandlerGeneration" />; zero on a
    ///     component that has never been a render root. Read without allocating the live state.
    /// </summary>
    internal long RenderGenerationInternal => _live?.HandlerState?.Generation ?? 0;


    /// <summary>
    ///     Whether <paramref name="type" /> stands in the page the last render walk rooted here made: a component the walk drew, or one it
    ///     served from the render cache, which it draws nothing of.
    /// </summary>
    internal bool MountedTypeInLastRender(Type type) =>
        Live.MountedTypes?.Contains(type) == true || Live.AliveNow?.Any(component => component.GetType() == type) == true;

    internal void RaiseLifecycleBeforeRender(bool propsChanged)
    {
        var firstRender = !Live.HasInitialized;
        if (firstRender)
        {
            Live.HasInitialized = true;
            LiveListeners.Mounted(this);
            InvokeAsyncLifecycleWithRendering(OnMount, isLoad: true);
        }

        if (firstRender || propsChanged)
        {
            Live.PropsDirty = true;
            InvokeAsyncLifecycleWithRendering(OnUpdated, isLoad: true);
        }
    }

    /// <summary>
    ///     Called by the walk where it meets this component: runs a load that faulted again, once the boundary
    ///     that took the fault shows its children again — "Try again", or the reader coming back.
    /// </summary>
    /// <remarks>
    ///     Here and not where the parent renders: a parent with nothing new to draw is served from its cache,
    ///     and the walk still passes through its children. Never while the walk has yet to hand over the fault.
    /// </remarks>
    internal void LoadAgainOnceRecovered()
    {
        if (Boundary is not { Error: null } || HeldHookFault.Holds(this) || !FaultedLoads.Take(this))
        {
            return;
        }

        Live.StateDirty = true;
        InvokeAsyncLifecycleWithRendering(OnMount, isLoad: true);
        InvokeAsyncLifecycleWithRendering(OnUpdated, isLoad: true);
    }

    /// <summary>
    ///     Runs this component's loads again — <see cref="OnMount" /> and <see cref="OnUpdated" /> — as if it had just come
    ///     onto the page: the reader's reload after a write was refused over what it loaded by hand (ChangedMeanwhile).
    /// </summary>
    internal void LoadAgain()
    {
        if (IsTornDown)
        {
            return;
        }

        Live.StateDirty = true;
        InvokeAsyncLifecycleWithRendering(OnMount, isLoad: true);
        InvokeAsyncLifecycleWithRendering(OnUpdated, isLoad: true);
    }

    internal void RaiseOnRendered(bool publishOnly = false)
    {
        // publishOnly: this is the render walk triggered by a previous OnRendered
        // continuation's auto-rerender. Skip OnRendered on components
        // that already rendered at least once — re-entering the hook would re-await
        // whatever it awaits (e.g. js.InvokeVoidAsync), enqueue another pending task,
        // schedule another publish render, complete → loop. First-time renders still
        // fire so newly-mounted components on the same walk get their first
        // OnRendered(firstRender:true) — they don't have a prior continuation in flight,
        // so they can't loop.
        var firstRender = !GetLifecycleFlag(FlagHasRenderedOnce);
        if (publishOnly && !firstRender)
        {
            return;
        }

        SetLifecycleFlag(FlagHasRenderedOnce, true);
        // Called directly rather than through a Func: this runs for every component on every render, and a
        // method-group delegate would allocate each time.
        if (firstRender)
        {
            AfterRendered(OnFirstRender());
        }

        AfterRendered(OnRendered());
    }

    private void AfterRendered(Task task)
    {
        if (task.IsCompleted)
        {
            if (task.IsFaulted)
            {
                ReportLifecycleFault(this, task.Exception);
            }

            return;
        }

        // Auto-rerender on continuation completion so users get Mount-style
        // "mutate state after the await and it paints" without explicit StateHasChanged.
        // RequestPublishRender flags the resulting walk as publishOnly so the
        // publish render skips this same hook on every already-rendered component (see
        // top of method). Without that flag, multi-component trees cascade infinitely:
        // A's publish render fires B's OnRendered, B's continuation publishes,
        // which fires A's OnRendered again, ad infinitum.
        // Discarded on purpose: the continuation IS the work, and nothing awaits it (RASK093).
        _ = task.ContinueWith(static (t, state) =>
        {
            var comp = (Component)state!;
            if (t.IsFaulted)
            {
                ReportLifecycleFault(comp, t.Exception);
                return;
            }

            if (t.IsCanceled)
            {
                return;
            }

            if (comp.Live.IsUnmounted)
            {
                return;
            }

            var handle = comp.RenderHandle;
            if (handle is null)
            {
                return;
            }

            comp.Live.StateDirty = true;
            handle.Asked(comp);
            _ = handle.RequestPublishRender();
        }, this, TaskContinuationOptions.ExecuteSynchronously);
    }

    // A scoped-script callback arriving from the browser (ScopedScript.Callback): runs like a lifecycle
    // hook — a render after each await — and a synchronous one paints once it returns, which a hook does
    // not need because the render walk that called it is already painting.
    //
    // It runs in order with the session's event handlers (IRenderHandle.RunInOrder), so a timer's callback cannot
    // change state underneath a click being handled.
    internal void RunFromScript(Func<Task?> invoke)
    {
        if (IsTornDown)
        {
            return;
        }

        if (RenderHandle is { } handle)
        {
            handle.RunInOrder(() => RunScriptCallback(invoke));
        }
        else
        {
            _ = RunScriptCallback(invoke);
        }
    }

    // The same, run at once and finished when the callback is: for one the browser awaits (a lock's), whose caller is
    // itself awaiting the browser, so queueing it in order would wait on that caller forever.
    internal Task RunFromScriptNow(Func<Task?> invoke) => IsTornDown ? Task.CompletedTask : RunScriptCallback(invoke);

    /// <summary>Unmounted or disposed — what a script-side registration made now would never be released from.</summary>
    internal bool IsTornDown => _live is { IsUnmounted: true } or { IsDisposed: true };

    private Task RunScriptCallback(Func<Task?> invoke)
    {
        if (IsTornDown)
        {
            return Task.CompletedTask;
        }

        Task? running = null;
        InvokeAsyncLifecycleWithRendering(() =>
        {
            try { running = invoke(); }
            catch (Exception ex) { running = Task.FromException(ex); }

            if (running is null || running.IsCompletedSuccessfully)
            {
                StateHasChanged();
                return Task.CompletedTask;
            }

            return running;
        });

        return running ?? Task.CompletedTask;
    }

    private void InvokeAsyncLifecycleWithRendering(Func<Task> invoke, bool isLoad = false)
    {
        var prev = SynchronizationContext.Current;

        // Resolved HERE, on the render walk, and handed to the context — because this is the only
        // place it is knowable. The walk runs inside the pass's own flow, so the AsyncLocal is
        // exact; LifecycleSyncContext.Post runs on whichever thread finished the awaited task,
        // where it is not (see the field it is stored in). One lookup now serves both the context
        // and the Track below, which used to do its own.
        var quiescence = QuiescenceScope.Current;

        // A hook a session's walk starts is part of that walk's event, held below once the hook has started; what comes
        // back through its context before then waits for the hold (LifecycleSyncContext.AwaitsHold).
        var walk = LiveRenderContext.CurrentSync;
        var render = walk is { Handle: LiveSessionBase } ? walk : null;
        var ctx = new LifecycleSyncContext(this, quiescence)
        {
            IsLoad = isLoad,
            AwaitsHold = render is not null,
            Depth = (ushort)(walk?.Handle?.RendersInARow ?? 0),
        };
        var carried = EventServices.Carried;
        SynchronizationContext.SetSynchronizationContext(ctx);
        Task task;
        try
        {
            // The walk's own turn when a walk starts it; a script's callback starts it on a thread of its own.
            using var turn = PageTurn.Take(RenderHandle?.Turn, GetType(), "a lifecycle hook");
            task = invoke();
        }
        catch
        {
            // Work the hook detached before it threw still comes back: nothing will be held for it to wait on.
            ctx.Held();
            throw;
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prev);

            // A hook that is not async keeps no flow of its own: what it resolved is its component's, not the walk's.
            EventServices.Restore(carried);
        }

        if (task.IsCompleted)
        {
            ctx.HookDone = true;
            ctx.Held();
            if (task.IsFaulted)
            {
                ReportLifecycleFault(this, task.Exception, beforeItsFirstAwait: true);
                NoteFaultedLoad(this, isLoad);
            }

            return;
        }

        PaintAndHold(task, ctx, quiescence, render);
    }

    // A hook still running: its end paints the page, the pass it started in waits for that paint, and the session's
    // event holds the hook's part until it is done — whereupon what came back through its context goes on.
    private void PaintAndHold(Task task, LifecycleSyncContext ctx, QuiescenceScope? quiescence, LiveRenderContext? render)
    {
        var painted = task.ContinueWith(PaintAfterHook, (this, ctx), TaskContinuationOptions.ExecuteSynchronously);

        // Tracked on the PAINT, never on the hook's own Task — the ordering guarantee the wave loop
        // rests on, and the second half of #932's fix (#1037).
        //
        // The hook's Task completes one statement before the continuation above requests the render
        // that shows its data, and both continuations run ExecuteSynchronously, so tracking the hook
        // directly published a task that completed inside the window it exists to close: the loop
        // could wake on it, re-render the still-clean child, find nothing pending and serve the
        // placeholder at 200 with nothing marked timed out. Post closes that window for itself with
        // an explicit gate — but Post never runs for a hook whose awaits are all ConfigureAwait(false),
        // which is what library code is normally advised to write. Chaining the tracked wrapper onto
        // the terminal continuation closes it for BOTH paths, and costs nothing: this is the same two
        // continuations as before, in series rather than in parallel.
        //
        // Order here is safe either way. If the hook completes before this line, the continuation
        // above has already run inline and requested the render, so what gets registered is a
        // settled task and the loop simply takes one more wave over correct state.
        quiescence?.Track(painted, this);

        // A cached fragment being walked around this hook holds its markup back until the hook has painted.
        Components.Cached.NoteWork(painted);

        // The hook is part of the event whose render started it, and that event's services stay its own until it is
        // done — a navigation has long been sent by the time a slow read comes back.
        if (render is { Handle: LiveSessionBase session })
        {
            try
            {
                session.HoldEvent(painted, this, render, ctx);
            }
            finally
            {
                ctx.Held();
            }
        }
    }

    // LifecycleSyncContext renders after each in-method await. The terminal render
    // here is the fallback for hooks that return a Task without awaiting it AND for
    // ConfigureAwait(false)-only chains where Post never fires. When the user's last
    // statement IS an await (the common case), Post already fired StateHasChanged
    // for it — and the user's method body returns inside d(state), transitioning the
    // task to Completed while still inside the Post lambda. ExecuteSynchronously
    // would then fire THIS callback inline before Post's own StateHasChanged runs,
    // producing two renders back-to-back. ctx.PostFired lets us short-circuit in
    // that case.
    private static void PaintAfterHook(Task t, object? state)
    {
#pragma warning disable S8969 // the compiler needs it: unboxing an object? is CS8605 without it
        var (comp, ctx) = ((Component, LifecycleSyncContext))state!;
#pragma warning restore S8969
        ctx.HookDone = true;
        if (t.IsFaulted)
        {
            ReportLifecycleFault(comp, t.Exception);
            NoteFaultedLoad(comp, ctx.IsLoad);
        }

        // Drawn after none of its awaits: once then, as it ends, however it ends.
        if (!comp.RedrawnAfterAwaits)
        {
            comp.StateHasChangedAfter(ctx, ended: true);
            return;
        }

        if (t.IsFaulted || t.IsCanceled)
        {
            return;
        }

        if (ctx.PostFired)
        {
            // Post's own StateHasChanged comes once the continuation returns, but the paint this callback ends is
            // complete before then, and what waits on it may walk in that gap: a session's render on another thread,
            // a Cached fragment deciding its markup is final. Dirty now, that walk draws the state the hook just set
            // rather than serving the render cache's placeholder — which a fragment would then store for everyone.
            if (!comp.IsTornDown)
            {
                comp.MarkDirtyForFrame();
            }

            return;
        }

        comp.StateHasChangedAfter(ctx);
    }

    private static void NoteFaultedLoad(Component comp, bool isLoad)
    {
        if (isLoad && !comp.IsTornDown)
        {
            FaultedLoads.Note(comp);
        }
    }

    private static ErrorBoundary? ResolveHandlerBoundary(Component owner) =>
        owner as ErrorBoundary ?? owner.Boundary;

    // A faulted async lifecycle hook reaches its boundary through the task, not through a catch around the user's
    // code, so a debugger never reports it — unlike a handler's exception (see TryInvokeHandlerAsync), which it
    // stops on by itself. The attribute says this method is not the user handling the exception, and the
    // BreakForUserUnhandledException call asks the debugger to stop with it in hand; its stack still names the
    // throw line. Verified under VS Code's F5: this is the only stop such a fault produces. Standard .NET API,
    // doing nothing without a debugger attached.
    [System.Diagnostics.DebuggerDisableUserUnhandledExceptions]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ReportLifecycleFault(Component comp, AggregateException? ex, bool beforeItsFirstAwait = false)
    {
        // A hook still waiting for its page as the reader closes it has failed at nothing.
        if ((ex?.InnerException ?? ex) is { } actual && !PageGone.Ended(actual))
        {
            ReportHookFault(comp, actual, beforeItsFirstAwait);
        }
    }

    [System.Diagnostics.DebuggerDisableUserUnhandledExceptions]
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ReportHookFault(Component comp, Exception actual, bool beforeItsFirstAwait = false)
    {
        // A component that has left the page has nothing to show an error on, and its boundary now holds the
        // page the visitor went to. Leaving cancels its load, and a provider may report that cancellation as a
        // failure of its own (EF's execution strategy does), so this is ordinary: recorded, never displayed.
        if (comp.IsTornDown)
        {
            RaskDevToolsHook.Active?.ComponentFaulted(comp, actual, ErrorSource.Lifecycle, caught: false);
            RaskDiagnostics.Report(
                RaskLogLevel.Information,
                "Rask.Lifecycle",
                $"Rask lifecycle hook on {comp.GetType().Name} faulted after it left the page",
                actual);
            return;
        }

        if (HoldUntilWalked(comp, actual, beforeItsFirstAwait))
        {
            return;
        }

        // Prefer the boundary: it'll re-render with the fallback. Fall back to a diagnostics
        // report only when there is no ancestor boundary, so a faulting hook is never silent.
        var boundary = comp.Boundary;
        if (boundary is not null)
        {
            System.Diagnostics.Debugger.BreakForUserUnhandledException(actual);
            RaskDevToolsHook.Active?.ComponentFaulted(comp, actual, ErrorSource.Lifecycle, caught: true);
            boundary.Trip(actual, ErrorSource.Lifecycle);
            return;
        }

        ReportUnboundedFault(comp, actual);
    }

    // The walk stamps a component's boundary where it meets it, and OnMount / OnUpdated start before that. A
    // fault from one of them that early waits for the walk (HeldHookFault): it is already on its way when the
    // hook threw before its first await — and then it takes the fault whether or not a boundary is stamped,
    // so the page that pass draws is the fallback — and it is asked for when the hook threw on another thread.
    private static bool HoldUntilWalked(Component comp, Exception fault, bool beforeItsFirstAwait)
    {
        var walkIsComing = beforeItsFirstAwait && LiveRenderContext.CurrentSync is not null;
        if (!walkIsComing && comp.HasBeenWalked)
        {
            return false;
        }

        HeldHookFault.Hold(comp, fault);
        if (walkIsComing)
        {
            return true;
        }

        // The walk may have passed the component while its fault was being put down, and a page rendered once
        // has no second walk to come for it: taken back, it is reported as any fault after the walk is.
        if (comp.GetLifecycleFlag(FlagMetByTheWalk) && HeldHookFault.Take(comp) is not null)
        {
            return false;
        }

        comp.StateHasChanged();
        return true;
    }

    private bool HasBeenWalked =>
        Boundary is not null || GetLifecycleFlag(FlagMetByTheWalk) || GetLifecycleFlag(FlagHasRenderedOnce);

    /// <summary>
    ///     Called by the walk where it meets this component, its boundary just stamped: from here a hook's fault
    ///     is reported where it lands, and one that was waiting for the walk is thrown to the boundary.
    /// </summary>
    internal void MetByTheWalk()
    {
        if (!GetLifecycleFlag(FlagMetByTheWalk))
        {
            SetLifecycleFlag(FlagMetByTheWalk, true);

            // A hook faulting on another thread holds its fault and then reads this flag, while the walk
            // sets the flag and then asks for a held fault. The fence makes one of the two see the other.
            Interlocked.MemoryBarrier();
        }

        if (HeldHookFault.Any)
        {
            ThrowHeldHookFault();
        }
    }

    // Throws the fault a hook of this component left waiting, so the boundary around it takes it as it takes a
    // fault of its render.
    private void ThrowHeldHookFault()
    {
        if (HeldHookFault.Take(this) is not { } fault)
        {
            return;
        }

        if (Boundary is null)
        {
            ReportUnboundedFault(this, fault);
            return;
        }

        System.Diagnostics.Debugger.BreakForUserUnhandledException(fault);
        RaskDevToolsHook.Active?.ComponentFaulted(this, fault, ErrorSource.Lifecycle, caught: true);
        HeldHookFault.Throwing(fault);
        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(fault);
    }

    // Leaving: a failed load has nothing to be tried again for, and a fault no walk came for is recorded as
    // any fault of a component that has left is.
    private void ForgetFaultsOnLeaving()
    {
        FaultedLoads.Take(this);
        if (HeldHookFault.Take(this) is { } fault)
        {
            ReportHookFault(this, fault);
        }
    }

    private static void ReportUnboundedFault(Component comp, Exception fault)
    {
        RaskDevToolsHook.Active?.ComponentFaulted(comp, fault, ErrorSource.Lifecycle, caught: false);
        RaskDiagnostics.Report(
            RaskLogLevel.Error,
            "Rask.Lifecycle",
            $"Rask lifecycle hook on {comp.GetType().Name} faulted",
            fault);
    }
}
