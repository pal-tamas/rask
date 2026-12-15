using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Demos;

using static Rask.Markup;

public sealed partial class CancellationProbeTests : ComponentTest
{
    [Fact]
    public async Task OnMountAsync_logs_cancelled_on_unmount_through_the_Register_callback()
    {
        var log = new LifecycleLog();
        var mounted = true;
        var page = Rendered.Render(
            () => mounted ? CancellationProbe.InstanceId(1).Log(log.Add) : null,
            TestServices.Default());
        // Wait until the probe is in the "running" state (its post-StateHasChanged render).
        await WaitFor.True(() => page.Render().Contains("running"));

        mounted = false;
        page.Render();

        await WaitFor.True(() => log.Contains("cancelled"));
        Assert.Contains(log.Snapshot(), e => e.Contains("#1 cancelled"));
    }

    [Fact]
    public async Task OnMountAsync_observed_twice_logs_cancelled_once_via_Interlocked()
    {
        var log = new LifecycleLog();
        var mounted = true;
        var page = Rendered.Render(
            () => mounted ? CancellationProbe.InstanceId(9).Log(log.Add) : null,
            TestServices.Default());
        await WaitFor.True(() => page.Render().Contains("running"));

        mounted = false;
        page.Render();
        await WaitFor.True(() => log.Contains("cancelled"));

        // Even if both the Register callback and the polling loop observe cancellation,
        // Interlocked.Exchange guards a single "cancelled" log entry.
        var cancelledEntries = log.Snapshot().Count(e => e.Contains("#9 cancelled"));
        Assert.Equal(1, cancelledEntries);
    }
}
