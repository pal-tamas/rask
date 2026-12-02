using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Core.Diagnostics;
using Rask.Core.Shutdown;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.WebSockets;

/// <summary>
///     An <c>[Uninterruptible]</c> call holds the host's stop: nothing is let go — not its session, not the host — until
///     it has ended, within the host's own shutdown budget. Each test hands its host calls of its own, so the process's,
///     which every interceptor counts in, is never waited on here.
/// </summary>
[Collection(RaskDiagnosticsSinkCollection.Name)]
public sealed class UninterruptibleShutdownTests
{
    [Fact]
    public async Task A_marked_call_in_flight_holds_the_stop_until_it_ends()
    {
        var calls = new UninterruptibleCalls(TimeProvider.System);
        using var host = RaskTestHost.Create<TestApp>(configureServices: s => s.AddSingleton(calls));
        using var call = calls.Enter("PumpWork.Reset");

        var stop = host.StopAsync();
        await Task.Delay(300, TestContext.Current.CancellationToken);
        var heldWhileRunning = !stop.IsCompleted;
        call.Dispose();
        await stop.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(heldWhileRunning, "the stop returned while an uninterruptible call still ran");
    }

    [Fact]
    public async Task A_stop_with_no_marked_call_running_is_not_held()
    {
        var calls = new UninterruptibleCalls(TimeProvider.System);
        using var host = RaskTestHost.Create<TestApp>(configureServices: s => s.AddSingleton(calls));
        calls.Enter("PumpWork.Peek").Dispose();

        var started = Environment.TickCount64;
        await host.StopAsync();

        Assert.True(Environment.TickCount64 - started < 5_000, "an ended call must not hold the stop");
    }

    [Fact]
    public async Task The_stop_gives_up_on_a_marked_call_once_the_shutdown_budget_is_spent()
    {
        var calls = new UninterruptibleCalls(TimeProvider.System);
        using var host = RaskTestHost.Create<TestApp>(configureServices: s =>
        {
            s.AddSingleton(calls);
            s.Configure<HostOptions>(o => o.ShutdownTimeout = TimeSpan.FromMilliseconds(500));
        });
        using var call = calls.Enter("PumpWork.Reset");

        var started = Environment.TickCount64;
        var stopping = host.StopAsync();
        await Task.WhenAny(stopping, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

        // Ended — however the host reports a budget it spent — long before the call would have.
        Assert.True(stopping.IsCompleted, "a call that never ends must cost the budget, not the shutdown");
        Assert.True(Environment.TickCount64 - started < 5_000, "the stop outlived the host's 500ms budget by seconds");
        Assert.Equal(1, calls.Count);
    }

    [Fact]
    public async Task A_click_running_a_marked_call_keeps_its_session_past_the_drain_budget()
    {
        var calls = new UninterruptibleCalls(TimeProvider.System);
        UninterruptibleGateApp.Calls = calls;
        UninterruptibleGateApp.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        UninterruptibleGateApp.Parked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var host = RaskTestHost.Create<UninterruptibleGateApp>(
            configureServices: s => s.AddSingleton(calls),
            configureServer: o => o.ShutdownDrainTimeout = TimeSpan.FromMilliseconds(200));
        var html = await host.Http.GetStringAsync("/start", TestContext.Current.CancellationToken);
        var sessionId = MarkupAssert.SessionId(html);
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        await ws.SendJsonAsync(new { id = MarkupAssert.FirstHandlerId(html) }, ct: TestContext.Current.CancellationToken);
        await UninterruptibleGateApp.Parked.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
        var session = host.Store.Get(sessionId)!;

        var stop = host.StopAsync();
        await Task.Delay(800, TestContext.Current.CancellationToken);
        var keptPastTheDrain = !stop.IsCompleted && !session.IsDisposed;
        UninterruptibleGateApp.Gate.SetResult();
        await stop.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.True(keptPastTheDrain, "the session was let go while its uninterruptible call still ran");
        Assert.Equal(0, session.PendingHandlers);
        Assert.Equal(0, calls.Count);
    }

    [Fact]
    public async Task A_stopping_host_says_which_marked_calls_it_waits_for_in_the_line_rask_deploy_reads()
    {
        var calls = new UninterruptibleCalls(TimeProvider.System);
        var wait = new UninterruptibleCallsWait(calls) { ReportEvery = TimeSpan.FromMilliseconds(50) };
        using var call = calls.Enter("PumpWork.Reset");
        var captured = new ConcurrentQueue<RaskDiagnosticEvent>();
        var previous = RaskDiagnostics.Sink;
        RaskDiagnostics.Sink = captured.Enqueue;

        try
        {
            var waiting = wait.Saying(TestContext.Current.CancellationToken);
            await Task.Delay(120, TestContext.Current.CancellationToken);
            call.Dispose();
            await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
        finally
        {
            RaskDiagnostics.Sink = previous;
        }

        var said = captured.Where(static e => string.Equals(e.Category, "Rask.Shutdown", StringComparison.Ordinal)).Select(static e => e.Message).ToList();
        Assert.NotEmpty(said);
        Assert.All(said, static line => Assert.StartsWith("Stopping: waiting for 1 uninterruptible call(s) to finish: PumpWork.Reset (", line, StringComparison.Ordinal));
    }
}
