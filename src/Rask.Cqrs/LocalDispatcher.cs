using Microsoft.Extensions.DependencyInjection;

namespace Rask.Cqrs;

/// <summary>
/// The default <see cref="IDispatcher"/>. Looks each request's concrete type up in
/// <see cref="CqrsRegistry"/> and invokes the source-generated, closed-generic pipeline — no
/// reflection. Registered transient so it captures whatever <see cref="IServiceProvider"/> constructs
/// it: the per-session scope on the Rask Server host, or the single root scope on WASM.
/// </summary>
internal sealed class LocalDispatcher : IDispatcher
{
    private readonly IServiceProvider provider;

    public LocalDispatcher(IServiceProvider provider)
    {
        this.provider = provider;

        // Resolving the singleton is what gives Dispatcher the ROOT provider: asking for it here, rather than from
        // a hosted service, is what makes Dispatcher.Publish work in a browser app and in a test that starts no host.
        provider.GetService<DispatcherRoot>();
    }

    // A handler takes no token — it reads Current.Cancellation. So the token a caller hands to a dispatch
    // is only real if the dispatch OPENS it as the work in progress's: the job processor's grace deadline,
    // an endpoint's RequestAborted. Without this the parameter compiles, travels one frame, and is dropped
    // where the handler looks for it — a shutdown that cancels nothing, with nothing to see at the call site.
    // `Or` keeps an outer scope when the caller passed no token of its own — and the invoker is handed that SAME
    // token: in a browser app it is the transport, which sends the request over HTTP with it, so the caller's empty
    // one left the request running after the component that sent it was gone.
    public async Task<TResult> Query<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var invoker = CqrsRegistry.GetRequestInvoker(query.GetType());

        var token = Ambient.Or(cancellationToken);
        using var cancellation = Ambient.Enter(token);
        return await OffThread.Invoke<TResult>(invoker, provider, query, token).ConfigureAwait(false);
    }

    public async Task Send(ICommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoker = CqrsRegistry.GetRequestInvoker(command.GetType());

        var token = Ambient.Or(cancellationToken);
        using var cancellation = Ambient.Enter(token);
        await OffThread.Invoke(invoker, provider, command, token).ConfigureAwait(false); // Task<Unit> is a Task
    }

    public async Task<TResult> Send<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invoker = CqrsRegistry.GetRequestInvoker(command.GetType());

        var token = Ambient.Or(cancellationToken);
        using var cancellation = Ambient.Enter(token);
        return await OffThread.Invoke<TResult>(invoker, provider, command, token).ConfigureAwait(false);
    }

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
        var durable = CqrsRegistry.DurableHandlersOf(type);
        // A test's Events.Deliver() runs them here and now, whatever the outbox stored.
        var stored = durable.Count > 0 && DurableEvents.Take(e);
        var runDurableHere = durable.Count > 0 &&
                             (Events.Inline.Value || (!stored && !await Stored(e, durable, cancellationToken).ConfigureAwait(false)));

        // An event with no handlers has no generated invoker, and reaches only the open pages that hear it.
        if (CqrsRegistry.GetEventInvoker(type) is { } invoker)
        {
            await invoker(provider, e, token).ConfigureAwait(false);
        }

        foreach (var immediate in CqrsRegistry.ImmediateHandlersOf(type))
        {
            await immediate(provider, e, token).ConfigureAwait(false);
        }

        if (runDurableHere)
        {
            foreach (var handler in durable)
            {
                await CqrsRegistry.FindDurableHandler(handler)!(provider, e, token).ConfigureAwait(false);
            }
        }
    }

    // Hands the event's durable handlers to the store (the outbox), false when there is none: a browser app, or
    // Rask.Cqrs on its own, has nowhere durable to put them, so they run here like any other handler.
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
