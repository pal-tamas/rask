using Rask.Core;
using Rask.Core.Shutdown;

namespace Rask.Server.Tests.WebSockets;

/// <summary>
///     The interceptor the build writes around a call to an <c>[Uninterruptible]</c> method, compiled into this very
///     assembly: the call counts as running in the process's calls until the method has returned — or its task has
///     ended — and a call to an unmarked method never counts. The names are this class's own, so the process's calls
///     other tests' hosts might wait on hold them for the moment a call here runs and no longer.
/// </summary>
public sealed class UninterruptibleInterceptionTests
{
    [Fact]
    public async Task A_call_to_a_marked_method_in_a_lambda_counts_until_its_task_ends()
    {
        var printer = new InterceptedPrinter();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Func<Task> click = () => printer.Restart(gate.Task);

        var restarting = click();
        var whileRunning = Named("InterceptedPrinter.Restart");
        gate.SetResult();
        await restarting;

        Assert.Equal(1, whileRunning);
        Assert.Equal(0, Named("InterceptedPrinter.Restart"));
        Assert.Equal(1, printer.Restarts);
    }

    [Fact]
    public void A_call_to_a_marked_method_that_returns_nothing_counts_while_it_runs()
    {
        var printer = new InterceptedPrinter();
        var whileRunning = -1;

        printer.Close(() => whileRunning = Named("InterceptedPrinter.Close"));

        Assert.Equal(1, whileRunning);
        Assert.Equal(0, Named("InterceptedPrinter.Close"));
    }

    [Fact]
    public async Task A_call_to_an_unmarked_method_never_counts()
    {
        var printer = new InterceptedPrinter();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var peeking = printer.Peek(gate.Task);
        var whileRunning = Named("InterceptedPrinter.Peek");
        gate.SetResult();
        await peeking;

        Assert.Equal(0, whileRunning);
    }

    private static int Named(string method) =>
        UninterruptibleCalls.Process.Snapshot().Count(call => string.Equals(call.Method, method, StringComparison.Ordinal));
}

/// <summary>A printer whose restart and close are marked, and whose peek is not.</summary>
internal sealed class InterceptedPrinter
{
    public int Restarts { get; private set; }

    public int Peeks { get; private set; }

    [Uninterruptible]
    public async Task Restart(Task gate)
    {
        await gate;
        Restarts++;
    }

    [Uninterruptible]
    public void Close(Action during)
    {
        during();
        Restarts = 0;
    }

    public async Task Peek(Task gate)
    {
        await gate;
        Peeks++;
    }
}
