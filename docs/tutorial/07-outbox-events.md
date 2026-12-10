# Chapter 7 — Domain events + the outbox

> **Goal:** when an order is placed, take its stock and queue its receipt — reliably, so both happen even if the
> process crashes right after the sale.
> **You'll write:** an event the order raises, a handler on `Product` that takes the stock, and a durable handler that
> queues the receipt.

In chapter 6 the catalog announced a change and a cache, in memory, heard it: lose that moment and the cache simply
expires. Some reactions must not be lost — a sale must take its stock, a receipt must go out — so they are delivered
through a **transactional outbox**: the event is written **in the same database transaction** as the order, so it can
never be committed without the event, and a background processor delivers it after the commit, retrying until it
succeeds.

## 1. The order says it was placed

**The event.** `Features/Orders/OrderEvents.cs` — one record per thing that happened:

```csharp
namespace Shop.Features.Orders;

[LocalOnly]
public sealed record OrderPlaced(OrderId Order, IReadOnlyList<OrderedItem> Items) : IEvent;

public sealed record OrderedItem(ProductId Product, long Quantity);
```

`[LocalOnly]` keeps it on the server: without it, a signed-in browser could publish an `OrderPlaced` for an order
nobody placed. Only `Order.Create` should ever say a sale happened. The event carries what its handlers need — the
products and how many — so none of them has to read the order back.

**Raising it.** The factory raises it on the order it builds, so an order can never be placed without saying so. Here
is `Features/Orders/Order.cs` with the one new line in `Create`:

```csharp
using Shop.Features.Products;

namespace Shop.Features.Orders;

public sealed partial record CustomerEmail(string Value) : Email(Value);

public sealed partial record TrackingNumber(string Value) : Text(Value, MaxLength: 40, Upper: true);

public sealed partial record GiftNote(string Value) : Text(Value, MaxLength: 300);

public sealed partial record ShippingAddress(string Street, string City, string PostCode) : Value
{
    protected override IEnumerable<Problem> Rules()
    {
        if (PostCode.Trim().Length is < 3 or > 10)
        {
            yield return Problem.At(PostCode, "A post code is 3 to 10 characters.");
        }
    }
}

public enum OrderStatus
{
    Placed,
    Shipped,
}

public sealed partial class Order : Aggregate<OrderId>, IHasTimestamps, IVersioned, IDeletable
{
    public CustomerEmail Customer { get; private set; }

    public ShippingAddress ShipTo { get; private set; }

    public GiftNote? Gift { get; private set; }

    public OrderStatus Status { get; private set; }

    public TrackingNumber? Tracking { get; private set; }

    public HasMany<OrderLine> Lines { get; } = [];

    private static Order Create(CustomerEmail customer, ShippingAddress shipTo, GiftNote? gift, IReadOnlyList<OrderLineSpec> lines)
    {
        var order = new Order { Customer = customer, ShipTo = shipTo, Gift = gift };
        order.Take(lines);
        order.Raise(new OrderPlaced(order.Id, [.. lines.Select(l => new OrderedItem(l.Product, l.Quantity.Value))]));
        return order;
    }

    public void ChangeShipTo(ShippingAddress shipTo, Change<GiftNote?> gift)
    {
        Open();
        (ShipTo, Gift) = (shipTo, gift.Applied(Gift));
    }

    public void AddLine(ProductId product, Quantity quantity)
    {
        Open();
        Lines.Add(OrderLine.For(new OrderLineSpec(product, quantity)));
    }

    public void ChangeLine(OrderLineId line, Quantity quantity)
    {
        Open();
        Lines.Single(l => l.Id == line).Change(quantity);
    }

    public void RemoveLine(OrderLineId line)
    {
        Open();
        Lines.RemoveAll(l => l.Id == line);
    }

    public void Ship(TrackingNumber tracking)
    {
        Open();
        (Status, Tracking) = (OrderStatus.Shipped, tracking);
    }

    // Once it has shipped, nothing about the order changes: every verb asks this first.
    private void Open()
    {
        if (Status != OrderStatus.Placed)
        {
            throw new AlreadyShipped();
        }
    }

    private void Take(IReadOnlyList<OrderLineSpec> lines)
    {
        if (lines.Count == 0)
        {
            throw new NoLines();
        }
        Lines.Add(lines.Select(OrderLine.For));
    }

#pragma warning disable S1144 // found by convention: every save asks Rules(), every delete DeletionRules()
    protected override async IAsyncEnumerable<Problem> Rules()
    {
        if (Lines.Count == 0)
        {
            yield return Problem.Whole("An order has at least one line.");
        }
    }

    protected override async IAsyncEnumerable<Problem> DeletionRules()
    {
        if (Status == OrderStatus.Shipped)
        {
            yield return Problem.Whole("A shipped order stays on the books.");
        }
    }
#pragma warning restore S1144

    public bool ReceiptSent { get; private set; }

    public void MarkReceiptSent() => ReceiptSent = true;
}

public sealed class AlreadyShipped : Conflict
{
    public override string Sentence => "This order has already shipped.";
}

public sealed class NoLines : Conflict
{
    public override string Sentence => "An order has at least one line.";
}
```

The event sits on the aggregate until it is saved — and that is what makes the next part atomic.

## 2. Nothing to remember

There is nothing to register. The outbox is on whenever the database is, its table is mapped by `RaskAppDbContext`,
and the first migration created it. Every save runs the outbox's interceptor beside the timestamps and the version
bump, which is why `Order.Create` — through its form, a test or anything else — stores the order **and** its event's
deliveries in one transaction.

## 3. The stock: a handler on the aggregate it changes

An order must not change a product: each aggregate is its own transaction boundary. What an event does to **another
aggregate** is that aggregate's own business, so the handler lives on it, as one method. `Features/Products/Product.Sales.cs`
— a second part of the `partial` class, for the half of `Product` that hears about orders:

```csharp
using Shop.Features.Orders;

namespace Shop.Features.Products;

// What selling does to a product: the half of Product that hears about orders.
public sealed partial class Product
{
    public void Sell(long count)
    {
        Stock = StockLevel.Create(Math.Max(0, Stock.Value - count));
        Raise(new CatalogChanged(Id));
    }

    // An order was placed: each product it names sells what was ordered, in a transaction of its own.
    private static async Task On(OrderPlaced e)
    {
        var sold = e.Items.Select(i => i.Product).ToList();
        await Product.Where(p => sold.Contains(p.Id)).ForEach(p => p.Sell(e.Items.Where(i => i.Product == p.Id).Sum(i => i.Quantity)));
    }
}
```

- **`static Task On(OrderPlaced e)`** is a durable handler: an outbox row in the transaction that placed the order, run
  from there after the commit, retried alone. No class, no registration, and it stays private
  ([a handler on the aggregate](../outbox.md#a-handler-on-the-aggregate)). The build checks its shape
  ([RASK179](../diagnostics.md#rask179)).
- **It runs in a transaction of its own**, never the order's: one aggregate per transaction, and the event is how a
  change reaches the next one ([the transaction boundary](../domain.md#the-transaction-boundary)).
- **`Product.Where(…).ForEach(apply)`** loads every product the order names, runs `Sell` on each and saves it — its
  rules, its version and its events (the `CatalogChanged` that forgets the cache) as for one
  ([changing many aggregates](../data-writes.md#changing-many-aggregates-foreach)).
- **It decides nothing it cannot decide alone.** A product that has sold out is the shop's to restock: the sale stands,
  and the stock stops at zero. A handler that refused would be retried forever.

## 4. The receipt: a durable handler

Queuing a receipt changes no aggregate, so its handler sits on a static class, `Features/Orders/OrderPlacedHandler.cs`,
taking the services it needs as parameters:

```csharp
namespace Shop.Features.Orders;

public static partial class OrderPlacedHandler
{
    private static async Task On(OrderPlaced e, ILogger<OrderPlaced> logger)
    {
        Placed(logger, e.Order.Value);
        await Jobs.Enqueue(new SendOrderReceipt(e.Order));
    }

    [LoggerMessage(LogLevel.Information, "Order {Order} placed")]
    private static partial void Placed(ILogger logger, Guid order);
}
```

An event can have any number of handlers, and **each chooses** how it is run:

- A `static Task On(OrderPlaced e, …)` — on an aggregate or a static class — gets its own outbox row in the order's
  transaction, and runs from there after the commit, retried until it succeeds. That suits stock and receipts.
- `[Immediate]` on it runs it in memory straight after the commit — fast, but gone if the process dies at that moment.
  That suits a cache or a dashboard counter.

The log line is a `[LoggerMessage]` method, .NET's own way to log without formatting a message nobody reads (CA1848
asks for it over `logger.LogInformation(…)`). It takes the `Guid` the id holds: `OrderId` is generated, and .NET's
logging generator, like any source generator not Rask's, cannot see a type another generator writes
([strongly-typed ids](../domain.md#strongly-typed-ids)).

A handler can be run twice — a retry after a failure, a process that died mid-run. For work in the database that
is harmless: the outbox commits a handler's writes and its mark together, so a second `Sell` never takes the stock
twice ([exactly once](../outbox.md#exactly-once-for-the-database-the-inbox-on-by-default)).
For a call outside the database, `DurableEvent.Current?.MessageId` is the same on every attempt — hand it to the other
side as an idempotency key.

> **Outbox or job?** Both end in a background worker. The outbox delivers what is *derived from* a transaction (the
> order committed, so take its stock), and [jobs](04-background-jobs.md) run what you *schedule* or what is long (send
> this receipt, rebuild that report). A handler that runs long becomes a job with one attribute:
> `[Job(Lane = "stock")]` ([an event handler as a job](../jobs.md#an-event-handler-as-a-job)).

## 5. Prove it

The receipt handler now queues a job whenever an order is saved, and a test database has no job queue: add the
jobs to `Shop.Tests/FakeBatteries.cs`:

```csharp
namespace Shop.Tests;

// The batteries a save's handlers reach, faked for one test: a TestDatabase runs every handler a save raises, and has
// no cache or job queue of its own. Each fake records what it was asked and does nothing outside the test.
internal sealed class FakeBatteries : IDisposable
{
    public CacheFake Cache { get; } = Rask.Caching.Cache.Fake();

    public JobsFake Jobs { get; } = Rask.Jobs.Jobs.Fake();

    public void Dispose()
    {
        Jobs.Dispose();
        Cache.Dispose();
    }
}
```

In a test database a durable handler runs in line, straight after the save, so a test sees what the outbox would
have done. `Shop.Tests/Features/Orders/OrderPlacedTests.cs`:

```csharp
using Shop.Features.Orders;
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class OrderPlacedTests
{
    [Fact]
    public async Task Placing_an_order_sells_its_stock_and_queues_the_receipt()
    {
        await using var database = await TestDatabase.Start();
        using var batteries = new FakeBatteries();
        User.SignIn("admin", Role.Admin);
        var anvil = (await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(5))).Id;

        User.SignIn("shopper");
        var order = await Order.Create(
            CustomerEmail.Create("ann@example.com"), ShippingAddress.Create("1 Main Street", "Springfield", "12345"), null,
            [new OrderLineSpec(anvil, Quantity.Create(2))]);

        var stored = await Product.Where(p => p.Id == anvil).First();
        Assert.Equal(3, stored.Stock.Value);
        Assert.Equal(order.Id, batteries.Jobs.Enqueued<SendOrderReceipt>().Only().Job.Order);
    }
}
```

The anvil starts with five in stock, written out where the test cares about it; it is made as an admin, since the
product's entry asks that role, and the order is placed as a shopper.

## Verify

- Place an order on `/orders`: an `OutboxMessage` row per durable handler is written in the same transaction as the
  order, the product's stock drops, and a receipt job follows — then the receipt in `mail-pickup`.
- Kill the app immediately after placing an order, restart it — the stock is still taken and the receipt still goes.
- **Go further:** watch the outbox, job and mail counters move, in that order, on `/ops`
  ([Chapter 10](10-ops.md)).
- `dotnet test` passes.

**Learn more:** [outbox](../outbox.md) · [domain events](../domain.md#domain-events) · [background jobs](../jobs.md)

Next → **[Chapter 8: Production SQLite](08-production-sqlite.md)**
