using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Live;

using static Rask.Markup;

public partial class LifecycleSyncContextTests
{
    [Fact]
    public void A_send_executes_inline()
    {
        var component = new RecordingComponent();
        var ctx = new LifecycleSyncContext(component, quiescence: null);
        var thread = -1;

        ctx.Send(_ => thread = Environment.CurrentManagedThreadId, null);

        Assert.Equal(Environment.CurrentManagedThreadId, thread);
        Assert.Equal(0, component.RenderRequests);
    }

    [Fact]
    public async Task A_post_triggers_StateHasChanged_after_the_callback()
    {
        var component = new RecordingComponent();
        var ctx = new LifecycleSyncContext(component, quiescence: null);
        var ran = new TaskCompletionSource();

        ctx.Post(_ => ran.SetResult(), null);
        await ran.Task;

        await WaitFor.True(() => component.RenderRequests > 0, "the render the posted continuation asks for");

        Assert.Equal(1, component.RenderRequests);
    }

    [Fact]
    public async Task A_post_suppresses_the_execution_context_flow()
    {
        var component = new RecordingComponent();
        var ctx = new LifecycleSyncContext(component, quiescence: null);
        var asyncLocal = new AsyncLocal<string?> { Value = "outer" };
        string? observed = null;
        var done = new TaskCompletionSource();

        ctx.Post(_ =>
        {
            observed = asyncLocal.Value;
            done.SetResult();
        }, null);

        await done.Task;

        Assert.Null(observed);
    }

    [Fact]
    public async Task A_post_before_the_walk_holds_the_event_waits_for_the_hold()
    {
        var component = new RecordingComponent();
        var ctx = new LifecycleSyncContext(component, quiescence: null) { AwaitsHold = true };
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        ctx.Post(_ => ran.SetResult(), null);
        var beforeHold = ran.Task.IsCompleted;
        ctx.Held();
        await ran.Task;

        Assert.False(beforeHold);
        Assert.True(ran.Task.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task A_continuation_that_parks_after_its_hold_came_goes_on_at_once()
    {
        // The window between Post's look at AwaitsHold and the park: the hold has come, and found nothing parked yet.
        var component = new RecordingComponent();
        var ctx = new LifecycleSyncContext(component, quiescence: null) { AwaitsHold = true };
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ctx.Held();

        var parked = LifecycleSyncContext.WaitForHold(ctx, _ => ran.SetResult(), null);
        await ran.Task;

        Assert.True(parked);
        Assert.True(ran.Task.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task One_hooks_wait_is_its_own_and_another_hooks_hold_releases_nothing()
    {
        var waiting = new LifecycleSyncContext(new RecordingComponent(), quiescence: null) { AwaitsHold = true };
        var other = new LifecycleSyncContext(new RecordingComponent(), quiescence: null) { AwaitsHold = true };
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting.Post(_ => ran.SetResult(), null);

        other.Held();
        var afterOthersHold = ran.Task.IsCompleted;
        waiting.Held();
        await ran.Task;

        Assert.True(waiting.Waited);
        Assert.False(other.Waited);
        Assert.False(afterOthersHold);
        Assert.True(ran.Task.IsCompletedSuccessfully);
    }

    [Fact]
    public void CreateCopy_gives_an_independent_instance()
    {
        var component = new RecordingComponent();
        var ctx = new LifecycleSyncContext(component, quiescence: null);

        var copy = ctx.CreateCopy();

        Assert.NotSame(ctx, copy);
        Assert.IsType<LifecycleSyncContext>(copy);
    }

    private sealed class RecordingComponent : Component, IRenderHandle
    {
        public int RenderRequests;

        public RecordingComponent() => RenderHandle = this;

        public Task RequestRender()
        {
            Interlocked.Increment(ref RenderRequests);
            return Task.CompletedTask;
        }

        protected override Component? Render() => Span;
    }
}
