using Microsoft.Extensions.DependencyInjection;

namespace Rask;

/// <summary>
/// The default <see cref="IEvents"/>. Looks each event's concrete type up in
/// <see cref="EventRegistry"/> and invokes the source-generated, closed-generic fan-out — no
/// reflection. Registered transient so it captures whatever <see cref="IServiceProvider"/> constructs
/// it: the per-session scope on the Rask Server host, or the single root scope on WASM.
/// </summary>
internal sealed class LocalEvents : IEvents
{
    private readonly IServiceProvider provider;

    public LocalEvents(IServiceProvider provider)
    {
        this.provider = provider;

        // Resolving the singleton is what gives Events the ROOT provider: asking for it here, rather than from
        // a hosted service, is what makes Events.Publish work in a browser app and in a test that starts no host.
        // Outside any work the flow that asked for it is this container's from here on.
        if (provider.GetService<EventsRoot>() is { } root && Ambient.Services is null)
        {
            Events.Meet(root);
        }
    }

    // A handler takes no token — it reads Current.Cancellation. So the token a caller hands to a publish
    // is only real if the publish OPENS it as the work in progress's: the job processor's grace deadline,
    // an endpoint's RequestAborted. Without this the parameter compiles, travels one frame, and is dropped
    // where the handler looks for it — a shutdown that cancels nothing, with nothing to see at the call site.
    // `Or` keeps an outer scope when the caller passed no token of its own.
    public async Task Publish<TEvent>(TEvent e, CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(e);

        // A test's Events.Fake() takes it before anything hears it — and before the durable mark below is taken, so its
        // Run() publishes it as it would have been published now.
        if (Events.Recorded(e, provider))
        {
            return;
        }

        // Use the runtime type so a base-typed reference still reaches the right handlers.
        var type = e.GetType();

        // The components of this process's open pages that handle it, each in its own session and after this
        // event's own work: queued, never awaited here — a page's handler that publishes holds the very session one
        // of them runs in.
        LiveEvents.Publish(e);

        var token = Ambient.Or(cancellationToken);
        using var cancellation = Ambient.Enter(token);

        // Durable first, so an in-memory handler that throws cannot cost the ones that must not be lost. Stored with
        // the caller's own token, not the scope's: a page closing must not drop what was promised to run later.
        var durable = EventRegistry.DurableHandlersOf(type);
        // A test's Events.Deliver() runs them here and now, whatever the outbox stored.
        var stored = durable.Count > 0 && DurableEvents.Take(e);
        var runDurableHere = durable.Count > 0 &&
                             (Events.Inline.Value || (!stored && !await Stored(e, durable, cancellationToken).ConfigureAwait(false)));

        // An event with no handlers has no generated invoker, and reaches only the open pages that hear it.
        if (EventRegistry.GetEventInvoker(type) is { } invoker)
        {
            await invoker(provider, e, token).ConfigureAwait(false);
        }

        foreach (var immediate in EventRegistry.ImmediateHandlersOf(type))
        {
            await immediate(provider, e, token).ConfigureAwait(false);
        }

        if (runDurableHere)
        {
            foreach (var handler in durable)
            {
                await EventRegistry.FindDurableHandler(handler)!(provider, e, token).ConfigureAwait(false);
            }
        }
    }

    // Hands the event's durable handlers to the store (the outbox), false when there is none: a browser app, or
    // Rask without Rask.Outbox, has nowhere durable to put them, so they run here like any other handler.
    private async Task<bool> Stored(IEvent e, IReadOnlyList<string> durable, CancellationToken cancellationToken)
    {
        if (provider.GetService<IDurableEventStore>() is not { } store)
        {
            return false;
        }

        await store.Store(e, durable, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
