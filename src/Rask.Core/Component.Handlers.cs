using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using Rask.Core.Components;
using Rask.Core.Forms;
using Rask.Core.Live;
using Rask.Core.Messaging;

namespace Rask.Core;

public abstract partial class Component
{
    internal string RegisterHandler(Delegate handler) =>
        RegisterHandler(handler, this);

    internal string RegisterHandler(Delegate handler, Component owner, HandlerItem item = default)
    {
        // Two roles, kept deliberately separate:
        //
        //  * slotComponent — CurrentParent, i.e. the component whose SUBTREE this element is being
        //    serialized in. It anchors the numbering: each component numbers the handlers appearing in
        //    its own subtree 0, 1, 2… in walk order, so nothing outside that subtree can renumber them.
        //    Note "serialized in", not "rendered by": an element built in a parent's Render() and passed
        //    into a wrapper as indexer children serializes inside the WRAPPER's scope and takes a slot
        //    there. So `Card()[cond ? Button(a) : null, Button(b)]` still renumbers Button(b) when the
        //    condition flips — the renumbering is bounded to that one wrapper rather than running to the
        //    end of the page, which is the guarantee, and it is what CleanSubtreeCache relies on.
        //  * dispatchOwner — the component to dirty-mark after the handler runs. For lambdas / method
        //    groups that close over `this` inside a Component subclass (a lambda bumping a field,
        //    a method group handed to OnAnySubmit), DelegateOwner resolves the component that owns the state, so
        //    an element built in ComponentA.Render() but rendered inside ComponentB's subtree (passed
        //    as a child of a composite wrapper) still re-renders A. It also unwraps a closure that
        //    captured `this` alongside a local (`() => _active = index`).
        //
        // Anchoring the SLOT to that resolved target instead would undo the whole point: a callback
        // passed down into a wrapper would consume a slot on the component it was passed FROM, and so
        // shift that component's own ids from outside its own render.
        var slotComponent = owner;

        // A callback a component was handed runs whatever its parent handed it last: the slot, and the dispatch, take
        // that one, so a press is judged by the row it is over now (LatestHandler).
        var written = handler;
        handler = LatestHandler.Now(handler);
        var dispatchOwner = DelegateOwner.Resolve(handler) is { } target ? target : owner;

        // `this` is always the render root — LiveRenderContext.RegisterHandler dispatches to _root — so
        // the id source, the generation and the handler map all live on one node.
        var rootState = Live.HandlerState ??= new HandlerState();
        var map = Live.Handlers ??= new Dictionary<string, (Component, Delegate)>(StringComparer.Ordinal);

        var slotState = slotComponent.Live.HandlerState ??= new HandlerState();

        MintUnder(slotState, rootState);

        // Per-component slot index, reset the first time this component registers in a given root
        // render. The generation stamp (rather than a "reset me" call at scope entry) is what keeps a
        // component that somehow gets walked twice in one frame numbering forward instead of reusing
        // its own slots.
        if (slotState.Stamp != rootState.Generation)
        {
            BeginSlotRun(slotComponent, slotState, rootState);
        }

        var index = slotState.LocalCount++;
        slotState.Held = Math.Max(slotState.Held, slotState.LocalCount);
        ref var slot = ref SlotAt(slotState, index);
        var id = slot.Id ??= MintSlotId(rootState, slotComponent, index);
        Settle(ref slot, handler, item, rootState);
        map[id] = (dispatchOwner, handler);
        if (slotState.Followed is not null || !ReferenceEquals(written, handler))
        {
            Follow(slotState, index, ReferenceEquals(written, handler) ? null : written);
        }

        return id;
    }

    // Slot ids are drawn from ONE root's sequence, so a component that arrives under a different
    // root has to re-mint: handing back an id the new root never issued would let the number it
    // does issue next collide, wiring two elements to a single entry in the map. Reachable through
    // ordinary API — rendering the same instance a second time builds a fresh root.
    private static void MintUnder(HandlerState slotState, HandlerState rootState)
    {
        if (ReferenceEquals(slotState.MintedUnder, rootState))
        {
            return;
        }

        slotState.MintedUnder = rootState;
        slotState.Slot0 = default;
        slotState.Rest = null;
        slotState.Stamp = 0;
        slotState.Held = 0;
    }

    // Notes that the slot holds whatever `latest` runs, for a replay of this component's snapshot to read again.
    private static void Follow(HandlerState slotState, int index, Delegate? latest)
    {
        var followed = slotState.Followed ?? [];
        if (index >= followed.Length)
        {
            Array.Resize(ref followed, Math.Max(index + 1, followed.Length * 2));
        }

        followed[index] = latest;
        slotState.Followed = followed;
    }

    private static void BeginSlotRun(Component slotComponent, HandlerState slotState, HandlerState rootState)
    {
        Vacate(slotState, rootState);
        slotState.Stamp = rootState.Generation;
        slotState.LocalCount = 0;
        if (slotState.Forgotten)
        {
            RememberHandlerSlots(slotComponent, slotState, rootState);
        }
    }

    // The slots the last walk did not reach: a list that lost rows leaves its last slots holding the handlers of
    // the page before it. They are said to hold nothing since that walk's page, so an event from that page or a
    // later one does not count them among the handlers the page had (Component.StaleEvents) — counted, the
    // handlers of two pages stood side by side, what the render worked out for each page told them apart, and
    // a click on a row that was still there found no row the same and ran nothing.
    private static void Vacate(HandlerState slotState, HandlerState rootState)
    {
        for (var i = slotState.LocalCount; i < slotState.Held; i++)
        {
            ref var slot = ref SlotAt(slotState, i);
            if (slot.Handler is not { } held)
            {
                continue;
            }

            Remember(ref slot, held, slot.Item, rootState.Version);
            slot.Handler = null;
            slot.Item = default;
        }

        slotState.Held = Math.Min(slotState.Held, slotState.LocalCount);
    }

    /// <summary>
    ///     Open a new handler-slot generation on this render root, telling every component to restart
    ///     its own slot numbering the next time it registers. Called once per live render pass, from
    ///     <see cref="LiveRenderContext" />'s constructor.
    /// </summary>
    internal void BeginHandlerGeneration()
    {
        var state = Live.HandlerState ??= new HandlerState();
        state.Generation = Interlocked.Increment(ref _renderGenerationSource);
    }

    // The id for one of a component's slots: minted the first time a render reaches that slot, then
    // held for the component's lifetime. Existing slots never renumber, which is the invariant the
    // clean-subtree cache rests on — an unchanged component's baked-in ids are still exactly the ids a
    // walk would issue now, no matter what the rest of the page did.
    //
    // A number is never handed to a SECOND COMPONENT. When a component unmounts, its ids simply stop
    // being re-registered, so a stale in-flight event for a removed element resolves to nothing and
    // safely no-ops; a free-list would instead redirect that click to whichever component took the
    // number. The number space therefore grows with CUMULATIVE rather than concurrent slots — but the
    // id STRING is cached per slot, so a steady-state re-render allocates nothing however large the
    // numbers get, and only a brand-new slot past the interned table costs a one-off string.
    //
    // WITHIN one component a slot is still reused: a component that renders [Cancel, Delete] while
    // editing and [Delete] otherwise gives Delete slot 0 — Cancel's — once editing ends. An event says
    // which page it was read from, and the slot remembers since when it has held the handler it holds,
    // so a click on Cancel that arrives late finds no Cancel and runs nothing — Component.StaleEvents.
    //
    // Slot 0 is a field, so the common single-handler component never allocates an array; slots 1..
    // share one geometrically grown array, allocated only when a second handler appears.
    private static ref HandlerSlot SlotAt(HandlerState slotState, int slot)
    {
        if (slot == 0)
        {
            return ref slotState.Slot0;
        }

        var index = slot - 1;
        var rest = slotState.Rest;
        if (rest is null || index >= rest.Length)
        {
            // Double (or jump straight to the needed size) so a component registering many handlers
            // pays O(n) total array allocation, not O(n²). New entries default to unassigned.
            var grown = new HandlerSlot[Math.Max(index + 1, Math.Max(2, (rest?.Length ?? 0) * 2))];
            if (rest is { Length: > 0 })
            {
                Array.Copy(rest, grown, rest.Length);
            }

            slotState.Rest = rest = grown;
        }

        return ref rest[index];
    }

    // A new id, and where it lives: an event that outlived its render is traced back to its slot through this.
    private static string MintSlotId(HandlerState rootState, Component slotComponent, int slot)
    {
        var id = HandlerId(rootState.NextNumber++);
        (rootState.Slots ??= new Dictionary<string, (Component, int)>(StringComparer.Ordinal))[id] = (slotComponent, slot);
        return id;
    }

    // The id already issued for a slot, or null when that slot has never been reached. Capture and
    // replay read through this so neither can mint a number as a side effect.
    private static string? IssuedSlotId(HandlerState state, int slot) => slot switch
    {
        0 => state.Slot0.Id,
        _ when state.Rest is { } rest && slot - 1 < rest.Length => rest[slot - 1].Id,
        _ => null,
    };

    private static string[] BuildSmallHandlerIds(int n)
    {
        var arr = new string[n];
        for (var i = 0; i < n; i++)
        {
            arr[i] = "h" + i;
        }

        return arr;
    }

    // Overflow path for renders with > _smallHandlerIds.Length handlers in one root.
    // The prebake covers 1024 handlers per render — orders of magnitude past anything
    // realistic. When a VirtualizeModel / huge keyed list pushes past that, stackalloc + a
    // direct TryFormat skips the int.ToString allocation that `"h" + n` would force.
    private static string CreateLargeHandlerId(int n)
    {
        Span<char> buf = stackalloc char[12];
        buf[0] = 'h';
        return n.TryFormat(buf[1..], out var written, provider: CultureInfo.InvariantCulture)
            ? new string(buf[..(1 + written)])
            : "h" + n.ToString(CultureInfo.InvariantCulture);
    }

    // The id for slot number n. Shared by issue / capture / replay so all three agree by construction.
    // Unsigned compare so a wrapped (negative) number falls to the format path and yields "h-1" rather
    // than indexing the table out of bounds. Numbers now accumulate over a session's whole life instead
    // of resetting each render, so overflow is reachable in principle — 2^31 slots — where it was not.
    private static string HandlerId(int n) =>
        (uint)n < (uint)_smallHandlerIds.Length ? _smallHandlerIds[n] : CreateLargeHandlerId(n);

    internal ValueTask<bool> TryInvokeHandlerAsync(string id, JsonElement payload)
        => TryInvokeHandlerAsync(id, payload, null, CancellationToken.None);

    // The dispatch entry. Forwarding rather than async on purpose: with no devtools probe attached, the path every
    // event takes gains a static read and a branch — no state-machine field, no timestamp — over calling the core
    // directly. Anything the devtools need lives in ObserveHandlerAsync, which only an attached probe reaches.
    internal ValueTask<bool> TryInvokeHandlerAsync(
        string id, JsonElement payload, IServiceProvider? services, CancellationToken dispatchToken = default)
    {
        if (HeardAsAQuestion(id, payload))
        {
            return ValueTask.FromResult(false);
        }

        return RaskDevToolsHook.Active is { } devTools
            ? ObserveHandlerAsync(devTools, id, payload, services, dispatchToken)
            : TryInvokeHandlerCoreAsync(id, payload, services, dispatchToken);
    }

    // The devtools' view of one dispatch: which component owned the handler, how long it ran, and whether it threw.
    //
    // A fault an ErrorBoundary catches is answered with `true` by the core rather than thrown, so it reaches
    // HandlerEnded without one; the boundary trip itself is what reports it.
    private async ValueTask<bool> ObserveHandlerAsync(
        IRaskDevToolsProbe devTools, string id, JsonElement payload, IServiceProvider? services,
        CancellationToken dispatchToken)
    {
        // Resolved before the invoke: a render the handler triggers rebuilds the handler map.
        if (!TryFindHandler(id, payload, out var entry))
        {
            return false;
        }

        var (owner, _) = entry;
        var start = devTools.HandlerStarting(owner, id, payload);
        try
        {
            var handled = await TryInvokeHandlerCoreAsync(id, payload, services, dispatchToken).ConfigureAwait(false);
            devTools.HandlerEnded(owner, id, start, fault: null);
            return handled;
        }
        catch (Exception ex)
        {
            devTools.HandlerEnded(owner, id, start, ex);
            throw;
        }
    }

    // No explicit debugger break in the catch below, on purpose. A handler's exception leaves the user's code
    // for Rask's, which a debugger with Just My Code already reports as user-unhandled: it stops on the throw
    // line itself. An explicit Debugger.BreakForUserUnhandledException here made it stop a SECOND time at the
    // same line — verified under VS Code's F5 — so the call only added a Continue press.
    private async ValueTask<bool> TryInvokeHandlerCoreAsync(
        string id, JsonElement payload, IServiceProvider? services, CancellationToken dispatchToken)
    {
        if (!TryFindHandler(id, payload, out var entry))
        {
            return false;
        }

        var (owner, handler) = entry;

        // The id said WHICH handler; the frame's own `type` says what it is carrying. An id names a
        // component's slot for that component's lifetime, so a frame that outlived its render usually
        // resolves to the same handler or to nothing at all — but a component that swapped what its
        // slot 0 renders (an input handler this frame, a click handler the next) still lands a stale
        // `input` message on a parameterless callback. A frame that cannot feed the handler it landed
        // on is a stale id by definition, and is answered exactly like one.
        if (!HandlerFrameShape.Accepts(payload, handler))
        {
            return false;
        }

        HandlerRecord.Ran(handler);

        // What the browser sent is written back beside the field by the render that answers it (HeardValues).
        RenderHandle?.HeardValues?.Hear(handler, payload);

        // The frame also says whose handler runs on which page: an entry it calls with no version checks what was shown.
        using var __dispatchScope = DispatchServicesScope.Push(services, owner, this, ShownWhenAsked(payload));
        using var __owner = EventServices.Dispatching(services, owner); // what it resolves is its component's

        // A handler runs outside any render walk, so there is no LiveRenderContext to read the culture
        // from — push it here, from the same service provider, so code the handler calls formats and
        // parses in the visitor's culture rather than the machine's.
        using var __cultureScope = Globalization.RaskCultureScope.PushFrom(services);

        using var linkedCts = LinkDispatchToken(owner, dispatchToken, out var eventTokenScope);
        using var __eventTokenScope = eventTokenScope;

        // The same services and cancellation, for the calls that take neither — `Cache.Remember(…)`,
        // `await Product.Create(…)`: they are cancelled when this component is, or the handler times out.
        using var __ambientServices = Ambient.Enter(services);
        using var __ambientToken = Ambient.Enter(linkedCts?.Token ?? owner.LifetimeToken);

        // Every event handler implicitly marks the registering component
        // dirty. Set BEFORE running so intermediate renders inside an async handler
        // (via InvokeWithRenderingAsync) already see the owner as dirty.
        owner.Live.StateDirty = true;
        return await DispatchAnsweringFaultsAsync(handler, payload, owner, dispatchToken).ConfigureAwait(false);
    }

    // Runs the handler, and answers what it throws: a left component's cancellation is recorded, a refusal is
    // told, and a fault goes to its boundary. What the host cancelled — its timeout, or the connection closing —
    // goes back to it as a cancellation, even when the handler's provider said so as a failure of its own (EF
    // over SQL Server: an InvalidOperationException, #1256). Pooled: it runs once per event, as its caller does.
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    private async ValueTask<bool> DispatchAnsweringFaultsAsync(
        Delegate handler, JsonElement payload, Component owner, CancellationToken dispatchToken)
    {
        try
        {
            return await DispatchAfterPicksAsync(handler, payload, owner).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!dispatchToken.IsCancellationRequested)
        {
            // Called off by the handler itself (Ui.Confirm.Require answered no), or by its component leaving: nothing is said,
            // and the event ends as any other. The page is drawn with what the handler changed before, and the browser is
            // answered, which is what lets the pressed control go.
            WasTurnedAway();
            return true;
        }
        catch (Exception ex) when (IsCancellationOfALeftComponent(owner, ex))
        {
            ReportCancelledAfterLeaving(owner, ex);
            WasTurnedAway();
            return true;
        }
        catch (Exception ex) when (Refused(owner, ex))
        {
            WasTurnedAway();
            return true;
        }
        catch (Exception ex) when (CancelledCallback.IsDisguised(ex, dispatchToken))
        {
            throw CancelledCallback.AsCancellation(ex, dispatchToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException && ResolveHandlerBoundary(owner) is { } boundary)
        {
            AnswerHandlerFault(boundary, owner, ex);
            WasTurnedAway();
            return true;
        }
    }

    // A boundary the app wrote takes its part over, as asked. The host's own, around the whole app, would
    // replace every page for one failed click: the fault is a toast instead, the page stays as the handler
    // left it, and the boundary is kept for a session that has nowhere to draw one.
    private void AnswerHandlerFault(ErrorBoundary boundary, Component owner, Exception ex)
    {
        // Listed before anything is said of it: the toast's reference is logged with the exception as it is
        // made, and the devtools list once a fault they already have. Said first, one click counted as two errors.
        RaskDevToolsHook.Active?.ComponentFaulted(owner, ex, ErrorSource.Action, caught: true);

        if (!boundary.IsRoot || !HandlerFault.Say(ex))
        {
            TripHandlerBoundary(boundary, ex);
            return;
        }

        // Null outside Development, where the overlay names the exception beside the page as it did before.
        if (DevErrorInfo.From(ex, "handler") is { } devError)
        {
            RenderHandle?.ReportDevError(devError);
        }
    }

    // Route handler exceptions to the boundary that logically contains the handler.
    // When the owner is itself an ErrorBoundary (the common case: a button rendered
    // directly inside ErrorBoundary's Children — CurrentParent at registration time
    // is the boundary), THAT boundary catches. owner.Boundary would route one level
    // higher. For non-boundary owners (regular components), fall back to their
    // ancestor boundary. Without a boundary the exception bubbles so the dispatcher's
    // catch-and-log still fires.
    private static void TripHandlerBoundary(ErrorBoundary boundary, Exception ex) =>
        boundary.Trip(ex, ErrorSource.Action);

    // The person may not do this ([Authorize] on the handler), or the app's own code said no: either is a toast and
    // not a fault. Said in the catch's filter, so a refusal no session's toast took is left to the clauses after it.
    private static bool Refused(Component owner, Exception ex)
    {
        if (Authorization.HandlerForbiddenException.Find(ex) is not null || Refusal.Of<NotAdmitted>(ex) is not null)
        {
            ForbiddenAction.Say();
            return true;
        }

        // What the handler was about is gone — deleted meanwhile: nothing to say, and the page renders without it.
        // Unless the page's own write found it gone: the page read it again, and the reader is told it was deleted meanwhile.
        if (Refusal.Of<NotFound>(ex) is { } missing)
        {
            if (missing is RowMissing { Reread: true })
            {
                _ = Toast.TryError(missing.Sentence);
            }

            ReportRefused(owner, missing.Failures);
            return true;
        }

        // Refused over what the page showed: the page read it again, and what was loaded by hand reloads on a word.
        if (ChangedMeanwhile.Say(owner, ex))
        {
            ReportRefused(owner, Refusal.Find(ex) ?? []);
            return true;
        }

        if (Refusal.Find(ex) is { } refusal && Refusal.Say(refusal))
        {
            ReportRefused(owner, refusal);
            return true;
        }

        return false;
    }

    // The app's own code said no and the toast has its sentence: no fault, no boundary, and the page renders
    // what the handler changed before it. The toast is queued in the catch's filter, so a refusal in a session
    // that draws no toasts is left to the boundary clause after it, like any other exception.
    private static void ReportRefused(Component owner, IReadOnlyList<Rask.Wire.FieldFailure> refusal) =>
        Diagnostics.RaskDiagnostics.Report(
            Diagnostics.RaskLogLevel.Information,
            "Rask.Handler",
            $"A handler on {owner.GetType().Name} was refused: {Refusal.Sources(refusal)}");

    // What a batch's look-ahead reads off the session's root (EventBatch.AnnounceSubmits).
    internal Dictionary<LiveRenderContext.ObjectKey, EditContext>? PersistedForms => _live?.PersistedEditContexts;

    internal Delegate? HandlerOf(string id) =>
        _live?.Handlers is { } handlers && handlers.TryGetValue(id, out var entry) ? entry.Item2 : null;

    /// <summary>The form over a model whose submit the handler <paramref name="id" /> is; null for a form without a model, and for any other handler.</summary>
    internal IPostedForm? PostedFormOf(string id) =>
        HandlerOf(id) is { } handler ? PersistedForms?.Values.FirstOrDefault(form => ReferenceEquals(form.SubmitHandler, handler))?.SubmitForm : null;

    /// <summary>How many events of this page ended in a refusal or a fault that was answered on the page: counted on the render root.</summary>
    internal int TurnedAway => _live?.HandlerState?.TurnedAway ?? 0;

    private void WasTurnedAway() => (Live.HandlerState ??= new HandlerState()).TurnedAway++;

    // An event the browser's runtime raised by itself — a toast's time running out, a measured box — says so
    // (`unasked`, rask-owned.ts). It is nobody's next action: what waits goes on waiting.
    private static bool IsUnasked(JsonElement payload) =>
        payload.ValueKind == JsonValueKind.Object
        && payload.TryGetProperty("unasked", out var mark) && mark.ValueKind == JsonValueKind.True;

    // What controls drawn in C# chose and have not written goes first, unless this is such a control drawing
    // itself (PendingBinds): no handler of the page reads a model that has not heard a pick. Forwarding, so
    // an event with nothing waiting anywhere pays one static read.
    private ValueTask<bool> DispatchAfterPicksAsync(Delegate handler, JsonElement payload, Component owner) =>
        PendingBinds.AnyWaiting && RenderHandle?.PendingBinds is { } binds
            ? DispatchAroundPicksAsync(binds, handler, payload, owner)
            : DispatchAsync(handler, payload, owner);

    private async ValueTask<bool> DispatchAroundPicksAsync(
        PendingBinds binds, Delegate handler, JsonElement payload, Component owner)
    {
        if (IsUnasked(payload))
        {
            // Undone when this method returns: an async method restores its caller's flow.
            PendingBinds.MarkUnasked();
        }
        else if (!binds.IsOwn(owner))
        {
            await binds.FlushAsync(handler).ConfigureAwait(false);
        }

        var handled = await DispatchAsync(handler, payload, owner).ConfigureAwait(false);

        // A callback the control raised into the page wrote them ahead of itself: their rules end here.
        await binds.SettledAsync().ConfigureAwait(false);
        return handled;
    }

    // A cancellation in a provider's wrapping, from a handler whose component has left the page. A bare
    // OperationCanceledException is not this: that one goes to the host, which tells a timeout from a close.
    private static bool IsCancellationOfALeftComponent(Component owner, Exception ex)
    {
        if (PageGone.Ended(ex))
        {
            return true;
        }

        if (ex is OperationCanceledException || !owner.IsTornDown)
        {
            return false;
        }

        for (var inner = ex.InnerException; inner is not null; inner = inner.InnerException)
        {
            if (inner is OperationCanceledException)
            {
                return true;
            }
        }

        return false;
    }

    // Leaving cancels the reads in flight, and a provider may report that as a failure of its own (EF's
    // execution strategy does). The component has nothing to show it on: recorded, as a lifecycle hook's is
    // (ReportLifecycleFault), and the boundary keeps the page the visitor went to.
    private static void ReportCancelledAfterLeaving(Component owner, Exception ex)
    {
        RaskDevToolsHook.Active?.ComponentFaulted(owner, ex, ErrorSource.Action, caught: false);
        Diagnostics.RaskDiagnostics.Report(
            Diagnostics.RaskLogLevel.Information,
            "Rask.Handler",
            $"Rask handler on {owner.GetType().Name} was cancelled after it left the page",
            ex);
    }

    // When the host supplied a cancellable dispatch token (a handler timeout is configured), make
    // owner.CancellationToken observe it during this handler by publishing a token linked with the
    // owner's lifetime token. With no timeout we push nothing — CancellationToken then resolves to
    // the plain lifetime token — so the common path stays allocation-free.
    private static CancellationTokenSource? LinkDispatchToken(
        Component owner, CancellationToken dispatchToken, out IDisposable? eventTokenScope)
    {
        if (!dispatchToken.CanBeCanceled)
        {
            eventTokenScope = null;
            return null;
        }

        var linked = CancellationTokenSource.CreateLinkedTokenSource(owner.LifetimeToken, dispatchToken);
        eventTokenScope = DispatchEventTokenScope.Push(owner, dispatchToken, linked.Token);
        return linked;
    }

    // Runs one handler with the argument its shape asks for. Synchronous shapes run inline; the async ones are
    // pumped through InvokeWithRenderingAsync so mid-await state renders and a fault reaches the boundary.
    private async ValueTask<bool> DispatchAsync(Delegate handler, JsonElement payload, Component owner)
    {
        if (RanAtOnce(handler, payload, owner, out var pendingDomEvent))
        {
            return true;
        }

        handler = pendingDomEvent ?? handler;
        if (handler is Func<IReadOnlyList<IRaskFile>, Task> filesHandler)
        {
            var files = FileListReader.Read(payload);
            try
            {
                await InvokeWithRenderingAsync(() => filesHandler(files), owner).ConfigureAwait(false);
            }
            finally { ReleaseFiles(files); }

            owner.Live.StateDirty = true;
            return true;
        }

        var pending = AsyncInvocation(handler, payload) ?? ReflectiveInvocation(handler, owner);
        if (pending is not null)
        {
            await InvokeWithRenderingAsync(pending, owner).ConfigureAwait(false);

            // The mid-await render inside InvokeWithRenderingAsync resets Live.StateDirty
            // to false when it walks the owner's subtree. Re-mark dirty here so the
            // dispatcher's post-handler render picks up state mutated AFTER the
            // mid-await window (e.g. an async validator's terminal message, or a
            // user lambda that ran on the continuation of an awaited Task).
            owner.Live.StateDirty = true;
        }

        return true;
    }

    private static bool TryInvokeSync(Delegate handler, JsonElement payload)
    {
        switch (handler)
        {
            case Action a:
                a();
                return true;
            case Action<string> a:
                InvokeValue(a, payload);
                return true;
            case Action<IReadOnlyList<string>> a:
                a(ExtractStringList(payload));
                return true;
            case Action<FormData> a:
                a(FormData.FromJson(payload));
                return true;
            case Action<IReadOnlyList<IRaskFile>> a:
            {
                var files = FileListReader.Read(payload);
                try { a(files); }
                finally { ReleaseFiles(files); }

                return true;
            }
            // The raw argument, for a handler that reads the payload itself — so an argument of any
            // shape is fed without reflection and without this switch needing a case per type.
            //
            // Necessary because there is no general Action<T> case and cannot be: T is only known
            // where the component is compiled. Without it such a delegate fell to the reflective
            // path, which DynamicInvokes with no arguments — so it threw
            // TargetParameterCountException on its first event and the error boundary replaced the
            // page.
            case Action<JsonElement> ap:
                ap(payload);
                return true;
            default:
                return false;
        }
    }

    // The async shapes, as the call InvokeWithRenderingAsync pumps; null for any other. The argument is parsed
    // here, before the handler runs, as the synchronous shapes parse theirs.
    private static Func<Task>? AsyncInvocation(Delegate handler, JsonElement payload) => handler switch
    {
        Func<Task> f => f,
        Func<string, Task> f => BindValue(f, payload),
        Func<IReadOnlyList<string>, Task> f => Bind<IReadOnlyList<string>>(f, ExtractStringList(payload)),
        Func<FormData, Task> f => Bind(f, FormData.FromJson(payload)),
        Func<JsonElement, Task> f => Bind(f, payload),
        _ => null,
    };

    private static Func<Task> Bind<T>(Func<T, Task> handler, T argument) => () => handler(argument);

    // A control's value, and beside it what the browser said it held back (UnreadInput): a frame that says
    // nothing of the kind — every frame but a number's or a date's gone wrong — costs one property probe.
    private static Func<Task> BindValue(Func<string, Task> handler, JsonElement payload)
    {
        var value = ExtractString(payload, "value");
        return UnreadInput.Of(payload) is { } input ? () => UnreadInput.Run(handler, value, input) : Bind(handler, value);
    }

    private static void InvokeValue(Action<string> handler, JsonElement payload)
    {
        var value = ExtractString(payload, "value");
        if (UnreadInput.Of(payload) is { } input)
        {
            UnreadInput.Run(handler, value, input);
            return;
        }

        handler(value);
    }

    // Parameterless delegate shapes outside the fast-path lists can still arrive through a typed handler
    // slot (e.g. a method group typed Func<Task<T>> or Func<ValueTask> wired to a drag handler). Invoke
    // reflectively, and if the result is an awaitable, hand it back to be pumped through the render path so
    // exceptions reach the ErrorBoundary and post-await state changes re-render — matching the explicit
    // Func<…, Task> cases. Without this, a returned Task is fire-and-forget: a fault is unobserved and
    // post-await mutations never render.
    private Func<Task>? ReflectiveInvocation(Delegate handler, Component owner)
    {
        using var turn = PageTurn.Take(RenderHandle?.Turn, owner.GetType(), "a handler");
        Task? pending = handler.DynamicInvoke() switch
        {
            Task t => t,
            ValueTask vt => vt.AsTask(),
            _ => null
        };
        return pending is null ? null : () => pending;
    }

    private async Task InvokeWithRenderingAsync(Func<Task> invoke, Component owner)
    {
        var handle = RenderHandle;
        if (handle is null)
        {
            await invoke().ConfigureAwait(false);
            return;
        }

        // Within the budget nothing the handler does between its awaits is shown: one that finishes in time is
        // one frame, its last, and a reader never sees a state it only passed through. Zero shows every one.
        var budget = handle.HandlerRepaintBudget;
        var withheld = budget > TimeSpan.Zero;
        var prev = SynchronizationContext.Current;
        var ctx = new HandlerSyncContext(
            handle.RenderInScopeAsync,
            withheld ? Stopwatch.GetTimestamp() + (long)(budget.TotalSeconds * Stopwatch.Frequency) : 0,
            handle.Turn, owner.GetType());

        // The flow the handler is dispatched in, before it opens a scope of its own: every repaint made while it runs
        // is made in this one, never in the flow of the continuation that asked for it (SpawnedWork.StartIn).
        var dispatchedIn = ExecutionContext.Capture();
        handle.HandlerStarted(dispatchedIn);
        SynchronizationContext.SetSynchronizationContext(ctx);
        try
        {
            var userTask = Started(invoke, owner);
            var repaintFault = userTask.IsCompleted
                ? null
                : await RepaintAtTheBudgetAsync(handle, ctx, prev, userTask, budget).ConfigureAwait(false);

            await userTask.ConfigureAwait(false);
            repaintFault?.Throw();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prev);
            try
            {
                await ctx.DrainAsync().ConfigureAwait(false);
            }
            finally
            {
                handle.HandlerEnded(dispatchedIn);
            }
        }
    }

    // A handler up to its first await, in the page's turn: an earlier one past its budget may still be being repainted.
    private Task Started(Func<Task> invoke, Component owner)
    {
        Task running;
        using (PageTurn.Take(RenderHandle?.Turn, owner.GetType(), "a handler"))
        {
            running = invoke();
        }

        return running;
    }

    private bool RanAtOnce(Delegate handler, JsonElement payload, Component owner, out Func<Task>? pending)
    {
        using var turn = PageTurn.Take(RenderHandle?.Turn, owner.GetType(), "a handler");

        // A DOM event handler (e => … over MDN's MouseEvent, KeyboardEvent, …): the generated dispatch reads the
        // typed argument and runs a synchronous handler itself; an asynchronous one comes back as a Func<Task> and
        // takes the Func<Task> arm of AsyncInvocation.
        return DomEventDispatch.TryInvoke(handler, payload, out pending) ? pending is null : TryInvokeSync(handler, payload);
    }

    // The repaint of a handler still running when its budget is spent (at once for a budget of zero), and the fault
    // it threw, which is the caller's to throw once the handler has ended.
    private static async Task<ExceptionDispatchInfo?> RepaintAtTheBudgetAsync(
        IRenderHandle handle, HandlerSyncContext ctx, SynchronizationContext? prev, Task userTask, TimeSpan budget)
    {
        // HandlerSyncContext is suspended for the render-and-send: Kestrel's WebSocket.SendAsync has
        // awaits without ConfigureAwait(false), and a flush continuation posted to this context would
        // start another render-and-send on the same socket, racing the one in flight.
        SynchronizationContext.SetSynchronizationContext(prev);
        try
        {
            // Still running when the budget is spent: the state as it stands goes out, once — a long
            // save shows its "Saving…" then, and each continuation after it repaints as it lands.
            if (budget <= TimeSpan.Zero || !await FinishedWithin(userTask, budget).ConfigureAwait(false))
            {
                // Before the repaint: a continuation that ends before it has its call drained by it, and
                // one that ends after it is repainted itself — never neither (HandlerSyncContext.OpenRepaints).
                ctx.OpenRepaints();
                await handle.RenderInScopeAsync().ConfigureAwait(false);

                // Nothing was drawn beside a stretch that outlasted the wait for it: what it leaves on the page is shown
                // once it awaits, so its "Saving…" stands through the await that follows.
                while (handle.RepaintOwed && handle.Turn is { } turn && !userTask.IsCompleted)
                {
                    await Task.WhenAny(turn.WhenFree(), userTask).ConfigureAwait(false);
                    if (!userTask.IsCompleted)
                    {
                        await handle.RenderInScopeAsync().ConfigureAwait(false);
                    }
                }
            }

            return null;
        }
        catch (Exception ex)
        {
            // Thrown once the handler has ended, as a repaint between two of its awaits is: leaving
            // now would hand its session to the next event while it is still running.
            return ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(ctx);
        }
    }

    // Whether the handler ended, however it ended, before the budget did. Its fault is the caller's to observe.
    private static async Task<bool> FinishedWithin(Task handler, TimeSpan budget)
    {
        using var stop = new CancellationTokenSource();
        await Task.WhenAny(handler, Task.Delay(budget, stop.Token)).ConfigureAwait(false);

        // The timer is not left running for the rest of the budget behind a handler that has finished.
        await stop.CancelAsync().ConfigureAwait(false);
        return handler.IsCompleted;
    }

    private static string ExtractString(JsonElement payload, string property)
    {
        if (payload.ValueKind != JsonValueKind.Object || !payload.TryGetProperty(property, out var v))
        {
            return string.Empty;
        }

        return v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;
    }

    /// <summary>
    ///     The whole selection a <c>&lt;select multiple&gt;</c> reported, from the frame's <c>values</c>
    ///     array. Falls back to the single <c>value</c> so the handler still sees the user's pick when
    ///     the array is absent — a single-value control wired to a list handler, or a browser holding a
    ///     cached client from a deploy that predates the array.
    /// </summary>
    private static string[] ExtractStringList(JsonElement payload)
    {
        if (payload.ValueKind == JsonValueKind.Object
            && payload.TryGetProperty("values", out var v)
            && v.ValueKind == JsonValueKind.Array)
        {
            var length = v.GetArrayLength();
            if (length == 0)
            {
                return [];
            }

            var picked = new string[length];
            var i = 0;
            foreach (var item in v.EnumerateArray())
            {
                picked[i++] = item.ValueKind == JsonValueKind.String
                    ? item.GetString() ?? string.Empty
                    : string.Empty;
            }

            return picked;
        }

        var single = ExtractString(payload, "value");
        // "" is what an empty select reports, and it is not a selection — reporting it as one option
        // named "" would make "nothing picked" indistinguishable from "picked the blank option".
        return single.Length == 0 ? [] : new[] { single };
    }

    private static void ReleaseFiles(IReadOnlyList<IRaskFile> files)
    {
        if (files.Count == 0)
        {
            return;
        }

        FileListReader.ResolveBackend()?.Release(files);
    }

    /// <summary>
    ///     Handler-id bookkeeping, hung off <see cref="LiveState.HandlerState" /> so a component that
    ///     renders no handler pays one null reference rather than a field per role. The render root
    ///     uses the first two members (it owns the id source); a component that renders handlers uses
    ///     the rest (its own slot table). See <see cref="RegisterHandler(Delegate, Component, HandlerItem)" />.
    ///     <para>
    ///         A slot id means something only within the sequence that minted it, so a component that
    ///         turns up under a different root drops its table and re-mints — see
    ///         <see cref="MintedUnder" />. Its ids are not stable across that move, which is correct:
    ///         they were never ids the new root had issued.
    ///     </para>
    /// </summary>
    private sealed class HandlerState
    {
        // ---- render root ----

        /// <summary>
        ///     The next number this root will hand out. Monotonic for the root's whole life: numbers are
        ///     never reset and never reused, so a stale in-flight event cannot be redirected onto a
        ///     component that took a freed number.
        /// </summary>
        public int NextNumber;

        /// <summary>
        ///     Identifies the current root render, so each component resets its slot counter exactly
        ///     once per frame. Drawn from a process-wide source rather than counted per root, because a
        ///     component reached from two different roots must never mistake one root's generation for
        ///     the other's and skip its reset.
        /// </summary>
        public long Generation;

        /// <summary>
        ///     How many times the browser was sent a page whose handlers had moved. An event says which of those
        ///     pages it was read from, counted from <see cref="Floor" />.
        /// </summary>
        public int Version;

        /// <summary>The <see cref="Version" /> the browser's document was, which it counts from as zero.</summary>
        public int Floor;

        /// <summary>How many events ended in a refusal or a fault that the page answered.</summary>
        public int TurnedAway;

        /// <summary>A walk since the last page was sent put a different handler in a slot.</summary>
        public bool Moved;

        /// <summary>
        ///     A page was built for the browser and is not known to have reached it. Until it has, a slot a walk
        ///     moved may hold a handler the browser's page does not show.
        /// </summary>
        public bool Unsent;

        /// <summary>Every id this root has minted, and the component and slot it belongs to.</summary>
        public Dictionary<string, (Component Component, int Slot)>? Slots;

        /// <summary>
        ///     Every handler of the page the browser was told it holds, kept for a press made again from it
        ///     (Component.KeptPage.cs): null when no such page is kept.
        /// </summary>
        public Dictionary<string, (Component Owner, Delegate Handler)>? Kept;

        /// <summary>The keyed item each handler of <see cref="Kept" /> was rendered for: only those that had one.</summary>
        public Dictionary<string, HandlerItem>? KeptItems;

        /// <summary>The <see cref="Version" /> of the page in <see cref="Kept" />.</summary>
        public int KeptVersion;

        /// <summary>The last question a <c>.Confirm(…)</c> asked, and the handler it was about (Component.AskedPress.cs).</summary>
        public Question? Question;

        // ---- a component that renders handlers ----

        /// <summary>
        ///     The <see cref="HandlerState" /> of the root whose sequence minted this component's slot
        ///     ids. Compared by reference on every registration: a component that turns up under a
        ///     different root re-mints, because ids from one root's sequence mean nothing in another's.
        /// </summary>
        public HandlerState? MintedUnder;

        /// <summary>The component was unmounted, and the root no longer knows its ids — see <c>ForgetHandlerSlots</c>.</summary>
        public bool Forgotten;

        /// <summary>The generation in which <see cref="LocalCount" /> was last reset.</summary>
        public long Stamp;

        /// <summary>Slots this component has used so far in the generation named by <see cref="Stamp" />.</summary>
        public int LocalCount;

        /// <summary>How many of the first slots may hold a handler: the most any walk reached since slots were last vacated.</summary>
        public int Held;

        /// <summary>
        ///     The id for slot 0 — a scalar, so the common single-handler component never allocates an
        ///     array. Minted on first use and then held for the component's lifetime.
        /// </summary>
        public HandlerSlot Slot0;

        /// <summary>
        ///     Slots 1.. (index <c>i</c> → slot <c>i+1</c>), grown geometrically and allocated
        ///     only when a second handler appears. An entry with no id is a slot never yet reached.
        /// </summary>
        public HandlerSlot[]? Rest;

        /// <summary>
        ///     By slot, the delegate that runs the latest callback the component was handed (<see cref="LatestHandler" />),
        ///     for a slot that holds what it runs; null for a component none of whose slots does.
        /// </summary>
        public Delegate?[]? Followed;
    }

    /// <summary>One of a component's handler slots: its id, and what it has held.</summary>
    private struct HandlerSlot
    {
        /// <summary>Minted on first use and then held for the component's lifetime.</summary>
        public string? Id;

        /// <summary>The handler the last walk that reached this slot put in it.</summary>
        public Delegate? Handler;

        /// <summary>The keyed item <see cref="Handler" /> was rendered for.</summary>
        public HandlerItem Item;

        /// <summary>The keyed item <see cref="Before" /> was rendered for.</summary>
        public HandlerItem BeforeItem;

        /// <summary>The keyed item <see cref="Older" /> was rendered for.</summary>
        public HandlerItem OlderItem;

        /// <summary>The keyed item <see cref="Oldest" /> was rendered for.</summary>
        public HandlerItem OldestItem;

        /// <summary>The handler it held before <see cref="Since" />, when that was a different one.</summary>
        public Delegate? Before;

        /// <summary>The page version from which the slot has held <see cref="Handler" />, or one the same as it.</summary>
        public int Since;

        /// <summary>The page version from which it held <see cref="Before" />.</summary>
        public int BeforeSince;

        /// <summary>
        ///     The handler it held before <see cref="Before" />. Two back, because a handler that awaits is rendered
        ///     twice — while it waits and when it is done — before the next event is looked at.
        /// </summary>
        public Delegate? Older;

        /// <summary>The page version from which it held <see cref="Older" />.</summary>
        public int OlderSince;

        /// <summary>
        ///     The handler it held before <see cref="Older" />, read only while the page that moved it last is not
        ///     the browser's: a walk whose page was not sent moves the slot without moving the browser.
        /// </summary>
        public Delegate? Oldest;

        /// <summary>The page version from which it held <see cref="Oldest" />.</summary>
        public int OldestSince;
    }
}
