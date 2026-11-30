using System.Runtime.CompilerServices;
using System.Threading.Channels;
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

    private EventFeed? _feed;
    private CqrsExecutionOptions? _subscriptions;
    private IRemoteSubscriptions? _remote;
    private bool _remoteResolved;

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

        // Use the runtime type so a base-typed reference still reaches the right handlers and subscribers.
        var type = e.GetType();

        // Subscribers first: the event has happened, and a screen should not wait on a slow handler to show it. On a
        // client whose events travel to the server, this tab's subscriptions are open ON the server, and hear
        // this one when the server does — delivering it here too would show it twice.
        if (!TravelsToServer(type) && Feed is { } feed)
        {
            feed.Publish(e);
        }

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

        // An event with no handlers has no generated invoker, and reaches only its subscribers.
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

    public IAsyncEnumerable<TEvent> Subscribe<TEvent>(CancellationToken cancellationToken = default)
        where TEvent : IEvent =>
        Subscribed<TEvent>(subscription: null, cancellationToken);

    public IAsyncEnumerable<TEvent> Subscribe<TEvent>(
        ISubscription<TEvent> subscription,
        CancellationToken cancellationToken = default)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return Subscribed<TEvent>(subscription, cancellationToken);
    }

    // An iterator, not a cast over Watch: [EnumeratorCancellation] is what carries a token handed to
    // GetAsyncEnumerator into the watch, and a plain wrapper would drop it — leaving a subscription nobody can end.
    private async IAsyncEnumerable<TEvent> Subscribed<TEvent>(
        ISubscription<TEvent>? subscription,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        await foreach (var e in
                       Watch(typeof(TEvent), subscription, connected: null, cancellationToken)
                           .ConfigureAwait(false))
        {
            yield return (TEvent)e;
        }
    }

    /// <summary>
    ///     The events <paramref name="subscription" /> asked for — or every one of
    ///     <paramref name="eventType" /> when it is null — from the server when this is a client of one, else from
    ///     this container's feed. The watch policy admits it first, and it starts with the most recent one published.
    ///     <paramref name="connected" /> runs once the subscription is open.
    /// </summary>
    internal async IAsyncEnumerable<IEvent> Watch(
        Type eventType,
        object? subscription,
        Action? connected,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var registration = subscription is null ? null : Registration(subscription.GetType());
        var type = registration?.EventType ?? eventType;

        if (Remote is { } remote && ContractFor(subscription, type) is { } contract)
        {
            // The server admits or refuses it, with the signed-in user's policy; the browser's opinion is worth nothing.
            await foreach (var e in remote.Subscribe(contract, subscription, connected, cancellationToken)
                               .ConfigureAwait(false))
            {
                yield return e;
            }

            yield break;
        }

        if (subscription is not null && registration is not null
            && !await registration.CanWatch(provider, subscription, cancellationToken).ConfigureAwait(false))
        {
            var name = subscription.GetType().Name;
            throw new UnauthorizedAccessException(
                $"Not allowed to open {name}. An IWatchPolicy<{name}> decides who may; with none registered, nobody may.");
        }

        var feed = Feed ?? throw new InvalidOperationException("Subscribing needs AddRaskCqrs() at startup.");
        var channel = Channel.CreateBounded<IEvent>(new BoundedChannelOptions(Subscriptions.SubscriptionBuffer)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        });

        var matches = subscription is null || registration is null
            ? null
            : new Func<IEvent, bool>(e => registration.Matches(subscription, e));

        using var listening = feed.Listen(type, matches, e => channel.Writer.TryWrite(e));

        // The replay first, then "connected": whoever renders on connected already holds the latest value, so a
        // page's first paint shows it rather than an empty live state.
        while (channel.Reader.TryRead(out var replayed))
        {
            yield return replayed;
        }

        connected?.Invoke();

        await foreach (var e in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            yield return e;
        }
    }

    // What this subscription crosses the wire as: its own contract when it is a record, else the event's.
    private static RemoteContract? ContractFor(object? subscription, Type eventType) =>
        subscription is null
            ? EventWire.ContractFor(eventType)
            : EventWire.SubscriptionContractFor(subscription.GetType());

    private static SubscriptionRegistration Registration(Type subscriptionType) =>
        CqrsRegistry.FindSubscription(subscriptionType)
        ?? throw new InvalidOperationException(
            $"{subscriptionType.Name} is not registered as a subscription. The Rask.Cqrs generator records every "
            + "ISubscription<T> in the assembly that declares it — check that assembly references Rask.Cqrs.");

    private EventFeed? Feed => _feed ??= provider.GetService<EventFeed>();

    /// <summary>The subscription knobs from <c>Rask:Cqrs</c>, or their defaults outside a configured container.</summary>
    internal CqrsExecutionOptions Subscriptions =>
        _subscriptions ??= provider.GetService<CqrsExecutionOptions>() ?? CqrsExecutionOptions.Default;

    private IRemoteSubscriptions? Remote
    {
        get
        {
            if (!_remoteResolved)
            {
                _remote = provider.GetService<IRemoteSubscriptions>();
                _remoteResolved = true;
            }

            return _remote;
        }
    }

    private bool TravelsToServer(Type type) => Remote is not null && EventWire.ContractFor(type) is not null;
}
