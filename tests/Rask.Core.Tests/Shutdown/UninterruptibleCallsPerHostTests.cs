using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Shutdown;

namespace Rask.Core.Tests.Shutdown;

/// <summary>Two hosts in one process: a marked call counts in the host whose work makes it, never in the other.</summary>
public sealed class UninterruptibleCallsPerHostTests
{
    [Fact]
    public void A_call_made_in_one_hosts_work_counts_in_that_host_alone()
    {
        var first = new UninterruptibleCalls(TimeProvider.System);
        var second = new UninterruptibleCalls(TimeProvider.System);
        using var firstHost = new ServiceCollection().AddSingleton(first).BuildServiceProvider();
        using var secondHost = new ServiceCollection().AddSingleton(second).BuildServiceProvider();

        int inFirst, inSecond;
        using (Ambient.Enter(firstHost))
        using (UninterruptibleCalls.Begin("Printer.Reset"))
        {
            inFirst = first.Count;
            inSecond = second.Count;
        }

        Assert.Equal((1, 0, 0), (inFirst, inSecond, first.Count));
    }

    [Fact]
    public void A_call_made_outside_any_work_counts_in_the_process()
    {
        const string method = nameof(A_call_made_outside_any_work_counts_in_the_process);

        using var call = UninterruptibleCalls.Begin(method);

        Assert.Contains(UninterruptibleCalls.Process.Snapshot(), c => string.Equals(c.Method, method, StringComparison.Ordinal));
    }
}
