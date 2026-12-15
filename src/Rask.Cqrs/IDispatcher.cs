namespace Rask.Cqrs;

/// <summary>
/// Publishes events to every handler. Inject it and call <see cref="Publish{TEvent}"/>, or call the static
/// <see cref="Dispatcher.Publish{TEvent}"/> with nothing injected. Backed by a source-generated, reflection-free
/// dispatch map.
/// </summary>
/// <remarks>
/// A read is a <c>Query(() => …)</c> at the call site or a read face, and a write is the aggregate's entry or a
/// <c>Command(() => …)</c>; nothing here dispatches either.
/// </remarks>
public interface IDispatcher
{
    /// <summary>
    /// Publishes an event to every <see cref="IEventHandler{TEvent}"/> registered for
    /// its <b>concrete runtime type</b>, using the strategy configured on <see cref="CqrsOptions"/>, and to
    /// every component of an open page that hears it — an <c>On(E)</c> handler, or a query's
    /// <c>.On&lt;E&gt;()</c>. Handlers declared against a base type are not invoked, and an
    /// event with neither goes nowhere.
    /// </summary>
    Task Publish<TEvent>(TEvent e, CancellationToken cancellationToken = default)
        where TEvent : IEvent;
}
