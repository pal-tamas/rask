# An aggregate, all in one

> **The long form:** [domain modelling](domain.md) · [storage and the read face](data.md) · [forms over an entry](forms.md#a-form-over-an-operation) · [outbox](outbox.md) · [testing the domain](testing.md#testing-the-domain).

One aggregate, written the way a Rask app writes every aggregate: its state, its rules, its behaviour, the form
over it, its events, its reads and its test. Every line below is the current API; each part links to the chapter
that has the rest.

## The aggregate

```csharp
public readonly partial record struct OrderId(Guid Value);                                // a typed id
public sealed partial record OrderNumber(string Value) : Text(Value, MaxLength: 20, Upper: true);
public sealed partial record Sku(string Value) : Text(Value, MaxLength: 30, Upper: true);
public sealed partial record Quantity(int Value) : Integer(Value, Min: 1);
public sealed partial record TrackingNumber(string Value) : Text(Value, MaxLength: 60);
public enum OrderStatus { Open, Shipped }
// CustomerId and CustomerName are declared the same way; Courier is another aggregate.

public sealed record OrderShipped(OrderId Id, CustomerId Customer) : IEvent;              // a business fact

public sealed class Order : Aggregate<OrderId>, IHasTimestamps, IVersioned, IUpdatable, IDeletable
{
    public OrderNumber Number { get; private set; }                  // a step changes it: private set
    public OrderStatus Status { get; private set; }
    public TrackingNumber? Tracking { get; private set; }
    public BelongsTo<Customer> Customer { get; private set; }        // another aggregate: its id, nothing more
    public BelongsTo<Courier>? Courier { get; private set; }         // optional
    public HasMany<OrderLine> Lines { get; } = [];                   // children: loaded and saved with the order

    private static Order Create(OrderNumber number, CustomerId customer) =>              // Order.Create / Order.New
        new() { Id = OrderId.Create(), Number = number, Customer = customer };

    private static Order Create(OrderNumber number, CustomerId customer, Sku sku, Quantity quantity)
    {                                                                                    // a second form's factory
        var order = Create(number, customer);
        order.Add(sku, quantity);
        return order;
    }

    public void Update(OrderNumber number, CustomerId customer)                        // the main edit (IUpdatable)
    {
        Number = number;
        Customer = customer;
    }

    public void Add(Sku sku, Quantity quantity) => Lines.Add(OrderLine.For(sku, quantity));
    public void Assign(CourierId courier) => Courier = courier;     // from the id…
    public void Assign(Courier courier) => Courier = courier;       // …or the aggregate: only its id is kept

    public void Ship(TrackingNumber tracking)
    {
        Refuse.When(Status == OrderStatus.Shipped, "The order has shipped already.");    // a precondition
        Refuse.When(Lines.Count == 0, () => Lines, "An empty order cannot ship.");
        Status = OrderStatus.Shipped;
        Tracking = tracking;
        Raise(new OrderShipped(Id, Customer.Id));
    }

    protected override async IAsyncEnumerable<Problem> Saving()      // every save, every problem at once
    {
        if (Lines.GroupBy(l => l.Sku).Any(g => g.Count() > 1)) yield return Problem.At(Lines, "One line per product.");
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)   // only a change of a stored one
    {
        if (changed.Has(() => Customer) && Status == OrderStatus.Shipped)
            yield return Problem.At(Customer, "A shipped order keeps its customer.");
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (Status == OrderStatus.Shipped) yield return Problem.Whole("A shipped order stays.");
    }

    public static void Configure(EntityTypeBuilder<Order> b)        // only what the store answers
    {
        b.HasIndex(o => o.Number).IsUnique(taken => $"That number was taken on {taken.CreatedAt:d}.");
        b.WhenReferenced<Invoice>(refs => $"{refs.Count} invoices bill it.");             // an Invoice names it
        b.Reference(o => o.Courier).WhenMissing(id => $"No courier {id}.");
    }
}

public sealed class OrderLine : Entity<Guid>
{
    public Sku Sku { get; private set; }
    public Quantity Quantity { get; private set; }

    internal static OrderLine For(Sku sku, Quantity quantity) => new() { Id = Uuid.Create(), Sku = sku, Quantity = quantity };
}
```

**State.** Every property is a [value object](domain.md#value-objects) carrying its own rule, a typed id, a `bool` or an
enum. `{ get; private set; }` is what a step of the type changes; `{ get; }` is what nothing changes once built — a
`HasMany<X> Xs { get; } = []`, or the fields of a data-shaped aggregate that only its
[generated `Create`](domain.md#a-generated-create-and-update) sets. A [`BelongsTo<X>`](domain.md#another-aggregate-belongsto)
is set from `X = xId` or `X = x`, read back as `X?.Id`, and never loads the other aggregate. No `partial`, no
constructor, no `= null!`: the build says so for each ([RASK107](diagnostics.md#rask107),
[RASK150](diagnostics.md#rask150)).

**Where each rule lives** ([the full table](domain.md#where-each-rule-lives)):

| The rule | Its home |
|---|---|
| a value's shape — length, range, pattern | the value object |
| across members, every save | `Saving()`; only an insert `Creating()`, only a change `Updating(changed)` — told what changes (`changed.Has(() => X)`, `changed.Was(() => X)`) |
| whether it may go | `Deleting()` |
| what one step allows | `Refuse.When(…)` in the step, a precondition only |
| what only the store knows — taken, missing, referenced, closed by a parent | `Configure`: `IsUnique`, `WhenMissing`, `WhenReferenced`, `LockedBy` |
| who may | `b.Operation(…, roles: …)` per write; `b.Writes(roles: …)` for every write that names none ([who may write it](domain.md#who-may-write-it)) |

## Behaviour

The build writes a static entry per write — one step, loaded, run and saved in one transaction:

```csharp
var order = await Order.Create(OrderNumber.Create("A-1"), customer.Id);   // the saved aggregate
var quick = await Order.Create(OrderNumber.Create("A-2"), customer.Id, Sku.Create("anvil"), Quantity.Create(1));
var draft = Order.New(OrderNumber.Create("A-3"), customer.Id);            // in memory; draft.Save() inserts it
await Order.Update(id, version, OrderNumber.Create("A-1"), other);        // IUpdatable
await Order.Ship(order, TrackingNumber.Create("1Z999"));                  // a step; takes (id, version) or the aggregate
await Order.Delete(id, version);                                          // IDeletable

var found = await Order.Find(id, version);                                // several steps, one save
found.Add(Sku.Create("hammer"), Quantity.Create(2));
found.Ship(TrackingNumber.Create("1Z998"));
await found.Save();
```

## The form

The form is the entry's: its fields are the parameters, checked by the same rules as they are typed. The layout is
the page's ([forms over an entry](domain.md#forms-over-an-aggregates-entries)):

```csharp
Form.For(Order.Create)[f => [
    Ui.Field.Bind(() => f.Number).Label("Number"),
    Ui.Select.Bind(() => f.Customer).Choices(Customer.Choices(c => c.Name)),
    Ui.Button.Primary.Submit["Create"],
]]

Form.For(Order.Update, id)[f => [ /* the same fields, filled from the stored order */ ]]
```

## Events

Every save raises `OrderCreated(Id)`, `OrderUpdated(Id, Changed)` and `OrderDeleted(Id, Was)` — made only when
something hears them; `Raise(…)` adds the business facts. A `static Task On(E e, …services)` hears one anywhere
([domain events](domain.md#domain-events)):

```csharp
public static class OrderSync
{
    static Task On(OrderShipped e, IShippingNotice notice) => notice.Send(e.Id);       // durable: the outbox

    [Immediate]                                                                         // in memory, after the commit
    static Task On(OrderUpdated e, IOrderCache cache) =>
        e.Changed.Has(o => o.Number) ? cache.Rename(e.Id, from: e.Changed.Was(o => o.Number)) : Task.CompletedTask;

    [Job(Lane = "erp")]                                                                 // long work: a job
    static Task On(OrderDeleted e, IErp erp, CancellationToken ct) => erp.Cancel(e.Was.Number, ct);
}

public sealed class Customer : Aggregate<CustomerId>, IVersioned
{
    public CustomerName Name { get; private set; }
    public int Shipments { get; private set; }

    private static Customer Create(CustomerName name) => new() { Id = CustomerId.Create(), Name = name };
    public void CountShipment() => Shipments++;
    static Task On(OrderShipped e) => Customer.CountShipment(e.Customer);               // its own entry, no version
}

public sealed partial class OrderBoard : Component
{
    void On(OrderShipped e) => StateHasChanged();                                       // every open page with it
}
```

## Reads

A list never `Find`s: it reads the read face, `OrderRead`, in SQL — and a live query refetches when anyone saves an
order ([the read face](data.md#reading-the-read-face), [staying fresh](query.md#staying-fresh)):

```csharp
RowPage<OrderRead> page = await Order.Where(o => o.Status == OrderStatus.Open)
    .Include(o => o.Customer)
    .OrderByDescending(o => o.CreatedAt)
    .Page(number, 20);
var numbers = await Order.Where(o => o.CustomerId == customerId).Select(o => o.Number);
var live = QueryClient.Query(QueryKey.For<Order>("open"), Order.Where(o => o.Status == OrderStatus.Open));
```

## The test

Real entries, values written out, SQLite in memory ([testing the domain](testing.md#testing-the-domain)):

```csharp
[Fact]
public async Task A_shipped_order_keeps_its_customer_and_announces_the_shipment()
{
    await using var database = await TestDatabase.Start();
    using var events = Events.Fake();
    var acme = await Customer.Create(CustomerName.Create("Acme"));
    var other = await Customer.Create(CustomerName.Create("Globex"));
    var order = await Order.Create(OrderNumber.Create("A-1"), acme.Id, Sku.Create("anvil"), Quantity.Create(1));

    await Order.Ship(order, TrackingNumber.Create("1Z999"));
    await Events.Deliver();

    events.Raised<OrderShipped>().Once();
    var shipped = (await Order.Find(order.Id))!;
    (await Test.Refuses(() => Order.Update(shipped, shipped.Number, other.Id))).Only("Customer");
}
```

## The five principles

1. **One thing, one place.** A rule has one home — the value object, the hooks (`Saving()`, `Creating()`, `Updating(changed)`), the step, `Configure` — and every
   write asks it there: the entry, the form, `Find → step → Save()`, a job.
2. **One shape, one way.** One way to declare state, one to write, one form, one event handler; the build turns
   the other ways into errors with a quick-fix.
3. **The compiler guards.** A public setter, a `new` outside the factory, a factory callers could reach past its
   entry, a handler changing another aggregate itself — each is a build error
   ([RASK084](diagnostics.md#rask084), [RASK107](diagnostics.md#rask107), [RASK173](diagnostics.md#rask173),
   [RASK205](diagnostics.md#rask205)), not a review comment.
4. **Write and read apart.** The aggregate is for changing one thing in one transaction; a list, a page or a check
   reads the read face, joined freely, in SQL.
5. **The convenience of Rails and Laravel, with DDD's guarantees.** The same short calls — `Create`, `Update`,
   `Find`, `Save` — over an aggregate that is a consistency boundary, with events that are never lost.

## Compared

| | Rails | Laravel | Rask |
|---|---|---|---|
| create / update / delete | `Order.create(attrs)`, `o.update(attrs)`, `o.destroy` | `Order::create($a)`, `$o->update($a)`, `$o->delete()` | `Order.Create(…)`, `Order.Update(id, version, …)`, `Order.Delete(id, version)` |
| new, save later | `Order.new(attrs)` + `o.save` | `new Order($a)` + `$o->save()` | `Order.New(…)` + `await o.Save()` |
| validation's home | model `validates` | a FormRequest, beside the model | value objects, `Saving()` / `Creating()` / `Updating(changed)`, one place for form and save |
| uniqueness | `validates :uniqueness` — a query, racy | `unique:` rule — a query, racy | `IsUnique(…)` — the index decides, no race |
| event delivery | `after_commit` + a job (can be lost) | `ShouldDispatchAfterCommit` + queue (can be lost) | the outbox, in the save's transaction |
| subscriptions | callbacks, observers | listeners, observers | `static On(E, services)` anywhere |
| what changed | `saved_change_to_x?` | `wasChanged('x')` | `e.Changed.Has(o => o.X)` / `Was(…)` |
| live UI | Turbo `broadcasts_refreshes` | Echo broadcasting | automatic from the saves |
| tests | fixtures / factories, `assert_enqueued_jobs` | factories, `Event::fake` | real `X.Create(…)`, `Events.Fake()` / `Events.Deliver()` |
