using System.Text.Json;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

public partial class AsyncHandlerRenderingTests
{
    private static JsonElement EmptyPayload => JsonDocument.Parse("{}").RootElement;

    [Fact]
    public async Task With_no_budget_an_async_handler_renders_before_and_after_each_await()
    {
        var state = "init";
        var handle = new RecordingRenderHandle(() => state);
        var component = new StubComponent(Span) { RenderHandle = handle };

        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            state = "A";
            await Task.Yield();
            state = "B";
            await Task.Yield();
            state = "C";
        }));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);

        Assert.Contains("A", handle.Snapshots);
        Assert.Contains("B", handle.Snapshots);
        Assert.Contains("C", handle.Snapshots);

        var firstA = handle.Snapshots.IndexOf("A");
        var firstB = handle.Snapshots.IndexOf("B");
        var firstC = handle.Snapshots.IndexOf("C");
        Assert.True(firstA < firstB && firstB < firstC,
            $"expected progression A→B→C, got: [{string.Join(",", handle.Snapshots)}]");
    }

    [Fact]
    public async Task With_no_budget_an_async_handler_with_a_string_payload_also_renders_progressively()
    {
        var state = "init";
        var handle = new RecordingRenderHandle(() => state);
        var component = new StubComponent(Span) { RenderHandle = handle };

        component.RegisterTestHandler("h0", new Func<string, Task>(async value =>
        {
            state = "got:" + value;
            await Task.Yield();
            state = "done:" + value;
        }));

        var payload = JsonDocument.Parse("{\"value\":\"hi\"}").RootElement;
        await component.TryInvokeHandlerAsync("h0", payload);

        Assert.Contains("got:hi", handle.Snapshots);
        Assert.Contains("done:hi", handle.Snapshots);
    }

    [Fact]
    public async Task An_async_handler_that_finishes_within_the_budget_is_repainted_at_none_of_its_awaits()
    {
        var state = "init";
        var handle = new RecordingRenderHandle(() => state) { Budget = TimeSpan.FromMinutes(5) };
        var component = new StubComponent(Span) { RenderHandle = handle };
        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            state = "loading";
            await Task.Yield();
            state = "half";
            await Task.Yield();
            state = "done";
        }));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);

        // The dispatch's own render, which follows, is the one frame: "loading" and "half" were never shown.
        Assert.Empty(handle.Snapshots);
        Assert.Equal("done", state);
    }

    [Fact]
    public async Task A_handler_still_running_when_the_budget_is_spent_is_repainted_once_as_it_stands()
    {
        var state = "init";
        var handle = new RecordingRenderHandle(() => state) { Budget = TimeSpan.FromMilliseconds(20) };
        var component = new StubComponent(Span) { RenderHandle = handle };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            state = "saving";
            await release.Task.ConfigureAwait(false);
            state = "saved";
        }));

        var dispatch = component.TryInvokeHandlerAsync("h0", EmptyPayload);
        await WaitFor.True(() => handle.Count > 0, "the repaint at the budget");
        var atTheBudget = handle.Copy();
        release.SetResult();
        await dispatch;

        Assert.Equal(["saving"], atTheBudget);
    }

    [Fact]
    public async Task Past_the_budget_a_handlers_continuations_repaint_before_and_after_as_they_did()
    {
        var state = "init";
        var handle = new RecordingRenderHandle(() => state) { Budget = TimeSpan.FromMilliseconds(20) };
        var component = new StubComponent(Span) { RenderHandle = handle };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            state = "saving";
            await release.Task;
            state = "saved";
        }));

        var dispatch = component.TryInvokeHandlerAsync("h0", EmptyPayload);
        await WaitFor.True(() => handle.Count > 0, "the repaint at the budget");
        release.SetResult();
        await dispatch;

        Assert.Equal("saving", handle.Copy()[0]);
        Assert.Equal("saved", handle.Copy()[^1]);
    }

    [Fact]
    public async Task A_handler_that_throws_within_the_budget_is_not_repainted_and_its_fault_reaches_the_dispatch()
    {
        var handle = new RecordingRenderHandle(() => "") { Budget = TimeSpan.FromMinutes(5) };
        var component = new StubComponent(Span) { RenderHandle = handle };
        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            await Task.Yield();
            throw new InvalidOperationException("refused");
        }));

        var fault = await Record.ExceptionAsync(async () => await component.TryInvokeHandlerAsync("h0", EmptyPayload));

        Assert.Empty(handle.Snapshots);
        Assert.True(fault is null or InvalidOperationException, fault?.ToString());
    }

    [Fact]
    public async Task A_sync_action_handler_does_not_invoke_render_in_scope()
    {
        var handle = new RecordingRenderHandle(() => "");
        var component = new StubComponent(Span) { RenderHandle = handle };

        var ran = false;
        component.RegisterTestHandler("h0", new Action(() => ran = true));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);

        Assert.True(ran);
        Assert.Empty(handle.Snapshots);
    }

    [Fact]
    public async Task An_async_handler_with_no_awaits_does_not_invoke_render_in_scope()
    {
        var handle = new RecordingRenderHandle(() => "");
        var component = new StubComponent(Span) { RenderHandle = handle };

        component.RegisterTestHandler("h0", new Func<Task>(() => Task.CompletedTask));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);

        Assert.Empty(handle.Snapshots);
    }

    [Fact]
    public async Task State_an_async_handler_mutates_after_an_await_repaints_without_StateHasChanged()
    {
        // The contract behind https://rask.sh/docs/guides/data/: an awaited DOM event handler needs no explicit
        // StateHasChanged() — after the handler returns the framework re-marks the owner dirty, so the
        // dispatcher's unconditional post-handler render repaints mutations made past the mid-await
        // window. The render handle here consumes the dirty flag on every render exactly like the real
        // RenderForLive does, so this proves the POST-await re-mark, not just the mark-before-run:
        // without it, the final render below would be a stale cache hit (RenderCount unchanged).
        var component = new CountingComponent();
        var handle = new RecordingRenderHandle(() => component.LastRendered, onRender: () => component.RenderForLive());
        component.RenderHandle = handle;

        component.RenderForLive(); // first paint: populate the render cache and clear the dirty flag
        var rendersAfterFirstPaint = component.RenderCount;

        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            await Task.Yield(); // mid-await render fires here and consumes the dirty flag
            component.State = "reloaded"; // the post-await mutation (e.g. _products = await Load())
        }));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);
        var rendersAfterHandler = component.RenderCount;

        // Simulate the dispatcher's post-handler render. A clean component would cache-hit here.
        component.RenderForLive();

        Assert.True(component.RenderCount > rendersAfterFirstPaint, "the handler should have driven renders");
        Assert.True(component.RenderCount > rendersAfterHandler,
            "dispatcher render must re-execute — the handler left the component dirty, no StateHasChanged() needed");
        Assert.Equal("reloaded", component.LastRendered);
    }

    [Fact]
    public async Task An_async_handler_without_a_render_handle_does_not_throw()
    {
        var component = new StubComponent(Span);
        Assert.Null(component.RenderHandle);

        component.RegisterTestHandler("h0", new Func<Task>(async () => await Task.Yield()));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);
    }

    [Fact]
    public async Task An_async_handler_does_not_leave_the_handler_sync_context_installed()
    {
        var handle = new RecordingRenderHandle(() => "");
        var component = new StubComponent(Span) { RenderHandle = handle };

        component.RegisterTestHandler("h0", new Func<Task>(async () => await Task.Yield()));

        await component.TryInvokeHandlerAsync("h0", EmptyPayload);

        Assert.IsNotType<HandlerSyncContext>(SynchronizationContext.Current);
    }

    [Fact]
    public async Task A_handler_whose_repaint_between_two_awaits_throws_still_runs_to_its_end_and_faults_with_that()
    {
        // Before this the repaint ahead of a continuation threw, the continuation was never run, and the
        // handler's task never ended: it held its session's lock for good.
        var renders = 0;
        var painted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handle = new RecordingRenderHandle(() => "", onRender: () =>
        {
            painted.TrySetResult();
            if (Interlocked.Increment(ref renders) == 2)
            {
                throw new InvalidOperationException("repaint-boom");
            }
        });
        var component = new StubComponent(Span) { RenderHandle = handle };
        var finished = false;
        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            await gate.Task;
            finished = true;
        }));

        var dispatch = component.TryInvokeHandlerAsync("h0", EmptyPayload).AsTask();
        await painted.Task.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken);
        gate.SetResult();
        var fault = await Assert.ThrowsAsync<InvalidOperationException>(
            () => dispatch.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken));

        Assert.Equal("repaint-boom", fault.Message);
        Assert.True(finished, "the code after the await was skipped");
        Assert.Equal(3, renders);
    }

    [Fact]
    public async Task A_handler_whose_first_repaint_throws_still_runs_to_its_end_and_faults_with_that()
    {
        // Before this the dispatch ended with the repaint's fault while the handler was still running: its
        // session's lock went to the next event, which then ran beside it.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handle = new RecordingRenderHandle(() => "", onRender: () => throw new InvalidOperationException("repaint-boom"));
        var component = new StubComponent(Span) { RenderHandle = handle };
        var finished = false;
        component.RegisterTestHandler("h0", new Func<Task>(async () =>
        {
            await gate.Task.ConfigureAwait(false);
            finished = true;
        }));

        var dispatch = component.TryInvokeHandlerAsync("h0", EmptyPayload).AsTask();
        var endedBesideItsHandler = dispatch.IsCompleted;
        gate.SetResult();
        var fault = await Assert.ThrowsAsync<InvalidOperationException>(
            () => dispatch.WaitAsync(WaitFor.HangCeiling, TestContext.Current.CancellationToken));

        Assert.False(endedBesideItsHandler, "the dispatch ended while its handler was still running");
        Assert.Equal("repaint-boom", fault.Message);
        Assert.True(finished, "the code after the await was skipped");
    }

    private sealed class CountingComponent : Component
    {
        public int RenderCount { get; private set; }
        public string State { get; set; } = "init";
        public string LastRendered { get; private set; } = "";

        protected override Component? Render()
        {
            RenderCount++;
            LastRendered = State;
            return Span[State];
        }
    }

    private sealed class RecordingRenderHandle : IRenderHandle
    {
        private readonly Func<string> _snapshot;
        private readonly Action? _onRender;

        public RecordingRenderHandle(Func<string> snapshot, Action? onRender = null)
        {
            _snapshot = snapshot;
            _onRender = onRender;
        }

        public List<string> Snapshots { get; } = new();

        public TimeSpan Budget { get; init; }

        TimeSpan IRenderHandle.HandlerRepaintBudget => Budget;

        public int Count
        {
            get
            {
                lock (Snapshots)
                {
                    return Snapshots.Count;
                }
            }
        }

        public List<string> Copy()
        {
            lock (Snapshots)
            {
                return [.. Snapshots];
            }
        }

        public Task RequestRender() => Task.CompletedTask;

        Task IRenderHandle.RenderInScopeAsync()
        {
            lock (Snapshots)
            {
                Snapshots.Add(_snapshot());
            }

            _onRender?.Invoke();
            return Task.CompletedTask;
        }
    }
}

internal static class StubComponentTestExtensions
{
    public static void RegisterTestHandler(this Component component, string id, Delegate handler)
    {
        // RegisterHandler issues sequential ids starting at h0; the first call returns "h0".
        var actual = component.RegisterHandler(handler);
        if (actual != id)
        {
            throw new InvalidOperationException($"expected handler id {id}, got {actual}");
        }
    }
}
