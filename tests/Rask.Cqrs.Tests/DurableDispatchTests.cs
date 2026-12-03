using Microsoft.Extensions.DependencyInjection;

namespace Rask.Cqrs.Tests;

// A real durable handler, so the generator's half is under test too: it records the handler beside its event.
public sealed record Audited(int N) : IEvent;

public static class AuditTrail
{
    private static Task On(Audited e) => Task.CompletedTask;
}

// The tables are process-global, so the hand-registered cases each own a group key and types nothing else uses.
public sealed class DurableDispatchTests
{
    public sealed record PublishedEvent(int N) : IEvent;

    public sealed record AlreadyStored(int N) : IEvent;

    public sealed record Dropped(int N) : IEvent;

    public sealed class Receipt;

    public sealed class Charge;

    private static CqrsRegistry.EventInvoker Notes(List<string> log, string label) =>
        (_, _, _) =>
        {
            log.Add(label);
            return Task.CompletedTask;
        };

    private static IDispatcher Dispatcher() =>
        new ServiceCollection().AddRaskCqrs().BuildServiceProvider().GetRequiredService<IDispatcher>();

    [Fact]
    public async Task A_published_event_runs_every_durable_handler_in_memory()
    {
        var log = new List<string>();
        CqrsRegistry.ReplaceDurableHandlers(new object(),
        [
            (typeof(PublishedEvent), typeof(Receipt), Notes(log, "receipt")),
            (typeof(PublishedEvent), typeof(Charge), Notes(log, "charge")),
        ]);

        await Dispatcher().Publish(new PublishedEvent(1), TestContext.Current.CancellationToken);

        Assert.Equal(["receipt", "charge"], log);
    }

    [Fact]
    public async Task An_event_its_save_already_stored_does_not_run_its_durable_handlers_again_when_published()
    {
        var log = new List<string>();
        CqrsRegistry.ReplaceDurableHandlers(new object(), [(typeof(AlreadyStored), typeof(Receipt), Notes(log, "receipt"))]);
        var e = new AlreadyStored(1);
        DurableEvents.MarkStored(e);

        await Dispatcher().Publish(e, TestContext.Current.CancellationToken);

        Assert.Empty(log);
    }

    [Fact]
    public void Replacing_the_durable_group_drops_a_handler_it_no_longer_registers()
    {
        var key = new object();
        CqrsRegistry.ReplaceDurableHandlers(key, [(typeof(Dropped), typeof(Receipt), Notes([], "receipt"))]);
        var name = Assert.Single(CqrsRegistry.DurableHandlersOf(typeof(Dropped)));

        CqrsRegistry.ReplaceDurableHandlers(key, []);

        Assert.Empty(CqrsRegistry.DurableHandlersOf(typeof(Dropped)));
        Assert.Null(CqrsRegistry.FindDurableHandler(name));
    }

    [Fact]
    public void A_generated_durable_handler_is_recorded_beside_its_event()
    {
        var names = CqrsRegistry.DurableHandlersOf(typeof(Audited));

        Assert.Equal($"{CqrsRegistry.NameOf(typeof(AuditTrail))}:{CqrsRegistry.NameOf(typeof(Audited))}", Assert.Single(names));
        Assert.NotNull(CqrsRegistry.FindDurableHandler(names[0]));
        Assert.Equal(typeof(Audited), CqrsRegistry.FindDurableEvent(CqrsRegistry.NameOf(typeof(Audited))));
    }
}
