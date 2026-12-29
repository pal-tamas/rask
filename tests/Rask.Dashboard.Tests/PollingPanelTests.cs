using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Dashboard.Pages;

#pragma warning disable RASK014 // a test-defined component has no generated factory

namespace Rask.Dashboard.Tests;

/// <summary>
///     A panel that reads again on its timer is drawn when what it read changed, and only then: a reading of several awaits
///     was drawn after each of them, at every poll of an idle system.
/// </summary>
public sealed class PollingPanelTests
{
    [Fact]
    public async Task A_panel_is_drawn_for_its_first_reading_and_for_a_changed_one_and_not_for_an_unchanged_one()
    {
        var page = new CountingPage();
        var panel = new Gauge { RenderHandle = page };
        await using var services = new ServiceCollection().BuildServiceProvider();
        panel.RenderAsLiveRoot(services);

        await panel.Read(3);
        var idle = page.Asked;
        await panel.Read(6);
        var stillIdle = page.Asked;
        panel.Level = 2;
        await panel.Read(3);
        var changed = page.Asked;
        await panel.Read(3);

        Assert.True(idle > 0, "the first reading asked for no render");
        Assert.Equal(idle, stillIdle);
        Assert.Equal(idle + 1, changed);
        Assert.Equal(changed, page.Asked);
        ComponentLifecycle.DisposeComponentTree(panel);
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

    // Reads its level in two awaits, every few milliseconds.
    private sealed class Gauge : PollingPanel
    {
        private int _begun;

        public volatile int Level = 1;

        protected override OpsOptions Options { get; } = new() { RefreshInterval = TimeSpan.FromMilliseconds(5) };

        /// <summary>Completes once so many more readings have begun: all but the last are over by then, and drawn if they were to be.</summary>
        public async Task Read(int more)
        {
            var last = Volatile.Read(ref _begun) + more;
            while (Volatile.Read(ref _begun) < last)
            {
                await Task.Delay(1, TestContext.Current.CancellationToken);
            }
        }

        protected override async Task<object?> Load(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _begun);
            await Task.Yield();
            var level = Level;
            await Task.Yield();
            return level;
        }

        protected override Component? Render() => null;
    }
}
