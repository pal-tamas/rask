namespace Rask.Cqrs;

/// <summary>
/// Marks an event: something that has happened. Publishing it through
/// <see cref="IDispatcher.Publish{TEvent}"/> runs every
/// <see cref="IEventHandler{TEvent}"/> for it <b>and</b> hands it to every component of an open page that hears it —
/// an <c>On(E)</c> handler, or a query's <c>.On&lt;E&gt;()</c> — so one record reaches the code that reacts and the
/// screens that show it.
/// </summary>
/// <remarks>
/// The event itself stays plain. To read again only on the ones about one thing, filter on the query:
/// <code>
/// public sealed record OrderShipped(Guid OrderId, string Status) : IEvent;
///
/// private Query&lt;Order?&gt; Order =&gt; Query(() =&gt; Orders.Find(Id)).On&lt;OrderShipped&gt;(e =&gt; e.OrderId == Id);
/// </code>
/// </remarks>
public interface IEvent;
