using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics;
using Rask.Server.DataMode;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.DataMode;

/// <summary>A data call the host's stop ends: what the app is told of it, and what the page is.</summary>
[Collection(RaskDiagnosticsSinkCollection.Name)]
public sealed class DataChannelShutdownTests
{
    public static TheoryData<LiveTransportKind> Transports() => LiveTestConnection.Transports();

    [Theory]
    [MemberData(nameof(Transports))]
    public async Task A_read_still_running_when_the_drain_runs_out_is_cancelled_and_reported_as_no_fault(LiveTransportKind transport)
    {
        var probe = new DataProbe();
        using var host = DataTestConnection.Host(probe);
        await using var page = await DataTestConnection.ReadyAsync(host, transport);
        var session = host.Services.GetRequiredService<DataChannel>().Find(page.Session!, new ClaimsPrincipal(new ClaimsIdentity()))!;
        await page.SendAsync(new { type = "query", id = 1, op = "Held" });
        await probe.Started.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);

        var captured = new ConcurrentQueue<RaskDiagnosticEvent>();
        var previous = RaskDiagnostics.Sink;
        RaskDiagnostics.Sink = captured.Enqueue;
        try
        {
            // The read waits for a release that never comes: the drain settles on it until its budget runs out.
            await host.StopAsync().WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
            await probe.Cancelled.Task.WaitAsync(LiveFrames.HangCeiling, TestContext.Current.CancellationToken);
            await WaitFor.True(() => session.RunningCount == 0, "the read to end");
        }
        finally
        {
            RaskDiagnostics.Sink = previous;
        }

        // Stopped by the host, the call faulted nothing of the app's: no error, no reference to look up.
        Assert.DoesNotContain(captured, static e => e.Level == RaskLogLevel.Error);
    }
}
