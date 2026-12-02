using System.ComponentModel;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Cqrs;

/// <summary>
/// The invokers the source-generated dispatch table registers, one closed method per message type —
/// <c>(typeof(GetOrder), GeneratedDispatch.Query&lt;GetOrder, OrderRead&gt;)</c> — so the generator writes a
/// method group, not a copy of the body. Public only so generated code can reach it; you do not use it directly.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedDispatch
{
    /// <summary>Runs a query through its handler and every pipeline behavior registered for it.</summary>
    /// <typeparam name="TQuery">The query.</typeparam>
    /// <typeparam name="TResult">What it answers.</typeparam>
    /// <param name="provider">The scope to resolve the handler and the behaviors from.</param>
    /// <param name="request">The query, as the registry holds it.</param>
    /// <param name="cancellationToken">Not read: a handler takes none; kept for the invoker's shape.</param>
    /// <returns>The handler's answer.</returns>
    public static Task Query<TQuery, TResult>(IServiceProvider provider, object request, CancellationToken cancellationToken)
        where TQuery : IQuery<TResult>
    {
        ArgumentNullException.ThrowIfNull(provider);
        var typed = (TQuery)request;
        var handler = provider.GetRequiredService<IQueryHandler<TQuery, TResult>>();
        return Pipeline(provider, typed, () => handler.Handle(typed));
    }

    /// <summary>Runs a command that answers through its handler and every pipeline behavior registered for it.</summary>
    /// <typeparam name="TCommand">The command.</typeparam>
    /// <typeparam name="TResult">What it answers.</typeparam>
    /// <param name="provider">The scope to resolve the handler and the behaviors from.</param>
    /// <param name="request">The command, as the registry holds it.</param>
    /// <param name="cancellationToken">Not read: a handler takes none; kept for the invoker's shape.</param>
    /// <returns>The handler's answer.</returns>
    public static Task Command<TCommand, TResult>(IServiceProvider provider, object request, CancellationToken cancellationToken)
        where TCommand : ICommand<TResult>
    {
        ArgumentNullException.ThrowIfNull(provider);
        var typed = (TCommand)request;
        var handler = provider.GetRequiredService<ICommandHandler<TCommand, TResult>>();
        return Pipeline(provider, typed, () => handler.Handle(typed));
    }

    /// <summary>Runs a command that answers nothing through its handler and every pipeline behavior registered for it.</summary>
    /// <typeparam name="TCommand">The command.</typeparam>
    /// <param name="provider">The scope to resolve the handler and the behaviors from.</param>
    /// <param name="request">The command, as the registry holds it.</param>
    /// <param name="cancellationToken">Not read: a handler takes none; kept for the invoker's shape.</param>
    /// <returns>A task that completes when the handler has.</returns>
    public static Task Command<TCommand>(IServiceProvider provider, object request, CancellationToken cancellationToken)
        where TCommand : ICommand
    {
        ArgumentNullException.ThrowIfNull(provider);
        var typed = (TCommand)request;
        var handler = provider.GetRequiredService<ICommandHandler<TCommand>>();
        return Pipeline<TCommand, Unit>(provider, typed, async () =>
        {
            await handler.Handle(typed).ConfigureAwait(false);
            return default;
        });
    }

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

    // Innermost first: the last registered behavior wraps the handler, the first wraps them all.
    private static Task<TResult> Pipeline<TRequest, TResult>(IServiceProvider provider, TRequest request, RequestHandler<TResult> handle)
    {
        var behaviors = provider.GetServices<IPipelineBehavior<TRequest, TResult>>().ToArray();
        var next = handle;
        for (var i = behaviors.Length - 1; i >= 0; i--)
        {
            var behavior = behaviors[i];
            var prev = next;
            next = () => behavior.Handle(request, prev);
        }

        return next();
    }
}
