using Microsoft.Extensions.DependencyInjection;

namespace Rask.EventTests;

// A real durable handler, so the generator's half is under test too: it records the handler beside its event.
public sealed record Audited(int N) : IEvent;

public sealed class AuditTrail : IDurableHandler<Audited>
{
    public Task Handle(Audited e) => Task.CompletedTask;
}

// The tables are process-global, so the hand-registered cases each own a group key and types nothing else uses.
public sealed class DurableDispatchTests
{
    public sealed record NoStoreEvent(int N) : IEvent;

    public sealed record StoredEvent(int N) : IEvent;

    public sealed record AlreadyStored(int N) : IEvent;

    public sealed record Dropped(int N) : IEvent;

    public sealed class Receipt;

    public sealed class Charge;

    private sealed class RecordingStore : IDurableEventStore
    {
        public List<(IEvent Event, IReadOnlyList<string> Handlers)> Stored { get; } = [];

        public Task Store(IEvent e, IReadOnlyList<string> handlers, CancellationToken cancellationToken)
        {
            Stored.Add((e, handlers));
            return Task.CompletedTask;
        }
    }

    private static EventRegistry.EventInvoker Notes(List<string> log, string label) =>
        (_, _, _) =>
        {
            log.Add(label);
            return Task.CompletedTask;
        };

    private static IEvents Publisher(IDurableEventStore? store = null)
    {
        var services = new ServiceCollection().AddRaskEvents();
        if (store is not null)
        {
            services.AddSingleton(store);
        }

        return services.BuildServiceProvider().GetRequiredService<IEvents>();
    }

    [Fact]
    public async Task Without_a_store_a_durable_handler_runs_in_memory_when_its_event_is_published()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        var log = new List<string>();
        events.ReplaceDurableHandlers(new object(), [(typeof(NoStoreEvent), typeof(Receipt), Notes(log, "receipt"))]);

        await Publisher().Publish(new NoStoreEvent(1), TestContext.Current.CancellationToken);

        Assert.Equal(["receipt"], log);
    }

    [Fact]
    public async Task With_a_store_publishing_hands_it_every_durable_handler_and_runs_none_here()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        var log = new List<string>();
        var store = new RecordingStore();
        events.ReplaceDurableHandlers(new object(),
        [
            (typeof(StoredEvent), typeof(Receipt), Notes(log, "receipt")),
            (typeof(StoredEvent), typeof(Charge), Notes(log, "charge")),
        ]);

        await Publisher(store).Publish(new StoredEvent(1), TestContext.Current.CancellationToken);

        Assert.Empty(log);
        Assert.Equal(2, Assert.Single(store.Stored).Handlers.Count);
    }

    [Fact]
    public async Task An_event_its_save_already_stored_is_not_stored_again_when_published_after_the_commit()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        var store = new RecordingStore();
        events.ReplaceDurableHandlers(new object(), [(typeof(AlreadyStored), typeof(Receipt), Notes([], "receipt"))]);
        var e = new AlreadyStored(1);
        DurableEvents.MarkStored(e);

        await Publisher(store).Publish(e, TestContext.Current.CancellationToken);

        Assert.Empty(store.Stored);
    }

    [Fact]
    public void Replacing_the_durable_group_drops_a_handler_it_no_longer_registers()
    {
        using var events = EventTable.Isolate(withTheProcess: true);
        var key = new object();
        events.ReplaceDurableHandlers(key, [(typeof(Dropped), typeof(Receipt), Notes([], "receipt"))]);
        var name = Assert.Single(EventRegistry.DurableHandlersOf(typeof(Dropped)));

        events.ReplaceDurableHandlers(key, []);

        Assert.Empty(EventRegistry.DurableHandlersOf(typeof(Dropped)));
        Assert.Null(EventRegistry.FindDurableHandler(name));
    }

    [Fact]
    public void A_generated_durable_handler_is_recorded_beside_its_event()
    {
        var names = EventRegistry.DurableHandlersOf(typeof(Audited));

        Assert.Equal($"{EventRegistry.NameOf(typeof(AuditTrail))}:{EventRegistry.NameOf(typeof(Audited))}", Assert.Single(names));
        Assert.NotNull(EventRegistry.FindDurableHandler(names[0]));
        Assert.Equal(typeof(Audited), EventRegistry.FindDurableEvent(EventRegistry.NameOf(typeof(Audited))));
    }
}
