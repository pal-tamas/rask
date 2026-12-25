using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;

namespace Rask.Core.Tests.Diagnostics;

/// <summary>Two hosts in one process, each logging its own: a diagnostic goes to the host whose work reports it.</summary>
public sealed class DiagnosticsPerHostTests
{
    [Fact]
    public void A_diagnostic_reported_in_one_hosts_work_reaches_that_hosts_sink_alone()
    {
        var firstHeard = new ConcurrentQueue<RaskDiagnosticEvent>();
        var secondHeard = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var first = new ServiceCollection().AddSingleton<HostDiagnostics>().BuildServiceProvider();
        using var second = new ServiceCollection().AddSingleton<HostDiagnostics>().BuildServiceProvider();
        RaskDiagnostics.UseForHost(first, firstHeard.Enqueue);
        RaskDiagnostics.UseForHost(second, secondHeard.Enqueue);

        using (Ambient.Enter(first))
        {
            RaskDiagnostics.Report(RaskLogLevel.Warning, "Rask.Test", "first's");
        }

        Assert.Equal(["first's"], firstHeard.Select(e => e.Message));
        Assert.Empty(secondHeard);
    }

    [Fact]
    public async Task A_flows_capture_hears_its_own_flow_and_not_another()
    {
        var mine = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(mine.Enqueue);

        Task elsewhere;
        using (ExecutionContext.SuppressFlow())
        {
            elsewhere = Task.Run(
                static () => RaskDiagnostics.Report(RaskLogLevel.Information, "Rask.Test", "another flow's"),
                TestContext.Current.CancellationToken);
        }
        await elsewhere;
        RaskDiagnostics.Report(RaskLogLevel.Information, "Rask.Test", "mine");

        Assert.Equal(["mine"], mine.Select(e => e.Message));
    }
}
