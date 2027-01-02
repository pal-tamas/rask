using Microsoft.Extensions.DependencyInjection;

namespace Rask.EventTests;

/// <summary>Two hosts in one process, each built with a table of its own: the work of each hears its own handlers.</summary>
public sealed class EventTablePerHostTests
{
    public sealed record HeardInFirst(int N) : IEvent;

    [Fact]
    public async Task An_event_published_in_one_hosts_work_runs_that_hosts_handler_and_is_not_heard_in_the_other()
    {
        var log = new List<string>();
        await using var first = HostHearing(log);
        await using var second = HostHearing(null);

        bool heardInSecond;
        using (Ambient.Enter(first))
        {
            await first.GetRequiredService<IEvents>().Publish(new HeardInFirst(1), TestContext.Current.CancellationToken);
        }

        using (Ambient.Enter(second))
        {
            heardInSecond = EventRegistry.IsHandled(typeof(HeardInFirst));
        }

        Assert.Equal(["first"], log);
        Assert.False(heardInSecond);
        Assert.False(EventTable.Process.IsHandled(typeof(HeardInFirst)));
    }

    // Built in a flow with a table of its own, as a test builds its host: the host keeps that table.
    private static ServiceProvider HostHearing(List<string>? log)
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        if (log is not null)
        {
            EventRegistry.EventInvoker note = (_, _, _) =>
            {
                log.Add("first");
                return Task.CompletedTask;
            };
            events.ReplaceEvents(typeof(EventTablePerHostTests), [(typeof(HeardInFirst), note)]);
        }

        return new ServiceCollection().AddRaskEvents().BuildServiceProvider();
    }
}
