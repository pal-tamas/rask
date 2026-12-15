using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Cqrs;

/// <summary>
/// The invokers the source-generated dispatch table registers, one closed method per event type —
/// <c>(typeof(OrderPlaced), GeneratedDispatch.Publish&lt;OrderPlaced&gt;)</c> — so the generator writes a
/// method group, not a copy of the body. Public only so generated code can reach it; you do not use it directly.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedDispatch
{
    /// <summary>Hands an event to every <see cref="IEventHandler{TEvent}" /> registered for it.</summary>
    /// <typeparam name="TEvent">The event.</typeparam>
    /// <param name="provider">The scope to resolve the handlers from.</param>
    /// <param name="e">The event, as the registry holds it.</param>
    /// <param name="cancellationToken">Cancels the fan-out.</param>
    /// <returns>A task that completes when every handler has.</returns>
    public static Task Publish<TEvent>(IServiceProvider provider, object e, CancellationToken cancellationToken)
        where TEvent : IEvent
    {
        ArgumentNullException.ThrowIfNull(provider);
        return EventDispatch.PublishAll(provider, (TEvent)e, provider.GetServices<IEventHandler<TEvent>>(), cancellationToken);
    }

    /// <summary>Runs ONE durable handler of an event: the outbox stores a row per handler, so a failure retries that handler alone.</summary>
    /// <typeparam name="TEvent">The event.</typeparam>
    /// <typeparam name="THandler">The handler, resolved by its own type.</typeparam>
    /// <param name="provider">The scope to resolve the handler from.</param>
    /// <param name="e">The event, as the outbox row holds it.</param>
    /// <param name="cancellationToken">Not read: a handler takes none; kept for the invoker's shape.</param>
    /// <returns>A task that completes when the handler has.</returns>
    public static Task Durable<TEvent, THandler>(IServiceProvider provider, object e, CancellationToken cancellationToken)
        where TEvent : IEvent
        where THandler : notnull
    {
        ArgumentNullException.ThrowIfNull(provider);
        return ((IDurableHandler<TEvent>)provider.GetRequiredService<THandler>()).Handle((TEvent)e);
    }
}
