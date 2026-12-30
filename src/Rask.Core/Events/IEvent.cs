namespace Rask;

/// <summary>
///     Something that happened: an order was placed. An aggregate raises it, its save stores it, and whoever has to do something about it
///     hears it afterwards.
/// </summary>
/// <remarks>
///     <para>
///         A listener is a <c>static Task On(OrderPlaced e, …)</c> on the aggregate it changes or on a static class; the arguments after the
///         event are services. The build finds it. Each listener runs in a transaction of its own and is tried again until it succeeds,
///         also after a restart, so what must follow does follow.
///     </para>
///     <list type="table">
///         <listheader><term>Listener</term><description>When it runs</description></listheader>
///         <item><term><c>static Task On(E e)</c></term><description>after the save, from the database, until it succeeds</description></item>
///         <item><term><c>[Job(Lane = "loads")] static Task On(E e)</c></term><description>the same as a <see href="https://rask.sh/docs/guides/jobs/">job</see> of its own, for one that takes long</description></item>
///         <item><term><c>[Immediate] static Task On(E e)</c></term><description>right after the save, in memory; lost if the process ends just then</description></item>
///         <item><term><c>Task On(E e)</c> on a component</term><description>on every open page that shows it</description></item>
///     </list>
///     <para>
///         Every aggregate raises three by itself: <c>OrderCreated</c>, <c>OrderUpdated</c> and <c>OrderDeleted</c>. A page needs none to
///         stay current, since its queries read again after a save. <c>await Current.Service&lt;IEvents>().Publish(e)</c> publishes one that
///         no aggregate raised.
///     </para>
///     <para>
///         The event is stored under its type's name. Before you rename the type, give it the old one with <c>[Event("…")]</c>.
///     </para>
///     <para>
///         A listener hears the events of one aggregate in the order they were raised: a later one waits while an earlier one is tried
///         again. Those of different aggregates have no order.
///     </para>
///     <para>
///         An event is kept as JSON. Give it ids and small values, never an aggregate, and listen for the event itself: a listener of its
///         base type hears nothing.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Calling another system in a listener as if it ran once. Its writes to the database count once; a call outside may be made
///         again. Send <c>DurableEvent.Current?.MessageId</c> along as the key by which the other side knows it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record Pieces(int Value) : Integer(Value, Min: 0);
///
/// public sealed record OrderPlaced(OrderId Order, ArticleId Article, Pieces Quantity) : IEvent;
///
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public BelongsTo<Article> Article { get; private set; }
///     public Pieces Quantity { get; private set; }
///     public bool Placed { get; private set; }
///
///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
///
///     public void Place()
///     {
///         Placed = true;
///         Raise(new OrderPlaced(Id, Article.Id, Quantity));
///     }
/// }
///
/// public sealed partial class Article : Aggregate<ArticleId>
/// {
///     public Pieces Stock { get; private set; }
///
///     public static Task<Article> Create(CreateRequest r) => Create<Article>(r);
///
///     public void Take(Pieces quantity) => Stock = Pieces.Create(Stock.Value - quantity.Value);
///
///     static Task On(OrderPlaced e) => Article.Take(e.Article, e.Quantity);
/// }
///     ]]></code>
/// </example>
/// <page address="outbox" title="Events" group="Data" order="14" steps="none" search="Domain events in .NET with a transactional outbox" />
public interface IEvent;
