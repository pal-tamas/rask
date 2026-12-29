using Rask.Core.Diagnostics;
using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Lifecycle;

/// <summary>
///     A component that is not drawn after each await of its hook (<see cref="Component.RedrawnAfterAwaits" />) is drawn once
///     instead, as the hook ends — also when it throws or is called off midway, or what it had set would stay unseen.
/// </summary>
public sealed class DrawnAtItsEndTests
{
    [Theory]
    [InlineData("done")]
    [InlineData("threw")]
    [InlineData("called off")]
    public async Task A_hook_of_several_awaits_is_drawn_once_as_it_ends_however_it_ends(string end)
    {
        using var reports = RaskDiagnostics.Capture(static _ => { });
        var page = new CountingPage();
        var gauge = new Gauge(end) { RenderHandle = page };

        using (var walk = LiveRenderContext.Begin(gauge, RenderHarness.EmptyServices()))
        {
            LiveRenderContext.NotifyParameters(walk.GetOrCreate(_ => gauge), true);
        }

        for (var step = 1; step <= Gauge.Steps; step++)
        {
            await WaitFor.True(() => gauge.Waiting == step, $"the hook waits for the {step}. time");
            Assert.Equal(0, page.Asked);
            gauge.Go();
        }

        await WaitFor.True(() => page.Asked > 0, "the hook's end asks for a render");
        await gauge.Ended;
        Assert.Equal(1, page.Asked);
        Assert.Equal(Gauge.Steps, gauge.Read);
    }

    // Counts the renders it is asked for, and makes none.
    private sealed class CountingPage : IRenderHandle
    {
        private int _asked;

        public int Asked => Volatile.Read(ref _asked);

        public Task RequestRender()
        {
            Interlocked.Increment(ref _asked);
            return Task.CompletedTask;
        }
    }

    private sealed class Gauge(string end) : Component
    {
        public const int Steps = 3;

        private TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _waiting;
        private Task _hook = Task.CompletedTask;

        public int Waiting => Volatile.Read(ref _waiting);

        public int Read { get; private set; }

        /// <summary>Completes once the hook has ended, whichever way.</summary>
        public Task Ended => _hook.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

        internal override bool RedrawnAfterAwaits => false;

        public void Go() => _go.SetResult();

        protected override Task OnMount() => _hook = Reading();

        protected override Component? Render() => null;

        private async Task Reading()
        {
            for (var step = 1; step <= Steps; step++)
            {
                _go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref _waiting, step);
                await _go.Task;
                Read = step;
            }

            switch (end)
            {
                case "threw": throw new InvalidOperationException("The gauge broke.");
                case "called off": throw new OperationCanceledException();
            }
        }
    }
}
