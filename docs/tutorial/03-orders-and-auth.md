# Chapter 3 — A second feature, and locking it down

> **Goal:** add an **Orders** feature on the same database — an order with lines, a shipping address and an optional
> gift note — then say who may change the catalog.
> **You'll write:** a second slice under `Features/Orders/`, the roles on `Product`'s operations, and their tests.

## 1. An order, with its lines

The One Person Framework idea is *one* database for the whole product, so a second feature does **not** get a
second `DbContext`: `RaskAppDbContext` maps `Order` exactly as it maps `Product`.

An order is bigger than a product, and it shows the rest of the shapes a domain takes. `Features/Orders/Order.cs`:

```csharp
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

public sealed partial class Order : Aggregate<OrderId>
{
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public CustomerEmail Customer { get; private set; }

    public ShippingAddress ShipTo { get; private set; }

    public GiftNote? Gift { get; private set; }

    public OrderStatus Status { get; private set; }

    public TrackingNumber? Tracking { get; private set; }

    public HasMany<OrderLine> Lines { get; } = [];

    public static Task<Order> Create(CustomerEmail customer, ShippingAddress shipTo, GiftNote? gift, IReadOnlyList<OrderLineSpec> lines) => Create<Order>(() =>
    {
        var order = new Order { Customer = customer, ShipTo = shipTo, Gift = gift };
        order.Take(lines);
        return order;
    });

    public void Update(ShippingAddress shipTo, Change<GiftNote?> gift)
    {
        if (Status != OrderStatus.Placed)
        {
            throw new AlreadyShipped();
        }
        (ShipTo, Gift) = (shipTo, gift.Applied(Gift));
    }

    public void Ship(TrackingNumber tracking)
    {
        if (Status != OrderStatus.Placed)
        {
            throw new AlreadyShipped();
        }
        (Status, Tracking) = (OrderStatus.Shipped, tracking);
    }

    private void Take(IReadOnlyList<OrderLineSpec> lines)
    {
        if (lines.Count == 0)
        {
            throw new NoLines();
        }
        Lines.Add(lines.Select(OrderLine.For));
    }

#pragma warning disable S1144 // found by convention: every delete asks it
    protected override async IAsyncEnumerable<Problem> Deleting()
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
}
```

What is new since chapter 2:

- **A value object of several values.** `ShippingAddress` is a street, a city and a post code that only mean
  something together. It derives from `Value`, its members are columns on the order's row (`ShipTo_Street`,
  `ShipTo_City`, `ShipTo_PostCode`), and its own `Rules()` say what a valid one is. A member it may not lack is
  required under its own name, and `Problem.At(PostCode, …)` puts a message under the post code's field.
- **Kinds of text.** `CustomerEmail` derives from `Email`, a `Text` that also checks the address's form and tells a
  bound input it is an email. `Phone`, `Url`, `Password` and `Multiline` are its siblings
  ([kinds of text](../domain.md#kinds-of-text-email-phone-url-password-multiline-taxnumber-iban)).
- **Children: `HasMany<OrderLine> Lines { get; } = [];`.** The lines are entities inside the order — each has its own
  `OrderLineId`, and none stands on its own. `Lines.Add(…)` adds them as the order is placed, one per spec. They load
  and save with the order, so a change to a line bumps the order's `Version` ([children](../domain.md#children)).
  A whole list is written only by a generated `Update` (its rows name each child by `Id`); this `Update` is the
  order's own — it refuses a shipped order — so it changes the address and the note, and the lines stay as placed.
- **Another aggregate, by id.** A line holds a `BelongsTo<Product>`, never a `Product`: only the product's id, set from the
  spec's `ProductId` and read back as `line.Product.Id`. Each aggregate is loaded and saved on its own, so an order never
  drags a product along with it.
- **Keep, clear or set: `Change<GiftNote?>`.** `Update` takes the gift note as a `Change<T>`: `Change<GiftNote?>.Keep`
  leaves the note the order already has, `Set(note)` replaces it and `Clear` takes it away.
  `gift.Applied(Gift)` is the one line that does all three.
- **A rule about deleting: `Deleting()`.** An override of the aggregate base, asked by every delete. A shipped
  order stays; a row's *Delete* is refused with the reason
  ([what every save asks](../domain.md#what-every-save-asks)).
- **Refusals are types.** `AlreadyShipped` and `NoLines` derive `Conflict`; each says its sentence at the top of
  the form, and a test asserts it by its type.
- **An enum stays an enum.** `OrderStatus` is a column of its own, read and compared as it is.

`Ship` takes a `TrackingNumber`, so it is an operation of its own, with a form of its own.

## 2. The orders pages

`Features/Orders/OrdersPage.cs` is chapter 2's list:

```csharp
using Microsoft.AspNetCore.Authorization;

namespace Shop.Features.Orders;

[Authorize]
[Route("/orders")]
public sealed partial class OrdersPage : Component
{
    private Query<List<OrderRead>> Orders => Query(() => Order.OrderByDescending(o => o.CreatedAt).Take(50));

    protected override string? PageTitle => "Orders";

    protected override Component? Render()
    {
        var orders = Orders;

        return
        [
            Div.Class("flex flex-wrap items-center gap-3")[
                Ui.Heading.Level(1).Xl["Orders"],
                Ui.Spacer,
                Ui.Button.Primary.Href(Routes.OrderCreate())["New order"]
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
                        Ui.RowActions.Edit(Routes.OrderUpdate(o.Id)).Remove(() => Order.Delete(o.Id))
                    ])
                ]
            ]
        ];
    }
}
```

A new order, `Features/Orders/OrderCreate.cs` — a wide flyout, because an order has rows of its own:

```csharp
using Microsoft.AspNetCore.Authorization;
using Shop.Features.Products;

namespace Shop.Features.Orders;

[Authorize]
[Route("/orders/create"), Over<OrdersPage>]
public sealed partial class OrderCreate : Component
{
    CustomerEmail? Customer;
    ShippingAddress? ShipTo;
    GiftNote? Gift;
    List<LineRow> Lines = [new()];

    private Query<List<Ui.Choice<ProductId>>> Products => Query(async () =>
        (await Product.OrderBy(p => p.Name)).Select(p => new Ui.Choice<ProductId>(p.Id, p.Name.Value)).ToList());

    protected override Component? Render()
    {
        var products = Products.Data ?? [];

        return Ui.Dialog.Flyout().Wide()[
            Ui.Heading["New order"],
            Ui.Form.OnSubmit(Place)[
                Ui.Field.Bind(() => Customer).Label("Customer's email"),
                Ui.Input.Bind(() => ShipTo!.Street).Label("Street"),
                Ui.Input.Bind(() => ShipTo!.City).Label("City"),
                Ui.Input.Bind(() => ShipTo!.PostCode).Label("Post code"),
                Ui.Field.Bind(() => Gift).Label("Gift note"),
                Ui.Table[
                    Ui.TableColumns[Ui.TableColumn["Product"], Ui.TableColumn.Class("w-28")["Quantity"], Ui.TableColumn.End[""]],
                    Ui.TableRows[Lines.Select(row => Ui.TableRow.Key(row)[
                        Ui.TableCell[Ui.Select.Bind(() => row.Product).Choices(products), Ui.Error.For(() => row.Product)],
                        Ui.TableCell[Ui.Input.Bind(() => row.Quantity), Ui.Error.For(() => row.Quantity)],
                        Ui.TableCell.End[Ui.Button.Ghost.Sm.OnClick(() => Lines.Remove(row))["Remove"]]
                    ])]
                ],
                Ui.Button.Sm.OnClick(() => Lines.Add(new()))["Add a line"],
                Ui.Button.Primary.Submit["Place the order"]
            ]
        ];
    }

    async Task Place()
    {
        var order = await Order.Create(Customer!, ShipTo!, Gift, Lines.Select(l => new OrderLineSpec(l.Product, l.Quantity!)).ToList());
        Toast.Success($"Order for {order.Customer.Value} placed.");
    }

    // One line of the new order, as the form holds it.
    private sealed class LineRow
    {
        public ProductId Product { get; set; }

        public Quantity? Quantity { get; set; }
    }
}
```

An order as it stands, `Features/Orders/OrderUpdate.cs`:

```csharp
using Microsoft.AspNetCore.Authorization;

namespace Shop.Features.Orders;

[Authorize]
[Route("/orders/{Id}/update"), Over<OrdersPage>]
public sealed partial class OrderUpdate : Component
{
    public OrderId Id { get; set; }

    ShippingAddress? ShipTo;
    GiftNote? Gift;

    protected override async Task OnMount()
    {
        var order = await Order.Find(Id);
        (ShipTo, Gift) = (order.ShipTo, order.Gift);
    }

    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Ui.Heading["Edit order"],
            Ui.Form.OnSubmit(Save)[
                Ui.Input.Bind(() => ShipTo!.Street).Label("Street"),
                Ui.Input.Bind(() => ShipTo!.City).Label("City"),
                Ui.Input.Bind(() => ShipTo!.PostCode).Label("Post code"),
                Ui.Field.Bind(() => Gift).Label("Gift note"),
                Ui.Button.Primary.Submit["Save"]
            ],
            Ui.Button.Href(Routes.OrderShip(Id))["Ship it…"]
        ];

    async Task Save()
    {
        await Order.Update(Id, ShipTo!, Gift is null ? Change<GiftNote?>.Clear : Change<GiftNote?>.Set(Gift));
        Toast.Success("Order saved.");
    }
}
```

And shipping it, `Features/Orders/OrderShip.cs` — an operation of its own, at an address named after it:

```csharp
using Microsoft.AspNetCore.Authorization;

namespace Shop.Features.Orders;

[Authorize]
[Route("/orders/{Id}/ship"), Over<OrdersPage>]
public sealed partial class OrderShip : Component
{
    public OrderId Id { get; set; }

    TrackingNumber? Tracking;

    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Ui.Heading["Ship the order"],
            Ui.Form.OnSubmit(Ship)[
                Ui.Field.Bind(() => Tracking).Label("Tracking number"),
                Ui.Button.Primary.Submit["Ship it"]
            ]
        ];

    async Task Ship()
    {
        await Order.Ship(Id, Tracking!);
        Toast.Success("Order shipped.");
    }
}
```

- **A value object of several values.** `ShipTo!.Street`, `ShipTo!.City` and `ShipTo!.PostCode` are one value
  object's members, bound a member at a time through a draft the form keeps. It is made through
  `ShippingAddress.Create` once all three are there, so its `Rules()` refuse under `ShipTo.PostCode`, and `ShipTo` is
  set only when the whole address is valid.
- **Rows.** `Lines` is a `List<LineRow>` field, a row per line of the new order. `Lines.Add(new())` adds one and
  `Lines.Remove(row)` takes it away; the submit maps the rows to what `Create` takes,
  `Lines.Select(l => new OrderLineSpec(…)).ToList()`. A refusal of a line is shown under its row — `Lines[1].Quantity`
  under the second row's quantity — and `Key(row)` keeps each row's control as the rows before it are removed.
- **A picker.** `Ui.Select.Bind(() => row.Product).Choices(products)` is a searchable list of every product, in the
  reader's alphabet. A `Ui.Choice<ProductId>` pairs an id with the words shown for it. A typed id with no `?` shows
  nothing until one is picked, and is refused as required when left so.
- **Keep, clear or set, from the form.** The gift note's field starts with the note the order holds; the submit hands
  `Update` a `Set` of what the field holds, or a `Clear` when it was emptied.
- **One operation, one page.** `Update` and `Ship` are two operations, so they are two forms on two pages over the list:
  `/orders/<id>/update` and `/orders/<id>/ship`. Each saves, says so in a toast and closes back to the list.
- **The read face keeps the value objects.** On `OrderRead` the address is the `ShippingAddress` itself — `o.ShipTo.City`,
  read from its own column — and `o.Customer` the `CustomerEmail`; a cell shows either as it is, and a moment such as
  `o.CreatedAt` on the wall clock of `Clock.Zone`. Reach for `.Value` only where an API wants the bare value, as the
  picker's words do: `p.Name.Value`.

`[Authorize]` on the pages sends an anonymous visitor to `/login`: staff take orders here.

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

public sealed class Product : Aggregate<ProductId>
{
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public ProductName Name { get; private set; }

    public UnitPrice Price { get; private set; }

    public StockLevel Stock { get; private set; }

    public bool Discontinued { get; private set; }

    public Attachment? Photo { get; private set; }

    [Authorize(Roles = "admin")]
    public static Task<Product> Create(ProductName name, UnitPrice price, StockLevel stock) =>
        Create<Product>(() => new Product { Name = name, Price = price, Stock = stock });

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

    // Who may delete a product: there is no method of the delete's own, so the hook a delete asks carries it.
    [Authorize(Roles = "admin")]
    protected override IAsyncEnumerable<Problem> Deleting() => AsyncEnumerable.Empty<Problem>();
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
  `Product.New(…)` — is not asked it. The delete has no method of its own, so the attribute goes on `Deleting()`, the hook every delete asks. Said
  once on the class instead, it would close every write of a product — a `Save()` included, which a later chapter's
  handler needs open.
- **`Authorize<Product>("Create")[…]`** draws what is inside only for someone that write would let through — the very
  rule the write asks, so what a page offers and what it refuses never disagree. A form the reader may not submit is
  still drawn; its submit is refused with a `Forbidden`, so a page hides what it should not offer.

In `ProductsPage`, the *New product* button and each row's *Edit* follow the roles. The button becomes:

```csharp
Authorize<Product>("Create")[Ui.Button.Primary.Href(Routes.ProductCreate())["New product"]]
```

(the opener is a public static method, so it is named by its name), and the row's last cell — an empty cell for a reader who may
not edit:

```csharp
Authorize<Product>(nameof(Product.Update)).Forbidden[Ui.TableCell][Ui.RowActions.Edit(Routes.ProductUpdate(p.Id)).Remove(() => Product.Delete(p.Id))]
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
            () => Product.Update(product.Id, product.Version with { Value = product.Version.Value + 1 }, product.Name, UnitPrice.Create(5m), product.Stock));
    }

    [Fact]
    public void A_price_below_zero_is_refused()
    {
        var refusal = Test.Refuses(() => UnitPrice.Create(-1m, "Price"));

        refusal.Only("Price");
    }

    [Fact]
    public void A_name_longer_than_200_characters_is_refused()
    {
        var refusal = Test.Refuses(() => ProductName.Create(new string('x', 201), "Name"));

        refusal.Only("Name");
    }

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

        await Assert.ThrowsAsync<InUse>(() => Order.Delete(order.Id, order.Version with { Value = order.Version.Value + 1 }));
    }

    [Fact]
    public void A_line_of_no_items_is_refused()
    {
        var refusal = Test.Refuses(() => Quantity.Create(0, "Lines[0].Quantity"));

        refusal.Only("Lines[0].Quantity");
    }

    [Fact]
    public void A_short_post_code_is_refused_under_the_post_code()
    {
        var refusal = Test.Refuses(() => ShippingAddress.Create("1 Main Street", "Springfield", "1", "ShipTo"));

        refusal.Only("ShipTo.PostCode");
    }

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
then the order through `Order.Create` — with the values written out
([test data](../testing.md#test-data-written-out-through-the-apps-own-entries)). The two value tests name the place the
form says each refusal: `Lines[0].Quantity` under the first row's quantity, `ShipTo.PostCode` under the post code.

## Verify

- `/orders` renders, and a new order with two lines persists in the same `app.db` as the products.
- A post code of one character is refused under *Post code*; an order with no lines says *An order has at least one
  line.* at the top of the form.
- Ship an order, then press *Delete* in its row's menu: it says *A shipped order stays on the books.*
- Signed in as a second, non-admin account, `/products` shows no *New product* and no *Edit*.
- `dotnet test` passes.

**Learn more:** [domain modelling](../domain.md) · [children](../domain.md#children) ·
[authentication](../authentication.md) · [testing the domain](../testing.md#testing-the-domain)

Next → **[Chapter 4: Background jobs](04-background-jobs.md)**
