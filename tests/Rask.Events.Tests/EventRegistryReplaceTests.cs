using Microsoft.Extensions.DependencyInjection;

namespace Rask.EventTests;

// Each test registers into a table of its own (EventTable.Isolate), holding what the generated module initializers
// registered, with types that have no generated handler of their own. Everything is asserted through the public
// publish surface.
public sealed class EventRegistryReplaceTests
{
    // A type per test rather than shared ones: the tables are keyed by Type and live for the process, so
    // two tests registering the same type under different group keys would depend on registration order.
    public sealed record Noticed(int N) : IEvent;

    public sealed record OtherGroupKept(int N) : IEvent;

    public sealed record OtherGroupRemoved(int N) : IEvent;

    private static IEvents Publisher() =>
        new ServiceCollection().AddRaskEvents().BuildServiceProvider().GetRequiredService<IEvents>();

    private static EventRegistry.EventInvoker Notes(List<string> log, string label) =>
        (_, _, _) =>
        {
            log.Add(label);
            return Task.CompletedTask;
        };

    [Fact]
    public async Task Replacing_a_group_drops_a_event_it_no_longer_registers()
    {
        // An event with no invoker is a silent no-op, so a stale one is the worse failure: the fan-out
        // keeps running handlers that were deleted.
        using var events = EventTable.Isolate(withTheProcess: true);
        var log = new List<string>();
        var key = new object();
        events.ReplaceEvents(key, [(typeof(Noticed), Notes(log, "noticed"))]);

        await Publisher().Publish(new Noticed(1), TestContext.Current.CancellationToken);

        Assert.Equal(["noticed"], log);

        events.ReplaceEvents(key, []);

        await Publisher().Publish(new Noticed(1), TestContext.Current.CancellationToken);

        Assert.Equal(["noticed"], log); // no second entry: the deleted handler is gone
    }

    [Fact]
    public async Task Replacing_one_group_leaves_another_groups_entries_alone()
    {
        // A hot reload re-runs RefreshAll() for every loaded assembly, so refreshing one contributor must
        // not empty the others' tables.
        using var events = EventTable.Isolate(withTheProcess: true);
        var log = new List<string>();
        var mine = new object();
        var theirs = new object();
        events.ReplaceEvents(theirs, [(typeof(OtherGroupKept), Notes(log, "theirs"))]);
        events.ReplaceEvents(mine, [(typeof(OtherGroupRemoved), Notes(log, "mine"))]);

        events.ReplaceEvents(mine, []);
        await Publisher().Publish(new OtherGroupKept(1), TestContext.Current.CancellationToken);
        await Publisher().Publish(new OtherGroupRemoved(1), TestContext.Current.CancellationToken);

        Assert.Equal(["theirs"], log);
    }

    [Fact]
    public void Replace_rejects_a_null_group_key_or_set()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        Assert.Throws<ArgumentNullException>(() => events.ReplaceEvents(null!, []));

        Assert.Throws<ArgumentNullException>(() => events.ReplaceEvents(new object(), null!));
    }
}
