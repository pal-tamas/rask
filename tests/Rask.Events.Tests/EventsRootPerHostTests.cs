using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.EventTests;

/// <summary>Two hosts in one process: a publish outside any work, from a host's own hosted service, reaches that host.</summary>
public sealed class EventsRootPerHostTests
{
    public sealed record PingedOutsideWork(int N) : IEvent;

    [Fact]
    public async Task A_publish_outside_any_work_reaches_the_host_whose_start_its_flow_came_from()
    {
        var heard = new ConcurrentQueue<string>();
        using var events = EventTable.Isolate(withTheProcess: true);
        EventRegistry.EventInvoker note = (provider, _, _) =>
        {
            heard.Enqueue(provider.GetRequiredService<HostName>().Name);
            return Task.CompletedTask;
        };
        events.ReplaceEvents(typeof(EventsRootPerHostTests), [(typeof(PingedOutsideWork), note)]);
        await using var first = Host("first");
        await using var second = Host("second");
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationToken = TestContext.Current.CancellationToken;

        var fromFirst = Task.Run(async () =>
        {
            Events.StartHost(first);
            await secondStarted.Task;
            await Events.Publish(new PingedOutsideWork(1), cancellationToken);
        }, cancellationToken);
        await Task.Run(() => Events.StartHost(second), cancellationToken);
        secondStarted.SetResult();
        await fromFirst;

        Assert.Equal(["first"], heard);
    }

    private static ServiceProvider Host(string name) =>
        new ServiceCollection().AddSingleton(new HostName(name)).AddRaskEvents().BuildServiceProvider();

    private sealed record HostName(string Name);
}
