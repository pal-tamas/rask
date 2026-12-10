# Chapter 3 — A second feature, and locking it down

> **Goal:** add an **Orders** feature on the same database — an order with lines, a shipping address and an optional
> gift note — then say who may change the catalog.
> **You'll write:** a second slice under `Features/Orders/`, the roles on `Product`'s operations, and their tests.

## 1. An order, with its lines

The One Person Framework idea is *one* database for the whole product, so a second feature does **not** get a
second `DbContext`: `RaskAppDbContext` maps `Order` exactly as it maps `Product`.

An order is bigger than a product, and it shows the rest of the shapes a domain takes. `Features/Orders/Order.cs`:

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

And its lines, `Features/Orders/OrderLine.cs`:

```csharp
using Shop.Features.Products;

namespace Shop.Features.Orders;

public sealed partial record Quantity(long Value) : Integer(Value, Min: 1, Max: 100);

public sealed record OrderLineSpec(ProductId Product, Quantity Quantity);

public sealed class OrderLine : Entity<OrderLineId>
{
    public BelongsTo<Product> Product { get; private set; }

    public Quantity Quantity { get; private set; }

    internal static OrderLine For(OrderLineSpec spec) =>
        new() { Product = spec.Product, Quantity = spec.Quantity };

    internal void Change(Quantity quantity) => Quantity = quantity;
}
```

What is new since chapter 2:

- **A value object of several values.** `ShippingAddress` is a street, a city and a post code that only mean
  something together. It derives from `Value`, its members are columns on the order's row (`ShipTo_Street`,
  `ShipTo_City`, `ShipTo_PostCode`), and its own `Rules()` say what a valid one is. A member it may not lack is
  required under its own name, and `Problem.At(PostCode, …)` puts a message under the post code's field.
- **Kinds of text.** `CustomerEmail` derives from `Email`, a `Text` that also checks the address's form and tells a
  bound input it is an email. `Phone`, `Url`, `Password` and `Multiline` are its siblings
  ([kinds of text](../domain.md#kinds-of-text-email-phone-url-password-multiline)).
- **Children: `HasMany<OrderLine> Lines { get; } = [];`.** The lines are entities inside the order — each has its own
  `OrderLineId`, and none stands on its own. `Lines.Add(…)` adds them as the order is placed, one per spec. They load
  and save with the order, so a change to a line bumps the order's `Version` ([children](../domain.md#children)).
- **Verbs, not an `Update`.** An order has a lifecycle — placed, then shipped, and nothing changes after that — so it
  is not `IUpdatable`: what may change is said by a verb each, `ChangeShipTo`, `AddLine`, `ChangeLine`, `RemoveLine`
  and `Ship`, and each asks `Open()` first, which throws `AlreadyShipped` once it has shipped. A rule over the whole
  order goes in `Rules()`, which every save asks: an order keeps at least one line, however its lines were changed
  ([verbs or `IUpdatable`](../domain.md#verbs-or-iupdatable)).
- **The verbs of a list, by their names.** `AddLine`, `ChangeLine(OrderLineId line, …)` and `RemoveLine(OrderLineId
  line)` are named for one of `Lines`, so every other operation's form can edit the lines as rows — see the page below.
- **Another aggregate, by id.** A line holds a `BelongsTo<Product>`, never a `Product`: only the product's id, set from the
  spec's `ProductId` and read back as `line.Product.Id`. Each aggregate is loaded and saved on its own, so an order never
  drags a product along with it.
- **Keep, clear or set: `Change<GiftNote?>`.** `ChangeShipTo` takes the gift note as a `Change<T>`: an empty field keeps
  the note the order already has, a typed one sets it, and the form draws a *Clear* beside it that takes it away.
  `gift.Applied(Gift)` is the one line that does all three.
- **A rule about deleting: `DeletionRules()`.** An override of the aggregate base, asked by every delete. A shipped
  order stays; the editor's *Delete* tries it first and shows the reason instead of asking
  ([what every save asks](../domain.md#what-every-save-asks)).
- **Refusals are types.** `AlreadyShipped` and `NoLines` derive `Conflict`; each says its sentence at the top of
  the form, and a test asserts it by its type.
- **An enum stays an enum.** `OrderStatus` is a column of its own, read and compared as it is.

`Ship` takes a `TrackingNumber`, so it is an operation of its own shape. `Form.For` tells two forms apart by the
operation's method group, even when two operations take the same parameters ([forms](../forms.md)).

## 2. The orders page

`Features/Orders/OrdersPage.cs` is chapter 2's shape — a list, and the editor over it — this time as a flyout from
the right, as wide as the screen allows, because an order has rows of its own. An order's `Create` takes the
customer and its edit — `ChangeShipTo`, with the lines through their verbs — does not, so the two share no model: the
editor is handed the two forms, `.New(…)` and `.Edit(id => …)`:

```csharp
using Microsoft.AspNetCore.Authorization;
using Shop.Features.Products;

namespace Shop.Features.Orders;

[Authorize]
[Route("/orders")]
public sealed partial class OrdersPage : Component
{
    private Query<List<OrderRead>> Orders => Query(() => Order.OrderByDescending(o => o.CreatedAt).Take(50));

    private Query<List<Ui.Choice<ProductId>>> Products => Query(async () =>
        (await Product.OrderBy(p => p.Name)).Select(p => new Ui.Choice<ProductId>(p.Id, p.Name.Value)).ToList());

    protected override string? PageTitle => "Orders";

    protected override Component? Render()
    {
        var orders = Orders;
        var products = Products;

        return
        [
            Div.Class("flex flex-wrap items-center gap-3")[
                Ui.Heading.Level(1).Xl["Orders"],
                Ui.Spacer,
                Ui.Button.Primary.Href(Routes.OrdersPage().New())["New order"]
            ],
            Ui.Table.Class("w-full")[
                Ui.TableColumns[
                    Ui.TableColumn["Customer"],
                    Ui.TableColumn.Class("w-40")["City"],
                    Ui.TableColumn.Class("w-28")["Status"],
                    Ui.TableColumn.Class("w-52")["Placed"],
                    Ui.TableColumn.Class("w-16")[""]
                ],
                Ui.TableRows[
                    (orders.Data ?? []).Select(o => Ui.TableRow.Key(o.Id)[
                        Ui.TableCell.Variant(Ui.TableCellVariant.Strong).Class("truncate")[o.Customer],
                        Ui.TableCell[o.ShipTo.City],
                        Ui.TableCell[$"{o.Status}"],
                        Ui.TableCell[o.CreatedAt],
                        Ui.RowActions.Edit(Routes.OrdersPage().Edit(o.Id))
                    ])
                ]
            ],
            Editor(products.Data ?? [])
        ];
    }

    // Create takes the customer, ChangeShipTo does not: two forms of their own, the editor told which is which.
    private static UiAggregateEditor<Order, OrderId, object> Editor(List<Ui.Choice<ProductId>> products) =>
        Order.Editor(saved: o => Toast.Success($"Order for {o.Customer.Value} saved."))
            .Flyout()
            .New(NewOrder(products))
            .Edit(id => EditOrder(id, products));

    private static OperationForm<OrderCreateInput> NewOrder(List<Ui.Choice<ProductId>> products) =>
        Form.For(Order.Create)[f => [
            Ui.Field.Bind(() => f.Customer).Label("Customer's email"),
            Ui.Field.Bind(() => f.ShipTo.Street).Label("Street"),
            Ui.Field.Bind(() => f.ShipTo.City).Label("City"),
            Ui.Field.Bind(() => f.ShipTo.PostCode).Label("Post code"),
            Ui.Field.Bind(() => f.Gift).Label("Gift note"),
            Lines(f.Lines,
                row => Ui.Select.Bind(() => row.Product).Choices(products),
                row => Ui.Field.Bind(() => row.Quantity)),
            Ui.Button.Primary.Submit["Place the order"]
        ]];

    // Two operations, a form each: where it goes with its lines, and shipping it.
    private static Component EditOrder(OrderId id, List<Ui.Choice<ProductId>> products) =>
    [
        OrderShipTo.Id(id).Products(products),
        Form.For(Order.Ship, id)[f => [
            Ui.Field.Bind(() => f.Tracking).Label("Tracking number"),
            Ui.Button.Submit["Ship it"]
        ]],
    ];

    // The lines of an order, a row each; the form says how a row's two controls bind.
    private static Component Lines<TRow>(List<TRow> rows, Func<TRow, Component> product, Func<TRow, Component> quantity)
        where TRow : new() =>
        Div[
            Ui.Table[
                Ui.TableColumns[Ui.TableColumn["Product"], Ui.TableColumn.Class("w-28")["Quantity"], Ui.TableColumn.End[""]],
                Ui.TableRows[rows.Select((row, i) => Ui.TableRow.Key(i)[
                    Ui.TableCell[product(row)],
                    Ui.TableCell[quantity(row)],
                    Ui.TableCell.End[Ui.Button.Ghost.Sm.OnClick(() => rows.Remove(row))["Remove"]]
                ])]
            ],
            Ui.Button.Sm.OnClick(() => rows.Add(new()))["Add a line"]
        ];
}

// Where a placed order goes, with its lines: the request ChangeShipTo takes, read from the stored order, its lines drawn
// by hand. Save calls ChangeShipTo, then RemoveLine, AddLine and ChangeLine for what moved, in one save.
public sealed partial class OrderShipTo : Component
{
    public OrderId Id { get; set; }

    public List<Ui.Choice<ProductId>> Products { get; set; } = [];

    private Query<Order.ChangeShipToRequest> Model => Query(() => Order.ChangeShipToRequest.Of(Id));

    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => Order.ChangeShipTo(Id, r))[r => [
            Ui.Field.Bind(() => r.ShipTo.Street).Label("Street"),
            Ui.Field.Bind(() => r.ShipTo.City).Label("City"),
            Ui.Field.Bind(() => r.ShipTo.PostCode).Label("Post code"),
            Ui.Field.Bind(() => r.Gift).Label("Gift note"),
            ..r.Lines.Select(row => Div.Key(row).Class(row.IsRemoved ? "flex gap-2 line-through opacity-60" : "flex gap-2")[
                Ui.Select.Bind(() => row.Product).Choices(Products),
                Ui.Field.Bind(() => row.Quantity),
                row.IsRemoved
                    ? Ui.Button.Ghost.Sm.OnClick(row.Undo)["Undo"]
                    : Ui.Button.Ghost.Sm.OnClick(row.Remove)["Remove"]
            ]),
            Ui.Button.Sm.OnClick(r.Lines.Add)["Add a line"],
            Ui.Button.Primary.Submit["Save"]
        ]];
}
```

- **A group of fields.** `f.ShipTo.Street`, `f.ShipTo.City` and `f.ShipTo.PostCode` are one value object's fields. It is
  made through `ShippingAddress.Create` as they are filled, so its `Rules()` refuse under `ShipTo.PostCode` as the
  field is left.
- **Rows.** `f.Lines` is an editable list, a row per line of the new order. `rows.Add(new())` adds one and
  `rows.Remove(row)` takes it away; every refusal is shown under its row — `Lines[1].Quantity`. The rows are a type of
  their own (`OrderCreateInput.LinesRow`), so the `Lines` table is handed how a row's controls bind.
- **A placed order's lines, drawn by hand, written through its verbs.** `Order` writes `AddLine`, `ChangeLine` and
  `RemoveLine`, so the request of its other operations holds the lines too: `Order.ChangeShipToRequest.Of(id)` reads
  the stored order into `r.ShipTo`, `r.Gift` and `r.Lines`, a row per line, each with its `Id`. `OrderShipTo` draws the
  rows by hand — a `Select` over them, plain controls — and a request that never touches them (*Ship it*) calls no
  verb. `r.Lines.Add` appends a blank row; `row.Remove()` marks one removed, still drawn — struck through, its controls
  read-only — until `row.Undo()`. `Order.ChangeShipTo(id, r)` runs `ChangeShipTo`, then sets the rows against the lines
  the order holds: a row marked removed is `RemoveLine`, then a row with no `Id` is `AddLine`, then a row whose quantity
  moved is `ChangeLine`; a row nothing moved in calls nothing. All of it is one save — written, or none of it — and
  what a verb refuses (`AlreadyShipped`) is shown under the row's own control (`Lines[1].Quantity`). `ChangeLine` takes
  no product, so the picker of a stored line is read-only by itself (`row.IsFixed(r => r.Product)`): a line is
  re-picked by removing it and adding another.
- **A picker.** `Ui.Select.Bind(() => row.Product).Choices(products)` is a searchable list of every product, in the
  reader's alphabet. A `Ui.Choice<ProductId>` pairs an id with the words shown for it.
- **Two operations, two forms.** The edit holds `OrderShipTo`, a form over `Order.ChangeShipToRequest`, and
  `Form.For(Order.Ship, id)`. *Ship it* hands the saved order to `saved:` and closes the editor; *Save* writes the order
  and reads it back into the form.
- **The read face keeps the value objects.** On `OrderRead` the address is the `ShippingAddress` itself — `o.ShipTo.City`,
  read from its own column — and `o.Customer` the `CustomerEmail`; a cell shows either as it is, and a moment such as
  `o.CreatedAt` on the wall clock of `Clock.Zone`. Reach for `.Value` only where an API wants the bare value, as the
  picker's words do: `p.Name.Value`.

`[Authorize]` on the page sends an anonymous visitor to `/login`: staff take orders here.

### Migrate

A new table means a new migration:

```bash
rask db add AddOrder
```

Restart `rask dev` and browse to `/orders`.

## 3. Who may change the catalog

Anyone signed in can add a product right now. The rule belongs where the write is — on the operation — so it holds
for this page, a future API and a job alike. Give `Product` an `[Authorize]`; here is
`Features/Products/Product.cs` with it:

```csharp
using Microsoft.AspNetCore.Authorization;

namespace Shop.Features.Products;

public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);

public sealed partial record UnitPrice(decimal Value) : Number(Value, Min: 0, Max: 1_000_000, Scale: 2);

public sealed partial record StockLevel(long Value) : Integer(Value, Min: 0);

public sealed class Product : Aggregate<ProductId>, IHasTimestamps, IVersioned, IUpdatable, IDeletable
{
    public ProductName Name { get; private set; }

    public UnitPrice Price { get; private set; }

    public StockLevel Stock { get; private set; }

    public bool Discontinued { get; private set; }

    public Attachment? Photo { get; private set; }

    [Authorize(Roles = "admin")]
    private static Product Create(ProductName name, UnitPrice price, StockLevel stock) =>
        new() { Name = name, Price = price, Stock = stock };

    [Authorize(Roles = "admin")]
    public void Update(ProductName name, UnitPrice price, StockLevel stock)
    {
        if (Discontinued && price != Price)
        {
            throw new KeepsItsPrice();
        }
        (Name, Price, Stock) = (name, price, stock);
    }

    [Authorize(Roles = "admin")]
    public void Discontinue() => Discontinued = true;

    [Authorize(Roles = "admin")]
    public void Picture(Attachment photo) => Photo = photo;

    // Who may delete a product: there is no method of the delete's own, so the rules a delete asks carry it.
    [Authorize(Roles = "admin")]
    protected override IAsyncEnumerable<Problem> DeletionRules() => AsyncEnumerable.Empty<Problem>();
}

// A refusal is a type of its own: named for what happened, its sentence shown above the form.
public sealed class KeepsItsPrice : Conflict
{
    public override string Sentence => "A discontinued product keeps its last price.";
}
```

- **`[Authorize(Roles = "admin")]`** — ASP.NET's own attribute, as on a page — on a step or the factory makes its
  generated entry ask the signed-in user for the role before anything is read; anyone else gets a `Forbidden` (403).
  It guards the entry a person calls: the app's own code that builds and saves one — an import, a job saving
  `Product.New(…)` — is not asked it. The delete has no method of its own, so the attribute goes on `DeletionRules()`, the rules every delete asks. Said
  once on the class instead, it would close every write of a product — a `Save()` included, which a later chapter's
  handler needs open.
- **`Authorize<Product>("Create")[…]`** draws what is inside only for someone that write would let through — the very
  rule the write asks, so what a page offers and what it refuses never disagree. A form over an operation the reader
  may not run draws every control disabled, and the editor's *Delete* is not drawn at all.

In `ProductsPage`, the *New product* button and each row's *Edit* follow the roles. The button becomes:

```csharp
Authorize<Product>("Create")[Ui.Button.Primary.Href(Routes.ProductsPage().New())["New product"]]
```

(the factory is private, so it is named by its name), and the row's last cell — an empty cell for a reader who may
not edit:

```csharp
Authorize<Product>(nameof(Product.Update)).Forbidden[Ui.TableCell][Ui.RowActions.Edit(Routes.ProductsPage().Edit(p.Id))]
```

The first account to register is the administrator, so sign in as that one to see them. For markup that is no
operation's, the `Authorize(…)` gate does the same: `Authorize(Role.Admin)[…]` renders its content for that
role only, and `Authorize(product, nameof(Product.Mark))[…]` for whoever that write itself admits
([authentication](../authentication.md#declarative-gating)).

## 4. Prove it

The product tests now need someone signed in. `User.SignIn(name, roles)` from the test package signs the test in as one
of the app's own users — the `User` row, written when it is missing, holding the roles given:

```csharp
var admin = User.SignIn("admin", Role.Admin);
```

It is the same principal the app's sign-in issues for that row, so `User.Current` is the row and every entry sees its
roles, until the next `User.SignIn` signs in someone else. Only the test package has this overload: the app itself signs
in with `User.SignIn(email, password)`, which checks the password and never writes a row. Here are the product tests
again, with the admin signed in wherever a test calls an entry that asks — and one more, that a shopper may not:

```csharp
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Products;

public sealed class ProductTests
{
    [Fact]
    public async Task A_new_product_is_stored_with_what_it_was_given()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("admin", Role.Admin);

        var made = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));

        var stored = await Product.Where(p => p.Id == made.Id).First();
        Assert.Equal("Anvil", stored.Name.Value);
        Assert.Equal(9.90m, stored.Price.Value);
    }

    [Fact]
    public async Task A_discontinued_product_keeps_its_price()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("admin", Role.Admin);
        var product = await Anvil();
        await Product.Discontinue(product.Id, product.Version);

        await Assert.ThrowsAsync<KeepsItsPrice>(
            () => Product.Update(product.Id, product.Version + 1, product.Name, UnitPrice.Create(5m), product.Stock));
    }

    [Fact]
    public void A_price_below_zero_is_refused()
    {
        var refusal = Test.Refuses(() => UnitPrice.Create(-1m, "Price"));

        refusal.Only("Price");
    }

    [Fact]
    public Task The_new_product_form_says_a_name_is_too_long() =>
        Test.FormShows<ProductInput>(m => m.Name, new string('x', 201), "Enter at most 200 characters.");

    [Fact]
    public async Task Two_edits_of_one_version_keep_one_and_refuse_the_other()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("admin", Role.Admin);
        var product = await Anvil();

        var refusal = await Test.Concurrently(
            () => Product.Update(product.Id, product.Version, ProductName.Create("Sledge"), product.Price, product.Stock),
            () => Product.Update(product.Id, product.Version, ProductName.Create("Hammer"), product.Price, product.Stock));

        refusal.Whole();
    }

    [Fact]
    public async Task A_shopper_may_not_change_a_product()
    {
        await using var database = await TestDatabase.Start();
        User.SignIn("admin", Role.Admin);
        var product = await Anvil();

        User.SignIn("shopper");

        await Assert.ThrowsAnyAsync<Forbidden>(
            () => Product.Update(product.Id, product.Version, product.Name, product.Price, product.Stock));
    }

    // An anvil, made as the app makes one: through its generated entry, the values written out.
    private static Task<Product> Anvil() =>
        Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));
}
```

The test data goes through the same entries as the app, so it asks the same roles: the shopper test makes its anvil as
an admin first, then signs in as the shopper whose change is refused. It asserts with `ThrowsAnyAsync<Forbidden>`: a
refusal Rask raises itself is a `Forbidden` of its own kind, where `KeepsItsPrice` is exactly the type you declared.

And the orders, `Shop.Tests/Features/Orders/OrderTests.cs`:

```csharp
using Shop.Features.Orders;
using Shop.Features.Products;
using Shop.Features.Shared;

namespace Shop.Tests.Features.Orders;

public sealed class OrderTests
{
    [Fact]
    public async Task An_order_without_lines_is_refused()
    {
        await using var database = await TestDatabase.Start();

        await Assert.ThrowsAsync<NoLines>(
            () => Order.Create(
                CustomerEmail.Create("ann@example.com"), ShippingAddress.Create("1 Main Street", "Springfield", "12345"), null, []));
    }

    [Fact]
    public async Task A_shipped_order_is_not_deleted()
    {
        await using var database = await TestDatabase.Start();
        var order = await Placed();
        await Order.Ship(order.Id, order.Version, TrackingNumber.Create("1Z999"));

        await Assert.ThrowsAsync<InUse>(() => Order.Delete(order.Id, order.Version + 1));
    }

    [Fact]
    public async Task A_shipped_order_takes_no_new_line()
    {
        await using var database = await TestDatabase.Start();
        var order = await Placed();
        await Order.Ship(order.Id, order.Version, TrackingNumber.Create("1Z999"));

        await Assert.ThrowsAsync<AlreadyShipped>(
            () => Order.AddLine(order.Id, order.Version + 1, order.Lines[0].Product.Id, Quantity.Create(2)));
    }

    [Fact]
    public Task A_line_of_no_items_is_refused_on_the_form() =>
        Test.FormShows<OrderCreateInput>(m => m.Lines[0].Quantity, 0, "Enter 1 or more.");

    [Fact]
    public Task A_short_post_code_is_refused_on_the_form() =>
        Test.FormShows<OrderCreateInput>(m => m.ShipTo.PostCode, "1", "A post code is 3 to 10 characters.");

    // An order of one anvil, placed as a shopper places one; the anvil is made by an admin, as the app's roles ask.
    private static async Task<Order> Placed()
    {
        User.SignIn("admin", Role.Admin);
        var anvil = (await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3))).Id;

        User.SignIn("shopper");
        return await Order.Create(
            CustomerEmail.Create("ann@example.com"), ShippingAddress.Create("1 Main Street", "Springfield", "12345"), null,
            [new OrderLineSpec(anvil, Quantity.Create(1))]);
    }
}
```

`Placed()` makes what an order needs the way the app does — the product first, through `Product.Create` as an admin,
then the order through `Order.Create` — with the values written out, and `m.Lines[0].Quantity` adds the row the form
does not have yet ([test data](../testing.md#test-data-written-out-through-the-apps-own-entries)).

## Verify

- `/orders` renders, and a new order with two lines persists in the same `app.db` as the products.
- A post code of one character is refused under *Post code* as you leave it; an order with no lines is refused under
  its lines.
- Edit an order: change one line's quantity, add a line, remove another and *Save* — one save writes all three. Ship
  it, and the same edit is refused with *This order has already shipped.*
- Ship an order, then press *Delete* in its editor: it says *A shipped order stays on the books.* instead of asking.
- Signed in as a second, non-admin account, `/products` shows no *New product* and no *Edit*.
- `dotnet test` passes.

**Learn more:** [domain modelling](../domain.md) · [children](../domain.md#children) ·
[authentication](../authentication.md) · [testing the domain](../testing.md#testing-the-domain)

Next → **[Chapter 4: Background jobs](04-background-jobs.md)**
