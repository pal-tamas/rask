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
        using var events = Noted(heard);
        await using var first = Host("first");
        await using var second = Host("second");
        var secondStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationToken = TestContext.Current.CancellationToken;

        var fromFirst = Task.Run(async () =>
        {
            Events.StartHost(first.GetRequiredService<EventsRoot>());
            await secondStarted.Task;
            await Events.Publish(new PingedOutsideWork(1), cancellationToken);
        }, cancellationToken);
        await Task.Run(() => Events.StartHost(second.GetRequiredService<EventsRoot>()), cancellationToken);
        secondStarted.SetResult();
        await fromFirst;

        Assert.Equal(["first"], heard);
    }

    [Fact]
    public async Task A_publish_goes_to_the_container_the_flow_asked_for_its_events_whichever_came_last()
    {
        var heard = new ConcurrentQueue<string>();
        using var events = Noted(heard);
        await using var mine = Host("mine");
        _ = mine.GetRequiredService<IEvents>();
        await using var another = Host("another");
        await ElsewhereAsync(another);

        await Events.Publish(new PingedOutsideWork(1), TestContext.Current.CancellationToken);

        Assert.Equal(["mine"], heard);
    }

    [Fact]
    public async Task A_container_disposed_elsewhere_takes_nothing_with_it()
    {
        var heard = new ConcurrentQueue<string>();
        using var events = Noted(heard);
        await using var mine = Host("mine");
        _ = mine.GetRequiredService<IEvents>();
        var another = Host("another");
        await ElsewhereAsync(another);
        await another.DisposeAsync();

        await Events.Publish(new PingedOutsideWork(1), TestContext.Current.CancellationToken);

        Assert.Equal(["mine"], heard);
    }

    [Fact]
    public async Task Among_several_a_flow_that_belongs_to_none_is_told_so_and_nobody_hears_it()
    {
        var heard = new ConcurrentQueue<string>();
        using var events = Noted(heard);
        await using var first = Host("first");
        await using var second = Host("second");
        await ElsewhereAsync(first);
        await ElsewhereAsync(second);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Events.Publish(new PingedOutsideWork(1), TestContext.Current.CancellationToken));

        Assert.Contains("several apps run in this process", refused.Message, StringComparison.Ordinal);
        Assert.Empty(heard);
    }

    [Fact]
    public async Task What_a_disposed_host_left_running_publishes_into_no_other()
    {
        var heard = new ConcurrentQueue<string>();
        using var events = Noted(heard);
        await using var other = Host("other");
        await ElsewhereAsync(other);
        var host = Host("host");
        Events.StartHost(host.GetRequiredService<EventsRoot>());
        await host.DisposeAsync();

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Events.Publish(new PingedOutsideWork(1), TestContext.Current.CancellationToken));

        Assert.Contains("was disposed", refused.Message, StringComparison.Ordinal);
        Assert.Empty(heard);
    }

    private static IDisposable Noted(ConcurrentQueue<string> heard)
    {
        var events = EventTable.Isolate(withTheProcess: true);
        EventRegistry.EventInvoker note = (provider, _, _) =>
        {
            heard.Enqueue(provider.GetRequiredService<HostName>().Name);
            return Task.CompletedTask;
        };
        events.ReplaceEvents(typeof(EventsRootPerHostTests), [(typeof(PingedOutsideWork), note)]);
        return events;
    }

    // Another test's flow, beside this one: it asks its container for the events.
    private static Task ElsewhereAsync(ServiceProvider container) =>
        Task.Run(() => container.GetRequiredService<IEvents>(), TestContext.Current.CancellationToken);

    private static ServiceProvider Host(string name) =>
        new ServiceCollection().AddSingleton(new HostName(name)).AddRaskEvents().BuildServiceProvider();

    private sealed record HostName(string Name);
}
