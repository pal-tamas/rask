# An aggregate, all in one

> **The long form:** [domain modelling](domain.md) · [storage and the read face](data.md) · [forms over an entry](forms.md#an-entrys-request-and-uiformmodel) · [outbox](outbox.md) · [testing the domain](testing.md#testing-the-domain).

One aggregate, written the way a Rask app writes every aggregate: its state, its rules, its behaviour, the form
over it, its events, its reads and its test. Every line below is the current API; each part links to the chapter
that has the rest.

## The aggregate

```csharp
public sealed partial record OrderNumber(string Value) : Text(Value, MaxLength: 20, Upper: true), Unique;
public sealed partial record Sku(string Value) : Text(Value, MaxLength: 30, Upper: true);
public sealed partial record Quantity(int Value) : Integer(Value, Min: 1);
public sealed partial record TrackingNumber(string Value) : Text(Value, MaxLength: 60);
public enum OrderStatus { Open, Shipped }
// CustomerId and CustomerName are declared the same way; Courier is another aggregate.

public sealed record OrderShipped(OrderId Id, CustomerId Customer) : IEvent;              // a business fact

public sealed class Order : Aggregate<OrderId>
{
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public OrderNumber Number { get; private set; }                  // OrderNumber says Unique: no two orders share it; a step changes it: private set
    public OrderStatus Status { get; private set; }
    public TrackingNumber? Tracking { get; private set; }
    public BelongsTo<Customer> Customer { get; private set; }        // another aggregate: its id, nothing more
    public BelongsTo<Courier>? Courier { get; private set; }         // optional
    public HasMany<OrderLine> Lines { get; } = [];                   // children: loaded and saved with the order

    public static Task<Order> Create(OrderNumber number, CustomerId customer) =>         // the opener IS the entry: Order.Create(…)
        Create<Order>(() => new Order { Number = number, Customer = customer });

    public static Task<Order> Create(OrderNumber number, CustomerId customer, Sku sku, Quantity quantity) =>
        Create<Order>(() =>                                                              // a second form's opener
        {
            var order = new Order { Number = number, Customer = customer };
            order.Add(sku, quantity);
            return order;
        });

    public void Update(OrderNumber number, CustomerId customer)                        // the main edit: public, so it has the entry Order.Update(…)
    {
        Number = number;
        Customer = customer;
    }

    public void Add(Sku sku, Quantity quantity) => Lines.Add(OrderLine.For(sku, quantity));
    public void Assign(CourierId courier) => Courier = courier;     // from the id…
    public void Assign(Courier courier) => Courier = courier;       // …or the aggregate: only its id is kept

    public void Ship(TrackingNumber tracking)
    {
        if (Status == OrderStatus.Shipped) throw new AlreadyShipped();   // a precondition: a Conflict of its own
        if (Lines.Count == 0) throw new NothingToShip();                // each: sealed class … : Conflict { Sentence => "…" }
        Status = OrderStatus.Shipped;
        Tracking = tracking;
        Raise(new OrderShipped(Id, Customer.Id));
    }

    protected override async IAsyncEnumerable<Problem> Saving()     // every save, every problem at once
    {
        if (Lines.GroupBy(l => l.Sku).Any(g => g.Count() > 1)) yield return Problem.At(Lines, "One line per product.");
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)   // a save that changes a stored order
    {
        if (changed.Has(() => Customer) && Status == OrderStatus.Shipped)
            yield return Problem.At(Customer, "A shipped order keeps its customer.");
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (Status == OrderStatus.Shipped) yield return Problem.Whole("A shipped order stays.");
    }
}

public sealed class OrderLine : Entity<Guid>
{
    public Sku Sku { get; private set; }
    public Quantity Quantity { get; private set; }

    internal static OrderLine For(Sku sku, Quantity quantity) => new() { Sku = sku, Quantity = quantity };
}
```

**State.** Every property is a [value object](domain.md#value-objects) carrying its own rule, a typed id, a `bool` or an
enum. `{ get; private set; }` is what a step of the type changes; `{ get; }` is what nothing changes once built — a
`HasMany<X> Xs { get; } = []`, or the fields of a data-shaped aggregate that only its
[mapped `Create`](domain.md#create-and-update-from-a-draft) sets. A [`BelongsTo<X>`](domain.md#another-aggregate-belongsto)
is set from `X = xId` or `X = x`, read back as `X?.Id`, and never loads the other aggregate. No `partial`, no
constructor, no `= null!`: the build says so for each ([RASK107](diagnostics.md#rask107),
[RASK150](diagnostics.md#rask150)).

**Where each rule lives** ([the full table](domain.md#where-each-rule-lives)):

| The rule | Its home |
|---|---|
| a value's shape — length, range, pattern | the value object |
| across members, every save | `Saving()`; `Creating()` only when the save inserts it, `Updating(changed)` only when it changes a stored one, told what changes |
| whether it may go | `Deleting()` |
| what one step allows | a `Conflict` of its own thrown in the step, a precondition only |
| what only the store knows — taken, missing, referenced, closed by a parent | a value object saying `Unique<…>`; `Configure`: `LockedBy`; a missing or referenced row is Rask's own sentence |
| who may | `[Authorize]` on the aggregate for every write, on a step or a factory for that one ([who may write it](domain.md#who-may-write-it)) |

## Behaviour

The build writes a static entry per write — one step, loaded, run and saved in one transaction:

```csharp
var order = await Order.Create(OrderNumber.Create("A-1"), customer.Id);   // the saved aggregate
var quick = await Order.Create(OrderNumber.Create("A-2"), customer.Id, Sku.Create("anvil"), Quantity.Create(1));
var many = await Order.Create(requests);                                  // one of each Order.CreateRequest, in one save
await Order.Update(id, version, OrderNumber.Create("A-1"), other);        // the public Update
await Order.Ship(order, TrackingNumber.Create("1Z999"));                  // a step; takes (id, version) or the aggregate
await Order.Delete(id, version);                                          // the Delete opener

var found = await Order.Find(id, version);                                // several steps, one save
found.Add(Sku.Create("hammer"), Quantity.Create(2));
found.Ship(TrackingNumber.Create("1Z998"));
await found.Save();
```

## The form

The form fills in the entry's request — a member per parameter, checked by the same rules as each field is left — and its
submit hands it over. The layout is the page's ([forms over an entry](domain.md#forms-over-an-aggregates-entries)):

```csharp
Order.CreateRequest Model = new();

Ui.Form.Model(Model).OnSubmit(r => Order.Create(r))[r => [
    Ui.Field.Bind(() => r.Number).Label("Number"),
    Ui.Select.Bind(() => r.Customer).Choices(Customer.Choices(c => c.Name)),
    Ui.Button.Submit["Create"],
]]

// An edit: the same fields, over a query that reads them off the stored order.
Query<Order.UpdateRequest> Stored => Query(() => Order.UpdateRequest.Of(Id));

Ui.Form.Model(Stored).OnSubmit(r => Order.Update(Id, r))[r => [ … ]]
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

public sealed class Customer : Aggregate<CustomerId>
{
    public CustomerName Name { get; private set; }
    public int Shipments { get; private set; }

    public static Task<Customer> Create(CustomerName name) => Create<Customer>(() => new Customer { Name = name });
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
order ([the read face](data.md#reading-the-read-face), [staying fresh](query.md#a-query)):

```csharp
RowPage<OrderRead> page = await Order.Where(o => o.Status == OrderStatus.Open)
    .Include(o => o.Customer)
    .OrderByDescending(o => o.CreatedAt)
    .Paginate(number, 20);
var numbers = await Order.Where(o => o.CustomerId == customerId).Select(o => o.Number);
// In a component: read again whenever an order is saved.
private Query<List<OrderRead>> Open => Query(() => Order.Where(o => o.Status == OrderStatus.Open));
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

1. **One thing, one place.** A rule has one home — the value object, `Saving()`, the step, `Configure` — and every
   write asks it there: the entry, the form, `Find → step → Save()`, a job.
2. **One shape, one way.** One way to declare state, one to write, one form, one event handler; the build turns
   the other ways into errors with a quick-fix.
3. **The compiler guards.** A public setter, a `new` outside the opener, a public static factory that hands back an unsaved aggregate past
   its entry, a handler changing another aggregate itself — each is a build error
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
| create many | `Order.create([a, b])` | `$c->orders()->createMany([$a, $b])` | `Order.Create(rows)` — one save, a refused row named |
| validation's home | model `validates` | a FormRequest, beside the model | value objects, `Saving()`, one place for form and save |
| uniqueness | `validates :uniqueness` — a query, racy | `unique:` rule — a query, racy | `Unique` — the index decides, no race |
| event delivery | `after_commit` + a job (can be lost) | `ShouldDispatchAfterCommit` + queue (can be lost) | the outbox, in the save's transaction |
| subscriptions | callbacks, observers | listeners, observers | `static On(E, services)` anywhere |
| what changed | `saved_change_to_x?` | `wasChanged('x')` | `e.Changed.Has(o => o.X)` / `Was(…)` |
| live UI | Turbo `broadcasts_refreshes` | Echo broadcasting | automatic from the saves |
| tests | fixtures / factories, `assert_enqueued_jobs` | factories, `Event::fake` | real `X.Create(…)`, `Events.Fake()` / `Events.Deliver()` |
