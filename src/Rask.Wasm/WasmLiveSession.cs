using System.Runtime.InteropServices;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Authorization;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Wasm.Authentication;

namespace Rask.Wasm;

// Render/diff/payload pipeline + the IJSRuntime queue live in LiveSessionBase (Core), shared with
// the Server host. WasmLiveSession adds the in-process transport: the JSImport ApplyRender push,
// the single dispatch lock, the route-auth guard, the navigate/dispatch handlers, and the byte[]-
// per-frame model the JSExport boundary needs.
internal sealed class WasmLiveSession : LiveSessionBase
{
    private readonly SemaphoreSlim _lock = new(1, 1);

    internal override SemaphoreSlim? DevToolsRenderGate => _lock;

    // One mid-await render at a time. They run inside the dispatch that holds _lock, so that lock cannot order
    // them: a handler's continuation renders before and after it runs, on whichever thread resumed it. The
    // browser has one thread and two of these only ever met at an await ahead of the walk. A host with a thread
    // pool — the unit tests' — walked the tree twice at once: "Collection was modified", a garbled frame, and a
    // continuation dropped with the render that threw before it, which left the dispatch waiting for good.
    private readonly SemaphoreSlim _inScopeRender = new(1, 1);

    // Set first by Dispose. Whoever is woken afterwards — a render, an event, the browser's wait for the reads —
    // finds the session gone and does nothing.
    private volatile bool _disposed;

    // Cancelled by Dispose, so a render waiting for a handler's reads does not sit out its budget for a page
    // that has gone. The token is taken here: a disposed source no longer hands one out.
    private readonly CancellationTokenSource _gone = new();
    private readonly CancellationToken _goneToken;

    // Held so Dispose can unsubscribe symmetrically. The provider can outlive the session (it is a
    // separate service), so a dangling subscription would ask a disposed session to render. In the
    // normal single-session-per-page lifetime Dispose is never called, but keeping the teardown
    // correct guards tests and any future multi-session / re-init path.
    private readonly IUserProvider? _userProvider;

    // Host transport for LiveSessionBase.TryEmitFrameAsync: push the built frame to JS zero-copy via a
    // MemoryView over the write buffer. The JS applyRender reads the bytes synchronously (decode +
    // JSON.parse) within this call, so the view never outlives it — hence a synchronous, completed
    // ValueTask (no interop-boundary await on the browser's single thread).
    protected override ValueTask SendFrameAsync(ReadOnlyMemory<byte> frame)
    {
        JSInterop.ApplyRender(MemoryMarshal.AsMemory(frame).Span);
        return default;
    }

    // Set by BuildPayloadAsync when the frame it built carries queued IJSRuntime calls. The
    // publish-render noop guard must NOT drop such a frame even when the HTML is unchanged — the
    // invokes still need to reach the client (where they run after applyDiff).
    private bool _lastBuildHadJsInvokes;

    public WasmLiveSession(
        Component view,
        IServiceProvider services,
        LiveDiffMode diffMode,
        TimeSpan handlerBudget = default)
        : base(view, services, diffMode)
    {
        HandlerBudget = handlerBudget;
        _goneToken = _gone.Token;

        // Bind this session to the runtime so its BeginInvokeJS queues onto JsInvokes.
        (services.GetService<WasmJSRuntime>())?.AttachHost(this);

        if (services.GetService<IUserProvider>() is { } userProvider)
        {
            _userProvider = userProvider;
            userProvider.Changed += OnUserChanged;
        }

        if (services.GetService<WasmUserWatch>() is { } userWatch)
        {
            _userWatch = userWatch;
            userWatch.SignInEnded += OnUserChanged;
        }
    }

    // Held for the same symmetric unsubscribe as _userProvider; it also says when the sign-in ended (GuardRouteAsync).
    private readonly WasmUserWatch? _userWatch;

    // Browser WebAssembly runtime — in-process in the browser page (shell stays Web, platform None).
    protected override RenderEngine EngineCore => RenderEngine.Wasm;

    // Neither _lock nor _inScopeRender is disposed. A handler the session was disposed under still holds _lock,
    // and whatever queued behind either of them is woken only by a release: a disposed semaphore forgets its
    // waiters and refuses the release, so each of them waited for good. They hold nothing to free — no wait
    // handle is ever asked of them — and whoever they wake finds the session gone (_disposed).
    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        // Unsubscribe first so a late Changed asks nothing of a session that has gone.
        if (_userProvider is not null)
        {
            _userProvider.Changed -= OnUserChanged;
        }

        if (_userWatch is not null)
        {
            _userWatch.SignInEnded -= OnUserChanged;
        }

        // Same for the culture service, which is a root singleton here and outlives every session: left
        // subscribed, the next language switch would re-render this disposed tree against _lock (#1093).
        DetachCulture();

        // Under the tree gate: a handler may still hold this session's lock, and a render it runs on another thread
        // must not be walking the tree as it is torn down.
        DisposeTree();

        // With the page goes every event's scope, whatever its hooks are still doing.
        EndEvents();

        // The arrays go back to the pool only when no dispatch holds the session. One that does may be at an
        // await with the page it rendered still in them, and the pool would hand them to someone else under
        // it: those are left to the collector.
        if (_lock.CurrentCount > 0)
        {
            _htmlBuffers.Dispose();
        }

        // Last, with _disposed already set: this ends the wait of a handler's render, and what it wakes may
        // run on from here.
        _gone.Cancel();
        _gone.Dispose();
    }

    // Takes the session for one piece of work. False when it was disposed, before this or while this waited its
    // turn behind a handler: there is no page left to work on.
    // requested: for a render the page was asked for rather than an event.
    private async ValueTask<bool> EnterAsync(bool requested = false)
    {
        if (_disposed)
        {
            return false;
        }

        await _lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        if (_disposed)
        {
            _lock.Release();
            return false;
        }

        if (requested)
        {
            EnterRequestedRender();
        }
        else
        {
            InHandlerScope = true;
        }

        return true;
    }

    protected override async Task RenderInScopeCoreAsync()
    {
        // Mirror Rask.Server LiveSession.RenderAndSendAsync: when the framework asks for a
        // mid-await render (Component.InvokeWithRenderingAsync), build and push an intermediate
        // payload directly via JSInterop.ApplyRender so transient UI state — e.g. the async-
        // validator "Checking…" indicator that lives only during the validator's await window —
        // reaches the browser before the post-handler payload supersedes it. The dispatcher
        // already holds _lock and has InHandlerScope=true at this point, so no re-locking.
        //
        // Suppress the ambient SynchronizationContext (HandlerSyncContext, installed by
        // Component.InvokeWithRenderingAsync) for the duration of this call: BuildPayloadAsync's
        // internal `await Task.Yield()` would otherwise Post its continuation back through
        // HandlerSyncContext, which re-enters this same method via _render — a render loop on
        // the WASM JS task queue.
        // A handler that has navigated is not repainted mid-flight: the destination would be shown before the
        // dispatch has taken its address. The dispatch's render carries both.
        // And a handler that has outlived its session has nobody to repaint for, which is not it failing.
        if (_disposed || (_navigator ??= Services.GetRequiredService<Navigator>()).NavigationPending)
        {
            return;
        }

        var prevCtx = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            // Counted while it waits, for the test that holds the first of two mid-walk.
            Interlocked.Increment(ref _inScopeRendersWaiting);
            await _inScopeRender.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            Interlocked.Decrement(ref _inScopeRendersWaiting);
            try
            {
                if (await BuildPayloadAsync(null, false, midFlight: true).ConfigureAwait(false)
                    && await TryEmitFrameAsync(false).ConfigureAwait(false))
                {
                    _htmlBuffers.Commit();
                }
            }
            finally
            {
                _inScopeRender.Release();
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(prevCtx);
        }
    }

    private int _inScopeRendersWaiting;

    // How many mid-await renders are waiting their turn — for the test that holds one mid-walk.
    internal int InScopeRendersWaiting => Volatile.Read(ref _inScopeRendersWaiting);

    // Already inside a dispatch's render: signal it to rebuild the payload before releasing the lock, so
    // dispose-driven state changes (e.g. a token.Register callback that calls StateHasChanged on a parent)
    // land in the response payload instead of waiting for the next event.
    //
    // The scope is re-read after the write, as the server session does: a dispatch that finished its coalescing
    // loop and cleared the scope in between will not look at the flag again, so the request renders itself
    // instead of being dropped. A browser has one thread and never sees that; a host with more than one —
    // every test of this session — does.
    private bool LeftToTheDispatch()
    {
        return InHandlerScope && LeaveRenderToTheScope();
    }

    protected override async Task RequestRenderInternalAsync(bool publishOnly)
    {
        if (LeftToTheDispatch() || RenderIsHeldBack())
        {
            return;
        }

        // The app's services made ambient for exactly this work, as the server session does — how a Rask.Data
        // read or save inside it finds the app's context.
        using var work = EnterWorkScope();
        if (!await EnterAsync(requested: true).ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await BuildPayloadCoalescingRerendersAsync(null, false, publishOnly)
                .ConfigureAwait(false);

            // A page that sent the reader on as it mounted here is not shown: its destination's frame follows.
            if ((_navigator ??= Services.GetRequiredService<Navigator>()).RedirectPending)
            {
                return;
            }

            // Noop publish-render guard: an auto-publish triggered by a completed
            // OnRendered that didn't mutate any tracked state produces the
            // same HTML. Sending it forces the JS side to morph identical HTML,
            // which strips any DOM state JS applied between the previous frame
            // and now — most visibly the `.hljs` class hljs added during the
            // previous frame's dispatch. Skip such frames entirely.
            if (publishOnly
                && !_lastBuildHadJsInvokes
                && _htmlBuffers.CurrentEqualsPrevious())
            {
                return;
            }

            // Push the built frame unless it's byte-identical to the last sent frame. EmitFrame's
            // double-buffered span compare (SIMD-accelerated) catches StateHasChanged calls that
            // didn't change visible output — no per-frame byte[].
            if (await TryEmitFrameAsync(false).ConfigureAwait(false))
            {
                _htmlBuffers.Commit();
            }
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope(afterRequestedRender: true);
        }
    }

    // One reader and one thread, and still behind the handler in progress: it may be halfway through what the reads look at.
    private protected override async Task RunReadsAsync(Func<Task> read, Action leave)
    {
        if (!await EnterAsync(requested: true).ConfigureAwait(false))
        {
            return;
        }

        EnterReads();
        try
        {
            await read().ConfigureAwait(false);
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
        }
    }

    private void OnUserChanged(object? sender, EventArgs e) => _ = RequestRender();

    // A published event a component of this page handles, as an event of the page's own: under the lock, rendered once.
    protected override async Task RunAsEventAsync(Func<Task> work)
    {
        using var scope = EnterWorkScope();
        if (!await EnterAsync().ConfigureAwait(false))
        {
            return;
        }

        try
        {
            await work().ConfigureAwait(false);
            if (await BuildPayloadCoalescingRerendersAsync(null, false).ConfigureAwait(false)
                && await TryEmitFrameAsync(false).ConfigureAwait(false))
            {
                _htmlBuffers.Commit();
            }
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope();
        }
    }

    // A navigation a lifecycle hook asked for with no dispatch waiting for it — after an await, or as its page
    // mounted in a render nothing dispatched. Made the way a link's is, replacing the address of the page that asked.
    protected override bool TryNavigateCore(Action navigate)
    {
        _ = NavigateFromHookAsync(navigate);
        return true;
    }

    private async Task NavigateFromHookAsync(Action navigate)
    {
        // Never inline: the hook asking may be inside the very render this navigation has to wait for.
        await Task.Yield();
        using var work = EnterWorkScope();
        if (!await EnterAsync().ConfigureAwait(false))
        {
            return;
        }

        try
        {
            var navigator = Services.GetRequiredService<Navigator>();
            using var navigating = navigator.EnterHandler(goesOn: true);
            navigate();
            if (!navigator.TryConsumeHistory(out var url, out _))
            {
                // Like an address the hook moved to, it takes the place of the page that asked.
                if (navigator.TryConsumeExit(out var exit))
                {
                    JSInterop.LeaveTo(LocalUrl.Sanitize(exit), replace: true);
                }

                return;
            }

            if (await BuildPayloadCoalescingRerendersAsync(url, true, arriving: true).ConfigureAwait(false)
                && await TryEmitFrameAsync(true).ConfigureAwait(false))
            {
                _htmlBuffers.Commit();
            }
        }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error, "Rask.Wasm", "Rask WASM navigation from a lifecycle hook threw", ex);
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope();
        }
    }

    /// <summary>Renders the first page and hands it to the browser.</summary>
    /// <param name="arrivalUrl">
    ///     The address the browser's is replaced with as the first frame lands, or <c>null</c> to keep it: a first
    ///     visit to the bare root sent on to its language's root.
    /// </param>
    public async Task<byte[]> InitialRenderAsync(string? arrivalUrl = null)
    {
        using var work = EnterWorkScope();
        if (!await EnterAsync().ConfigureAwait(false))
        {
            return Array.Empty<byte>();
        }

        try
        {
            // Coalescing, not a bare BuildPayloadAsync: InHandlerScope is true for the whole of
            // this method, so any StateHasChanged raised while the first payload is being built
            // takes the short-circuit in RequestRenderInternalAsync and only sets
            // _pendingRenderInScope. A bare build never drains that flag, so the request was
            // dropped and the page kept its first-paint markup until some later event forced
            // another dispatch. The canonical loser is a Mount fetch whose continuation
            // lands after the walk materialised the HTML (OnRendered onwards) — the spinner then
            // stayed on screen forever. Every other render path already coalesces; this one was
            // the exception (#972).
            // The first page may send the reader on as it mounts; the address then changes in place. Like any
            // page reached in place it is shown at once, and its loads follow.
            using var navigating = Services.GetRequiredService<Navigator>().EnterHandler();
            if (!await BuildPayloadCoalescingRerendersAsync(arrivalUrl, true, arriving: true).ConfigureAwait(false)
                || !await TryEmitFrameAsync(true).ConfigureAwait(false))
            {
                return Array.Empty<byte>();
            }

            _htmlBuffers.Commit();
            // The bootstrap caller wants the initial frame bytes; ToArray once per page load.
            return _lastSentBuffer!.WrittenSpan.ToArray();
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope();
        }
    }

    /// <summary>
    ///     Completes when the reads the last dispatch's page was shown without are back and painted. The
    ///     dispatch's own task ends with its frame, which is what lets typed text through again, so the busy
    ///     mark waits on this instead — the server host's deferred ack.
    /// </summary>
    internal Task ReadsSettledAsync() =>
        TakeUnsettledReads() is { } reads ? PaintAfterAsync(reads) : Task.CompletedTask;

    private async Task PaintAfterAsync(Task reads)
    {
        await reads.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

        // Behind the paint the hook that awaited them has just asked for, which holds the lock: asking for one
        // of our own while it runs would be left to it and answered at once.
        await _lock.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        _lock.Release();

        // A paint of its own when nothing has shown them yet (a query's value), nothing when something has.
        await RequestPublishRender().ConfigureAwait(false);
    }

    private static readonly Task<byte[]> NoFrame = Task.FromResult(Array.Empty<byte>());

    // What a dispatch told not to copy returns after sending a frame: nobody reads it.
    private static readonly byte[] SentWithoutCopy = [];

    // The frame last pushed to JS, read in place — for tests of the no-copy path.
    internal ReadOnlySpan<byte> LastSentFrame => _lastSentBuffer is { } sent ? sent.WrittenSpan : default;

    // Push model: produce the render payload, then either return it to the caller
    // (tests) OR call JSInterop.ApplyRender from inside .NET (production). The JSExport
    // generator doesn't support Task<byte[]> as a return type — Task<string> works but
    // would force a base64 round-trip — so production callers use the push side.
    // Returning bytes preserves the test seam: tests can assert against the payload
    // without standing up a JS interop bridge.
    //
    // Not async itself: it only routes, and handing back the branch's own task keeps a frame to one
    // state machine.
    public Task<byte[]> DispatchAsync(byte[] json) => DispatchAsync(json, copyFrame: true);

    // copyFrame: hand the sent frame back as a copy — only the tests read it. Production (JSInterop.Dispatch)
    // passes false, since the frame already went to JS as a view over the write buffer and a copy per event
    // would be thrown away. The copy is taken under _lock: the drain after release may send over the buffer.
    internal Task<byte[]> DispatchAsync(byte[] json, bool copyFrame)
    {
        if (json is null || json.Length == 0)
        {
            return NoFrame;
        }

        var root = ParseFrame(json);

        // What the dispatch before left unread is not this one's to report (ReadsSettledAsync).
        ForgetUnsettledReads();

        var type = root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String
            ? t.GetString()
            : null;

        // Before the navigate branch, so a navigation counts as inbound traffic like any handler event.
        if (Rask.Core.Diagnostics.DevTools.RaskDevToolsHook.Active is { } devTools)
        {
            devTools.FrameReceived(this, json.Length, root);
        }

        if (string.Equals(type, "navigate", StringComparison.Ordinal))
        {
            return HandleNavigateAsync(root, copyFrame);
        }

        // The tab went out of sight or came back: what polls waits for it. No render needed.
        if (PageVisibility.Heard(root, Services))
        {
            return NoFrame;
        }

        // The tab's sign-in ended (WasmUserWatch): what the reader did was done on a page that is going, for a user
        // who has gone. It runs nothing, and the render that answers it is the sign-in page — as a Server session
        // drops an event once its sign-in ended.
        if (_userWatch is { HasEnded: true })
        {
            return RenderEndedAsync(copyFrame);
        }

        if (string.Equals(type, "batch", StringComparison.Ordinal))
        {
            return root.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Array
                ? DispatchBatchAsync(events, copyFrame)
                : NoFrame;
        }

        var handlerId = root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
            ? idEl.GetString()
            : null;
        return handlerId is null ? NoFrame : DispatchHandlerAsync(handlerId, root, copyFrame);
    }

    // Parse straight from the UTF-8 byte payload — no UTF-16 string materialisation.
    // JS hands the bytes across the interop boundary directly via TextEncoder.encode
    // on the send path, replacing the prior JSON.stringify + string-marshalled call.
    private static JsonElement ParseFrame(byte[] json)
    {
        using var doc = JsonDocument.Parse(json.AsMemory());
        return doc.RootElement.Clone();
    }

    // The answer to an event of a page whose sign-in ended: no handler, the page arrived at again in its own place —
    // and the guard of that arrival sends it on to the sign-in page (SignInAgain).
    private Task<byte[]> RenderEndedAsync(bool copyFrame)
    {
        var routeState = Services.GetRequiredService<RouteState>();
        var here = QueryString.Build(routeState.Path, routeState.Query);
        var at = here.IndexOf('?', StringComparison.Ordinal);
        _arrivals.Read();
        return at < 0
            ? NavigateAsync(here, string.Empty, replace: true, copyFrame)
            : NavigateAsync(here[..at], here[at..], replace: true, copyFrame);
    }

    private async Task<byte[]> DispatchHandlerAsync(string handlerId, JsonElement root, bool copyFrame)
    {
        using var work = EnterWorkScope();
        if (!await EnterAsync().ConfigureAwait(false))
        {
            return Array.Empty<byte>();
        }

        try
        {
            return await RunHandlerAsync(handlerId, root, copyFrame, deferRender: false).ConfigureAwait(false);
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope();
        }
    }

    // The events one browser task produced, in one call: every handler runs in the order its event happened,
    // each seeing what the one before left, and the page is rendered ONCE after the last. The lock is held from
    // the first to that render, so no other dispatch runs between two of them — and the caller's promise, which
    // is what holds typed text back (rask-input.ts), resolves only when the render that answers them is applied.
    private async Task<byte[]> DispatchBatchAsync(JsonElement events, bool copyFrame)
    {
        // No more than the client ever sends are run: a longer batch did not come from it.
        var remaining = Math.Min(EventBatch.MaxEvents, EventBatch.CountEvents(events));
        if (remaining == 0)
        {
            return Array.Empty<byte>();
        }

        using var work = EnterWorkScope();
        if (!await EnterAsync().ConfigureAwait(false))
        {
            return Array.Empty<byte>();
        }

        var submits = EventBatch.AnnounceSubmits(View, events);
        try
        {
            var sent = Array.Empty<byte>();
            foreach (var e in events.EnumerateArray())
            {
                if (remaining == 0)
                {
                    break;
                }

                if (EventBatch.HandlerIdOf(e) is not { } handlerId)
                {
                    continue;
                }

                var last = --remaining == 0;

                // A render made now would rebuild this handler — an earlier event of the batch dirtied its
                // component or one above it — so the page is rendered first and the handler that runs is the one
                // that render registers, exactly as when each event was a call of its own.
                if (RenderOwed && !HandlerOutlivesRender(handlerId, e))
                {
                    sent = Latest(sent, await RenderOwedAsync(copyFrame, settle: false).ConfigureAwait(false));
                }

                sent = Latest(sent, await RunHandlerAsync(handlerId, e, copyFrame, deferRender: !last).ConfigureAwait(false));

                // The last handler ran nothing, or threw: what the ones before it changed is still to be shown.
                if (last && RenderOwed)
                {
                    sent = Latest(sent, await RenderOwedAsync(copyFrame, settle: true).ConfigureAwait(false));
                }
            }

            return sent;
        }
        finally
        {
            EventBatch.Withdraw(submits);
            EndBatch();
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope();
        }
    }

    // The frame a batch answers with is the last one it sent; a step that sent none leaves the one before it.
    private static byte[] Latest(byte[] sent, byte[] frame) =>
        frame.Length > 0 || ReferenceEquals(frame, SentWithoutCopy) ? frame : sent;

    // The render a batch owes, made on its own: between two of its events, or after a last one that rendered
    // nothing. A fault in it is reported, and the batch goes on.
    // settle: whether it waits for the reads it starts. Not between two events of a batch.
    private async Task<byte[]> RenderOwedAsync(bool copyFrame, bool settle)
    {
        try
        {
            return await RenderAndEmitAsync(null, false, copyFrame, settle).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(RaskLogLevel.Error, "Rask.Wasm", "Rask WASM batch render threw", ex);
            return Array.Empty<byte>();
        }
    }

    // One handler and the render that answers it, under the lock its caller holds. deferRender: more of a batch
    // follows, so a handler that sends the browser nowhere leaves its render to the one the batch makes later.
    private async Task<byte[]> RunHandlerAsync(string handlerId, JsonElement root, bool copyFrame, bool deferRender)
    {
        var navigator = Services.GetRequiredService<Navigator>();
        try
        {
            using (navigator.EnterHandler())
            {
                if (!await View.TryInvokeHandlerAsync(handlerId, root, EventServices, CancellationToken.None).ConfigureAwait(false))
                {
                    return Array.Empty<byte>();
                }

                string? historyUrl = null;
                var historyReplace = false;
                navigator.FollowPages();
                if (navigator.TryConsumeHistory(out var url, out var replace))
                {
                    historyUrl = url;
                    historyReplace = replace;
                }

                if (deferRender && historyUrl is null)
                {
                    OweRender();
                    return Array.Empty<byte>();
                }

                return await RenderAndEmitAsync(historyUrl, historyReplace, copyFrame).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            RaskDiagnostics.Report(
                RaskLogLevel.Error,
                "Rask.Wasm",
                $"Rask WASM handler '{handlerId}' threw",
                ex);
            return Array.Empty<byte>();
        }
    }

    private async Task<byte[]> RenderAndEmitAsync(
        string? historyUrl, bool historyReplace, bool copyFrame, bool settle = true)
    {
        // A render that carries a navigation waits for the page it goes to; one a newer navigation replaced
        // shows nothing. One that carries none waits for the reads the handler started.
        if (!await BuildPayloadCoalescingRerendersAsync(
                    historyUrl, historyReplace, arriving: historyUrl is not null, settle: settle)
                .ConfigureAwait(false))
        {
            return Array.Empty<byte>();
        }

        // EmitFrame pushes the frame (zero-copy) unless it's byte-identical to the last
        // sent one; force the send when a navigation URL must flow even if the rendered
        // output is unchanged. No send → no-op (empty byte array to the test seam).
        if (!await TryEmitFrameAsync(historyUrl is not null).ConfigureAwait(false))
        {
            return Array.Empty<byte>();
        }

        _htmlBuffers.Commit();
        return copyFrame ? _lastSentBuffer!.WrittenSpan.ToArray() : SentWithoutCopy;
    }

    private async Task<byte[]> HandleNavigateAsync(JsonElement root, bool copyFrame)
    {
        var navPath = root.TryGetProperty("path", out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString()
            : null;
        if (string.IsNullOrEmpty(navPath))
        {
            return Array.Empty<byte>();
        }

        var navQueryString = root.TryGetProperty("query", out var q) && q.ValueKind == JsonValueKind.String
            ? q.GetString() ?? string.Empty
            : string.Empty;
        var replace = root.TryGetProperty("replace", out var rEl) && rEl.ValueKind == JsonValueKind.True;

        // Before the lock: this is what ends the wait of the navigation holding it.
        _arrivals.Read();
        return await NavigateAsync(navPath, navQueryString, replace, copyFrame).ConfigureAwait(false);
    }

    private async Task<byte[]> NavigateAsync(string navPath, string navQueryString, bool replace, bool copyFrame)
    {
        var fullUrl = navPath;
        if (!string.IsNullOrEmpty(navQueryString))
        {
            fullUrl += navQueryString.StartsWith('?') ? navQueryString : "?" + navQueryString;
        }

        using var work = EnterWorkScope();
        if (!await EnterAsync().ConfigureAwait(false))
        {
            return Array.Empty<byte>();
        }

        try
        {
            // A newer navigation is already waiting behind this one: the reader asked for that page since.
            if (!_arrivals.Starts())
            {
                return Array.Empty<byte>();
            }

            var routeState = Services.GetRequiredService<RouteState>();
            Services.GetRequiredService<Navigator>().EventBegins();
            routeState.Path = navPath;
            routeState.Query = QueryString.Parse(navQueryString);

            try
            {
                // The page a navigation mounts may send the reader on, as it may from a handler.
                using var navigating = Services.GetRequiredService<Navigator>().EnterHandler(goesOn: true);

                // Navigation always flows — force the send even when the rendered output is unchanged.
                if (!await BuildPayloadCoalescingRerendersAsync(fullUrl, replace, arriving: true).ConfigureAwait(false)
                    || !await TryEmitFrameAsync(true).ConfigureAwait(false))
                {
                    return Array.Empty<byte>();
                }

                _htmlBuffers.Commit();
                return copyFrame ? _lastSentBuffer!.WrittenSpan.ToArray() : SentWithoutCopy;
            }
            catch (Exception ex)
            {
                RaskDiagnostics.Report(
                    RaskLogLevel.Error,
                    "Rask.Wasm",
                    $"Rask WASM navigate '{navPath}' threw",
                    ex);
                return Array.Empty<byte>();
            }
        }
        finally
        {
            InHandlerScope = false;
            _lock.Release();
            _ = DrainRenderRequestedAfterScope();
        }
    }

    // arriving: the payload carries a navigation, so its page is built at once and its loads follow.
    // False when nothing was built, and nothing is to be sent.
    // settle: a build that carries no navigation waits for the reads it starts — a handler's render does.
    private async Task<bool> BuildPayloadCoalescingRerendersAsync(string? historyUrl,
        bool replace, bool publishOnly = false, bool arriving = false, bool settle = false)
    {
        // First build emits any pending history navigation. If a dispose callback (or other
        // synchronous code reached during RenderAsLiveRoot) requested another render via
        // StateHasChanged, it set _pendingRenderInScope=true — rebuild so the dispatch's
        // returned payload carries the post-dispose state.
        //
        // historyUrl/replace flow through every rebuild: only the LAST result is returned
        // and sent, so re-passing the captured nav target is the only way for it to land
        // in the actually-emitted frame. Dropping them on the rebuild (as the previous
        // implementation did) silently swallowed handler-initiated navigation whenever a
        // publish-render rebuild fired — e.g. clicking the "Live ticker" sidebar entry
        // triggered LiveTicker.OnRendered, whose Chart.js-draw continuation requested
        // a publish render via `_pendingRenderInScope`; the rebuild then produced a
        // history-less payload and the URL stayed pinned to /index.html even though the
        // page itself routed correctly. There's no "duplicate pushState" risk because the
        // historyUrl here is a local captured before the call, not a fresh navigator
        // consumption — passing it twice still lands exactly one pushState on the client.
        // commitCache:false — every iteration diffs against the SAME (last-sent) baseline
        // rather than promoting its own render. Only the LAST build is sent, so committing each
        // intermediate rotation would make the final build diff against an un-sent render —
        // shipping a tiny stale diff (e.g. a head-only diff after a real page swap) that never
        // updates the body. We commit the final render once, after the loop. Each rebuild
        // overwrites _htmlBuffers.Current, so it holds the final render when the loop settles.
        _pendingRenderInScope = false;
        _guardedTo = null;
        var budget = 2;
        FollowRedirect(ref historyUrl, ref replace, ref budget);
        if (!await BuildPayloadAsync(historyUrl, replace, publishOnly, false, settle && !arriving)
                .ConfigureAwait(false))
        {
            _pendingRenderInScope = false;
            return false;
        }

        while (FollowRedirect(ref historyUrl, ref replace, ref budget) || (_pendingRenderInScope && budget-- > 0))
        {
            _pendingRenderInScope = false;
            if (!await BuildPayloadAsync(historyUrl, replace, publishOnly, false).ConfigureAwait(false))
            {
                _pendingRenderInScope = false;
                return false;
            }
        }

        // Commit the final, actually-sent render as the new diff baseline exactly once.
        _renderCache?.Snapshot();

        // A request still parked here is past the budget, and is NOT dropped: the scope's end hands it to
        // DrainRenderRequestedAfterScope, which makes it a render of its own, as the server session does.
        // Dropping it left the state last written undrawn until the next event. The budget bounds one
        // dispatch; what comes without end after it is slowed and named by RenderPace.
        return true;
    }

    // A page that navigated as it mounted or updated: the payload just built is of a page the reader is not to
    // see, so the next build is of its destination and carries that address. The navigator stops a loop.
    private bool FollowRedirect(ref string? historyUrl, ref bool replace, ref int budget)
    {
        _navigator ??= Services.GetRequiredService<Navigator>();

        // The route guard moved the last build to another page: a rebuild carries that page's address, not the one
        // the build was asked for.
        if (_guardedTo is { } guarded)
        {
            _guardedTo = null;
            historyUrl = guarded;
            replace = true;
        }

        // Go.Out: the reader leaves for a page of this site the app does not render, and nothing follows. From the
        // first page, as the address of a redirect would, it takes that page's entry; from a link, the link's.
        if (_navigator.TryConsumeExit(out var exit))
        {
            JSInterop.LeaveTo(LocalUrl.Sanitize(exit), replace);
        }

        if (!_navigator.TryConsumeRedirect(out var url, out var redirectReplace))
        {
            return false;
        }

        replace = replace || (historyUrl is null && redirectReplace);
        historyUrl = url;
        budget = 2;
        return true;
    }

    private Navigator? _navigator;

    // Where the route guard last sent a build instead of the page it was asked for, for the rebuilds that follow it.
    private string? _guardedTo;

    // The navigate calls made and not yet started.
    private readonly NavigationArrivals _arrivals = new();

    protected override bool LeavingThePage() => (_navigator ??= Services.GetRequiredService<Navigator>()).RedirectPending;

    // midFlight: the repaint of a page whose handler is still working. The walk takes its turn with that
    // handler's navigation: made first, the page is the dispatch's to build and nothing is walked here — a walk
    // that saw the moved route would mount the destination with nobody waiting for it. Null then.
    private (ReadOnlyMemory<char> Html, FrameWriter? Frames)? RenderOnce(bool publishOnly, bool midFlight)
    {
        if (!midFlight)
        {
            return (RenderTreeToHtml(publishOnly, out var frames), frames);
        }

        // The page's turn first, then the navigator, as the handler takes them (PageTurn).
        using var turn = PageTurn.Take(WhoseTurn, by: null, "a repaint");
        lock (_navigator!.Moving)
        {
            return _navigator.NavigationPending ? null : (RenderTreeToHtml(publishOnly, out var frames), frames);
        }
    }

    // One render, of the kind its payload calls for. Null when the handler behind a mid-flight repaint has navigated.
    private async ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)?> RenderForAsync(
        bool publishOnly, bool settling, bool midFlight)
    {
        return settling && HandlerBudget > TimeSpan.Zero
            ? await RenderSettlingAsync(publishOnly).ConfigureAwait(false)
            : RenderOnce(publishOnly, midFlight);
    }

    // A handler's page, waited for within the handler budget. Null when the session was disposed meanwhile.
    private async ValueTask<(ReadOnlyMemory<char> Html, FrameWriter? Frames)?> RenderSettlingAsync(bool publishOnly)
    {
        try
        {
            return await RenderInWavesAsync(publishOnly, HandlerBudget, _goneToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (_disposed)
        {
            return null;
        }
    }

    // commitCache=false defers the render-cache rotation to the caller (the coalescing loop),
    // so intermediate rebuilds diff against the stable last-sent baseline instead of against
    // each other. Only the final, actually-sent build's render becomes the new baseline (the
    // loop calls Snapshot once after it settles). Direct senders (RenderInScopeAsync,
    // InitialRenderAsync) leave it true: their payload reaches the client, so it must commit.
    // Points the route at the sign-in page when nobody is signed in to see the page it is on, and answers the address
    // the browser should then show; null when the page is shown — allowed, or drawn as forbidden in its layouts.
    private async Task<string?> GuardRouteAsync()
    {
        var routeState = Services.GetRequiredService<RouteState>();
        if (SignInAgain(routeState) is { } signIn)
        {
            return signIn;
        }

        if (!RouteResolver.TryResolve(routeState.RoutePath, out var chain))
        {
            return null;
        }

        var user = Services.GetService<IUserProvider>()?.Current
                   ?? new ClaimsPrincipal(new ClaimsIdentity());
        var authResult = await RouteAuthorizationGuard
            .Evaluate(Services, chain, user)
            .ConfigureAwait(false);
        // A signed-in person the route forbids stays on it: the router draws its layouts and the forbidden sentence
        // in place of the page. Someone not signed in is sent to sign in.
        routeState.Forbidden = authResult.Outcome == RouteAuthorizationOutcome.Forbid ? authResult.FailedOnPage : null;
        if (authResult.Outcome is RouteAuthorizationOutcome.Allow or RouteAuthorizationOutcome.Forbid)
        {
            return null;
        }

        // [Guest]: a signed-in reader is sent to the page the attribute names, before this one is built.
        if (authResult.Outcome == RouteAuthorizationOutcome.Redirect)
        {
            var then = LocalUrl.Sanitize(authResult.RedirectTo);
            var at = then.IndexOf('?', StringComparison.Ordinal);
            routeState.Path = at < 0 ? then : then[..at];
            routeState.Query = at < 0 ? QueryCollection.Empty : QueryString.Parse(then[at..]);
            return then;
        }

        return ToSignIn(routeState, SignInPage.PathIn(Services));
    }

    // A tab whose sign-in ended goes to the sign-in page with the way back, whatever page it is on, once — as a Server
    // session does (RaskEndpointExtensions.SignInAgainAsync). An app with no sign-in page of its own has nowhere to
    // send it: the page is drawn for nobody, and its guard decides as for any visitor. So is one already there, or
    // signed in again meanwhile.
    private string? SignInAgain(RouteState routeState)
    {
        if (_userWatch is not { HasEnded: true } watch)
        {
            return null;
        }

        watch.HasEnded = false;
        var signInPath = SignInPage.PathIn(Services);
        if (Services.GetService<IUserProvider>()?.Current is { } user && PrincipalRights.IsSignedIn(user)
            || string.Equals(routeState.Path, signInPath, StringComparison.OrdinalIgnoreCase)
            || !RouteResolver.TryResolve(signInPath, out _, out var notFound)
            || notFound)
        {
            return null;
        }

        return ToSignIn(routeState, signInPath);
    }

    private static string ToSignIn(RouteState routeState, string signInPath)
    {
        var returnUrl = ChallengeReturnUrl.Query(QueryString.Build(routeState.Path, routeState.Query), signInPath);
        routeState.Path = signInPath;
        routeState.Query = QueryString.Parse(returnUrl);
        return signInPath + returnUrl;
    }

    // False when the session has gone, or when the handler behind a mid-flight repaint navigated before the page
    // was walked: nothing was built.
    // settling: the payload ends a handler's dispatch, so it waits for the reads the handler started.
    // midFlight: that handler is still working, and may navigate at any await here.
    internal async Task<bool> BuildPayloadAsync(string? historyUrl, bool replace,
        bool publishOnly = false, bool commitCache = true, bool settling = false, bool midFlight = false)
    {
        await Task.Yield();

        // A render that waited out the teardown has its turn and no page: the tree is disposed.
        if (_disposed)
        {
            return false;
        }

        var navigator = _navigator ??= Services.GetRequiredService<Navigator>();
        if (midFlight && navigator.NavigationPending)
        {
            return false;
        }

        if (await GuardRouteAsync().ConfigureAwait(false) is { } guardUrl)
        {
            historyUrl = guardUrl;
            replace = true;
            _guardedTo = guardUrl;
        }

        // Render + decide diff-vs-full + write the frame — shared with the Server host
        // (LiveSessionBase). WASM has no AuthInstruction in the diff codec (the route-auth guard
        // above already redirected), so auth is null; the data-rask-root id is the constant "wasm".
        var rendered = await RenderForAsync(publishOnly, settling, midFlight).ConfigureAwait(false);

        // Disposed while its page was waited for: what was rendered is of a tree that has gone.
        if (_disposed || rendered is not var (html, frameWriter))
        {
            return false;
        }

        var download = ConsumeDownload();

        // Drain IJSRuntime calls queued during the render walk (e.g. an OnRendered focus). They
        // ride this frame's jsInvokes and the client runs them AFTER applyDiff, so they act on the
        // committed DOM. _lastBuildHadJsInvokes lets the caller's noop guard ship this frame even
        // when the HTML is unchanged.
        var jsInvokes = JsInvokes.Drain();
        _lastBuildHadJsInvokes = jsInvokes is not null;

        WritePayload(html, frameWriter, download, jsInvokes, historyUrl, replace,
            commitCache, auth: null, sessionId: "wasm");

        // The built frame lives in _writeBuffer; EmitFrame pushes it zero-copy. The rendered chars stay
        // in _htmlBuffers.Current for the caller's noop-guard / diff-cache baseline (committed on send).
        return true;
    }
}
