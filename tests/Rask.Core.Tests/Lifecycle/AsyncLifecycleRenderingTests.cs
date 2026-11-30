using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Lifecycle;

using static Rask.Core.Tests.Markup;

public partial class AsyncLifecycleRenderingTests
{
    [Fact]
    public async Task OnMountAsync_triggers_StateHasChanged_after_each_await()
    {
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var c = new ProgressiveComponent { RenderHandle = handle };

        using (var ctx = LiveRenderContext.Begin(c, sp))
        {
            var resolved = ctx.GetOrCreate(_ => c);
            LiveRenderContext.NotifyParameters(resolved, true);
        }

        await c.Started.Task;
        await c.Step1.Task;
        await c.Step2.Task;
        await c.Done.Task;
        // Wait for the Post→StateHasChanged dispatches to land, rather than guessing how long they take.
        await WaitUntilAsync(() => handle.RequestRenderCount >= 2);

        Assert.True(handle.RequestRenderCount >= 2,
            $"expected progressive renders after awaits, got {handle.RequestRenderCount}");
    }

    [Fact]
    public async Task A_trailing_await_in_OnMountAsync_fires_exactly_one_render()
    {
        // Regression: when the last statement of an async lifecycle hook is an await,
        // the LifecycleSyncContext.Post path AND the terminal ContinueWith both used
        // to fire StateHasChanged back-to-back — observable on the lifecycle showcase
        // page as the Render #N badge jumping from #1 to #3 instead of #1 to #2 after
        // Mount's await completed. Post sets PostFired before launching its
        // Task.Run, so the terminal callback (which fires synchronously from inside
        // d(state) when the user method's last statement is an await) reads the flag
        // and short-circuits.
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var c = new SingleAwaitComponent { RenderHandle = handle };

        using (var ctx = LiveRenderContext.Begin(c, sp))
        {
            var resolved = ctx.GetOrCreate(_ => c);
            LiveRenderContext.NotifyParameters(resolved, true);
        }

        await c.Done.Task;
        await WaitUntilAsync(() => handle.RequestRenderCount >= 1);
        // Settle: the claim is exactly one, and only elapsed time evidences the absence of a second.
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(1, handle.RequestRenderCount);
    }

    [Fact]
    public async Task OnMountAsync_with_ConfigureAwait_false_still_fires_the_terminal_render()
    {
        // When the user uses ConfigureAwait(false) the continuation does NOT route
        // through LifecycleSyncContext.Post, so PostFired stays false and the terminal
        // ContinueWith MUST still fire its StateHasChanged — otherwise such hooks
        // would never trigger a follow-up render at all.
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var c = new ConfigureAwaitFalseComponent { RenderHandle = handle };

        using (var ctx = LiveRenderContext.Begin(c, sp))
        {
            var resolved = ctx.GetOrCreate(_ => c);
            LiveRenderContext.NotifyParameters(resolved, true);
        }

        c.Gate.SetResult();
        await c.Done.Task;
        await WaitUntilAsync(() => handle.RequestRenderCount >= 1);
        // Settle: the claim is exactly one, and only elapsed time evidences the absence of a second.
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal(1, handle.RequestRenderCount);
    }

    [Fact]
    public async Task OnMountAsync_with_no_awaits_does_not_trigger_an_extra_render()
    {
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var c = new SyncCompletingComponent { RenderHandle = handle };

        using (var ctx = LiveRenderContext.Begin(c, sp))
        {
            var resolved = ctx.GetOrCreate(_ => c);
            LiveRenderContext.NotifyParameters(resolved, true);
        }

        await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Equal(0, handle.RequestRenderCount);
    }

    [Fact]
    public async Task A_completed_await_in_OnRenderedAsync_triggers_a_rerender()
    {
        // OnRendered auto-rerenders on continuation completion — same ergonomics
        // as Mount, so users can `_x = await ...;` without calling
        // StateHasChanged. The continuation routes through RequestPublishRender
        // so the resulting walk is loop-safe (already-rendered components skip the
        // hook).
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var c = new RenderedAsyncProbe { RenderHandle = handle };

        c.RenderAsLiveRoot(sp);

        await Task.Delay(20, TestContext.Current.CancellationToken);
        var beforeGate = handle.RequestPublishRenderCount;

        c.Gate.SetResult();
        await WaitUntilAsync(() => handle.RequestPublishRenderCount > beforeGate);

        Assert.True(handle.RequestPublishRenderCount > beforeGate,
            $"expected auto-rerender after OnRendered continuation; " +
            $"publish-before={beforeGate} publish-after={handle.RequestPublishRenderCount}");
    }

    [Fact]
    public async Task OnRenderedAsync_awaiting_on_every_render_does_not_loop()
    {
        // Regression for the render-storm leak: a component that unconditionally awaits
        // something in OnRendered (without an `if (!firstRender) return;` guard)
        // used to drive an infinite render loop. The continuation's auto-rerender goes
        // through RequestPublishRender which flags the resulting walk as publishOnly,
        // so already-rendered components don't re-enter their OnRendered hook on
        // the publish frame — no fresh continuation, no fresh request → loop broken.
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var c = new AlwaysAwaitsProbe { RenderHandle = handle };

        c.RenderAsLiveRoot(sp);
        c.Release();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        c.RenderAsLiveRoot(sp);
        c.Release();
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.True(handle.RequestRenderCount < 5,
            $"render storm detected: {handle.RequestRenderCount} renders");
    }

    [Fact]
    public async Task OnRenderedAsync_on_multiple_components_does_not_cascade()
    {
        // The structurally interesting regression: A and B both have unguarded
        // OnRendered awaits. Per-component suppression isn't enough — A's
        // continuation triggers a render walk, which re-fires B's OnRendered,
        // which on completion triggers ANOTHER walk that re-fires A's, ad infinitum.
        // The fix is the publishOnly walk mode: the continuation's render walks but
        // skips OnRendered on every already-rendered component (not just the
        // originating one), so the cascade can't kindle.
        var sp = RenderHarness.EmptyServices();
        var handle = new RecordingHandle();
        var root = new MultiAwaitProbe { RenderHandle = handle };

        root.RenderAsLiveRoot(sp);
        root.ReleaseAll();
        await Task.Delay(150, TestContext.Current.CancellationToken);

        Assert.True(handle.RequestPublishRenderCount < 8,
            $"cascade detected: {handle.RequestPublishRenderCount} publish renders");
        Assert.True(root.AOnRenderedCount < 5,
            $"A's OnRendered re-fired {root.AOnRenderedCount} times");
        Assert.True(root.BOnRenderedCount < 5,
            $"B's OnRendered re-fired {root.BOnRenderedCount} times");
    }

    private sealed class RenderedAsyncProbe : Component
    {
        public TaskCompletionSource Gate { get; } = new();

        protected override async Task OnFirstRender()
        {
            await Gate.Task;
        }

        protected override Component? Render() => Span[Text.Value("probe")];
    }

    private sealed class AlwaysAwaitsProbe : Component
    {
        private TaskCompletionSource _gate = new();

        public void Release()
        {
            var prev = Interlocked.Exchange(ref _gate, new TaskCompletionSource());
            prev.TrySetResult();
        }

        protected override Task OnRendered() => _gate.Task;

        protected override Component? Render() => Span[Text.Value("probe")];
    }

    // Two-component probe wired into one render tree. A and B each have their own
    // unguarded Rendered await. Calls to ReleaseAll complete both gates so
    // both continuations fire, exercising the multi-component cascade path.
    private sealed class MultiAwaitProbe : Component
    {
        private readonly AlwaysAwaitsProbe _a = new();
        private readonly AlwaysAwaitsProbe _b = new();
        public int AOnRenderedCount;
        public int BOnRenderedCount;

        public void ReleaseAll()
        {
            _a.Release();
            _b.Release();
        }

        protected override Component? Render() => Div[_a, _b];

        private bool _firstPending;

        // Tally hook re-entries on the root too — if the publishOnly walk is broken, these counters peg at
        // hundreds. A counts the first render, B every render after it.
        protected override Task OnFirstRender()
        {
            AOnRenderedCount++;
            _firstPending = true;
            return Task.CompletedTask;
        }

        protected override Task OnRendered()
        {
            if (_firstPending)
            {
                _firstPending = false;
            }
            else
            {
                BOnRenderedCount++;
            }

            return Task.CompletedTask;
        }
    }

    private sealed class ProgressiveComponent : Component
    {
        public TaskCompletionSource Started { get; } = new();
        public TaskCompletionSource Step1 { get; } = new();
        public TaskCompletionSource Step2 { get; } = new();
        public TaskCompletionSource Done { get; } = new();

        protected override async Task OnMount()
        {
            Started.TrySetResult();
            await Task.Yield();
            Step1.TrySetResult();
            await Task.Yield();
            Step2.TrySetResult();
            Done.TrySetResult();
        }

        protected override Component? Render() => this;
    }

    private sealed class SyncCompletingComponent : Component
    {
        protected override Task OnMount() => Task.CompletedTask;
        protected override Component? Render() => this;
    }

    private sealed class SingleAwaitComponent : Component
    {
        public TaskCompletionSource Done { get; } = new();

        protected override async Task OnMount()
        {
            await Task.Yield();
            Done.TrySetResult();
        }

        protected override Component? Render() => this;
    }

    private sealed class ConfigureAwaitFalseComponent : Component
    {
        // Released by the test once the mount has returned, so the await is still pending when the hook reaches it.
        // It used to be Task.Delay(1), which a loaded machine could finish before the hook got to its await: the hook
        // then completed synchronously, and a hook that completes synchronously is painted by the walk that ran it,
        // not by a render of its own — so the render this test waits for never came, and it timed out at 30 s.
        public TaskCompletionSource Gate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Done { get; } = new();

        protected override async Task OnMount()
        {
            await Gate.Task.ConfigureAwait(false);
            Done.TrySetResult();
        }

        protected override Component? Render() => this;
    }

    // Waits for a fire-and-forget continuation to land instead of guessing how long it takes. Fast on an
    // idle machine and correct on a loaded one, which is where a fixed delay loses: the gate runs many
    // test projects at once, and 50 ms of thread-pool latency is entirely ordinary. That is what made
    // OnMountAsync_with_ConfigureAwait_false_still_fires_the_terminal_render fail in a full gate run and pass in
    // isolation (#691).
    //
    // Only ever for the POSITIVE half of an assertion. Where a test also claims "and no more than this",
    // it keeps a short settle afterwards — nothing but elapsed time can evidence a render that did NOT
    // happen, so the upper-bound tests below still sleep on purpose.
    private static Task WaitUntilAsync(Func<bool> condition) => WaitFor.True(condition);

    private sealed class RecordingHandle : IRenderHandle
    {
        public int RequestPublishRenderCount;
        public int RequestRenderCount;

        public Task RequestRender()
        {
            Interlocked.Increment(ref RequestRenderCount);
            return Task.CompletedTask;
        }

        public Task RequestPublishRender()
        {
            Interlocked.Increment(ref RequestPublishRenderCount);
            return Task.CompletedTask;
        }
    }
}
