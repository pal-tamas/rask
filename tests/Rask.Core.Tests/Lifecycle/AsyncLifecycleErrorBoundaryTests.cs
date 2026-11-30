using System.Text;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Lifecycle;

using static Rask.Core.Tests.Markup;

[Collection("ConsoleRedirect")]
public partial class AsyncLifecycleErrorBoundaryTests
{
    [Fact]
    public async Task A_throwing_OnMountAsync_trips_the_ancestor_boundary()
    {
        var sp = RenderHarness.EmptyServices();
        var child = new FaultingComponent(FaultPoint.MountAsync);
        var boundary = ErrorBoundary;
        boundary.SetProps(new Component[] { child }, null);

        // Drive a render so the descendant gets stamped with its Boundary, then its
        // Mount fires. The faulted Task continuation routes through Boundary.Trip.
        using (LiveRenderContext.Begin(boundary, sp))
        {
            _ = boundary.ToHtml();
            child.RaiseLifecycleBeforeRender(true);
            await child.Fault.Task;
            await WaitFor.True(() => boundary.Error is not null, Budget, "the boundary to trip");
        }

        Assert.Equal("mount-async", boundary.Error!.Message);
    }

    [Fact]
    public async Task A_throwing_OnPropsChangedAsync_trips_the_ancestor_boundary()
    {
        var sp = RenderHarness.EmptyServices();
        var child = new FaultingComponent(FaultPoint.PropsAsync);
        var boundary = ErrorBoundary;
        boundary.SetProps(new Component[] { child }, null);

        using (LiveRenderContext.Begin(boundary, sp))
        {
            _ = boundary.ToHtml();
            child.RaiseLifecycleBeforeRender(true);
            await child.Fault.Task;
            await WaitFor.True(() => boundary.Error is not null, Budget, "the boundary to trip");
        }

        Assert.Equal("props-async", boundary.Error!.Message);
    }

    [Fact]
    public async Task An_async_fault_with_no_boundary_anywhere_logs_to_the_console_error_once_a_walk_has_met_the_component()
    {
        var sp = RenderHarness.EmptyServices();
        var child = new FaultingComponent(FaultPoint.MountAsync);
        // No boundary, and no walk yet: the fault waits for the walk that says so, then is logged.

        var origErr = Console.Error;
        // The logging happens on the threadpool continuation while this test reads the buffer, so the
        // writer has to be safe for a concurrent write + snapshot — StringWriter is not.
        var sw = new LockedWriter();
        Console.SetError(sw);
        try
        {
            using (LiveRenderContext.Begin(child, sp))
            {
                child.RaiseLifecycleBeforeRender(true);
                await child.Fault.Task;
                await WaitFor.True(() => HeldHookFault.Holds(child), Budget, "the fault to wait for the walk");
            }

            _ = new StubComponent(() => Div[child]).RenderAsLiveRoot(sp);
            await WaitFor.True(() => sw.Text.Contains("mount-async", StringComparison.Ordinal),
                Budget, "the fault to reach Console.Error");
        }
        finally
        {
            Console.SetError(origErr);
        }

        Assert.Contains("FaultingComponent", sw.Text);
    }

    [Fact]
    public async Task A_trip_from_an_async_fault_requests_a_render_via_the_handle()
    {
        // Boundary.Trip calls StateHasChanged which uses RenderHandle.RequestRender.
        // Without a render request, the live root would never re-render with the fallback.
        var sp = RenderHarness.EmptyServices();
        var child = new FaultingComponent(FaultPoint.MountAsync);
        var boundary = ErrorBoundary;
        var handle = new RecordingHandle();
#pragma warning disable RASK045 // the render handle is the test's own, set the way the runtime sets it
        boundary.RenderHandle = handle;
#pragma warning restore RASK045
        boundary.SetProps(new Component[] { child }, null);

        using (LiveRenderContext.Begin(boundary, sp))
        {
            _ = boundary.ToHtml();
            child.RaiseLifecycleBeforeRender(true);
            await child.Fault.Task;
            await handle.Requested.Task.WaitAsync(Budget, TestContext.Current.CancellationToken);
        }

        Assert.True(handle.RequestRenderCount >= 1,
            $"expected boundary trip to request render, got {handle.RequestRenderCount}");
    }

    // The async-fault path uses TaskContinuationOptions.ExecuteSynchronously, but the initial
    // Task.Yield inside FaultingComponent hops onto the threadpool, so the continuation lands
    // whenever the pool gets to it. These waits used to be a fixed 50ms of Task.Delay, which is not a
    // synchronisation primitive: on a loaded machine the pool had not run it yet when the assert read
    // the result, and the gate failed on a diff that could not have caused it (#769). Waiting for the
    // outcome is fast when the pool is idle and patient when it is not, so the budget can be generous.
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(30);

    private enum FaultPoint
    {
        MountAsync,
        PropsAsync
    }

    private sealed class FaultingComponent : Component
    {
        private readonly FaultPoint _faultPoint;

        public FaultingComponent(FaultPoint faultOn) => _faultPoint = faultOn;
        public TaskCompletionSource Fault { get; } = new();

        protected override async Task OnMount()
        {
            if (_faultPoint != FaultPoint.MountAsync)
            {
                return;
            }

            await Task.Yield();
            Fault.TrySetResult();
            throw new InvalidOperationException("mount-async");
        }

        protected override async Task OnUpdated()
        {
            if (_faultPoint != FaultPoint.PropsAsync)
            {
                return;
            }

            await Task.Yield();
            Fault.TrySetResult();
            throw new InvalidOperationException("props-async");
        }

        protected override Component? Render() => Span[Text.Value("loading")];
    }

    private sealed class RecordingHandle : IRenderHandle
    {
        public int RequestRenderCount;

        // Signalled on the first render request, so the test awaits the event rather than a duration.
        public TaskCompletionSource Requested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task RequestRender()
        {
            Interlocked.Increment(ref RequestRenderCount);
            Requested.TrySetResult();
            return Task.CompletedTask;
        }
    }

    /// <summary>A <see cref="TextWriter" /> whose buffer can be read while another thread writes to it.</summary>
    private sealed class LockedWriter : TextWriter
    {
        private readonly StringBuilder _buffer = new();

        public override Encoding Encoding => Encoding.UTF8;

        public string Text
        {
            get { lock (_buffer) { return _buffer.ToString(); } }
        }

        public override void Write(char value)
        {
            lock (_buffer) { _buffer.Append(value); }
        }

        public override void Write(string? value)
        {
            lock (_buffer) { _buffer.Append(value); }
        }

        public override void WriteLine(string? value)
        {
            lock (_buffer) { _buffer.AppendLine(value); }
        }
    }
}
