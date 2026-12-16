# Chapter 2 — Your first feature

> **Goal:** go from an empty app to a working, database-backed **Products** catalog — list, add, edit, delete —
> persisted in SQLite, and proved by tests that run on SQLite in memory.
> **You'll write:** a vertical slice under `Features/Products/` — an aggregate, its list and the two dialogs over it — its tests under
> `Shop.Tests/Features/Products/`, then run `rask db add`.

This chapter sets the pattern every later feature repeats — **aggregate → page → tests → migrate**. Do it once here
and the rest of the tutorial is variations on it.

There is one way to write a feature in Rask, and this chapter is it:

- **The business is the aggregate.** What a product *is* and what may happen to it is one class. There is no
  service layer, no repository and no hand-written form model.
- **Its properties are value objects or typed ids.** A name is a `ProductName`, a price a `UnitPrice`; each says its
  own rule once, and every form, every save and every message reads it from there.
- **A write is one of its methods.** `Update`, `Discontinue`. Rask generates the entry that loads it, runs the method
  and saves it in one transaction.
- **A form calls the entry.** Its fields are the page's own members, and its submit is the visible call:
  `Ui.Form.OnSubmit(() => Product.Update(Id, Name!, Price!, Stock!))`. The value objects' rules reach the controls, and
  what the entry refuses is said under the field it names.

> **You don't name a database.** Chapter 1's `rask new` already wired one. Rask's own context,
> `RaskAppDbContext`, maps every aggregate you declare, so there is no context to edit when you add one, and
> an app keeps **one** database and one set of migrations however many features you add.

## 1. The aggregate

`Features/Products/Product.cs`:

```csharp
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

    public static Task<Product> Create(ProductName name, UnitPrice price, StockLevel stock) =>
        Create<Product>(() => new Product { Name = name, Price = price, Stock = stock });

    public void Update(ProductName name, UnitPrice price, StockLevel stock)
    {
        if (Discontinued && price != Price)
        {
            throw new KeepsItsPrice();
        }
        (Name, Price, Stock) = (name, price, stock);
    }

    public void Discontinue() => Discontinued = true;

    public void Picture(Attachment photo) => Photo = photo;
}

// A refusal is a type of its own: named for what happened, its sentence shown above the form.
public sealed class KeepsItsPrice : Conflict
{
    public override string Sentence => "A discontinued product keeps its last price.";
}
```

That is the whole feature's business code. Read it from the top.

**A typed id, in no lines.** Nothing declares `ProductId`: naming it as the key is enough, and Rask generates it — a
`ProductId` wrapping the `Guid` key, so an order line can hold a `ProductId` and the compiler will never let you hand it
an order's id by mistake. It comes complete — `ProductId.Create()`, `ProductId.Parse(…)`, its JSON and its route
value — and is converted to its `Guid` column. Declare it yourself only to key by an `int` or to document it
([strongly-typed ids](../domain.md#strongly-typed-ids)).

**Value objects, in one line each.** `ProductName` is a text of at most 200 characters, `UnitPrice` a number from 0
to a million with two decimal places, `StockLevel` a whole number of 0 or more. The base record (`Text`, `Number`,
`Integer`) *is* the rule: a `ProductName` that breaks it can't be made — `ProductName.Create("")` is refused with
*This field is required.* — so a `Product` can never hold one. The same declaration gives the column its length and
precision and the form's input its `maxlength`, `min` and `step`. Rask generates `Create`, `TryCreate` and
`CreateOptional` beside each ([value objects](../domain.md#value-objects)). Only a `bool` (`Discontinued`) and an
`enum` stay primitive.

**The aggregate.** `Aggregate<ProductId, …>` comes from [Rask.Data](../domain.md). An **aggregate** is the unit your
app loads, changes and saves as one. Deriving from it is all the mapping there is — no `DbSet`, no configuration
class, no registration. The key comes first, and every name after it is a **trait** the table opts into. Two things
need no trait:

- **`CreatedAt` / `UpdatedAt`** are declared as properties (`public Moment CreatedAt { get; }`, with no setter) and
  Rask stamps them when the row is added and on every save that changes it.
- **`Version`** is on every aggregate: a concurrency token bumped on every save. It is what stops two people editing the
  same product from silently overwriting each other — section 5 proves it.
- **`public new void Delete() => base.Delete();`** opens `Product.Delete(id, version)`, which removes the row. An aggregate
  whose rows must be kept declares `public Moment? ArchivedAt { get; }` instead and opens `Archive()` / `Restore()`,
  for `Product.Archive` and `Restore` ([archiving](../domain.md#archiving-archivedat)).

**A factory and three operations, named as Rails and Laravel name them.** No `partial`: Rask writes its entries beside
the class, as extension members:

- `Create` is the **opener** — a public static method that builds the product inside the base `Create<Product>(() => …)`.
  It is the entry itself, `await Product.Create(name, price, stock)`: it asks its rules, saves the product in one
  transaction and hands back the saved product.
- `Update` is the **main edit**, and being public gives it the entry `await Product.Update(id, version, name, price,
  stock)`, which loads the product at the version you read, runs the method and saves it in one transaction.
  Beside it is `Product.Update(id, name, price, stock)`, which loads the product as it now stands — the one a page's
  form calls with the id it shows. `Discontinue` and `Picture` are **steps** of their own, and get entries the same way
  ([operations](../domain.md#operations-what-the-aggregate-does), [CRUD names](../domain.md#crud-names-create-update-delete)).

**A refusal is a type.** `throw new KeepsItsPrice()` is how a method says no: `KeepsItsPrice` derives `Conflict`
(namespace `Rask`, a 409 to an API caller) and says its `Sentence`. The whole operation is rolled back, and the
sentence stands at the top of whatever form called it
([refusing an operation](../domain.md#refusing-an-operation-a-conflict-of-its-own)). A test asserts the type, so it
reads as what happened. A value that is wrong on its own — a price below zero — is the value object's rule instead,
shown under its field.

**A file the product holds.** `Attachment? Photo` is a file stored with the row — the bytes in the app's file
storage, written in the save's transaction, and let go when it is replaced. `Picture` is an ordinary operation that
takes one ([file storage](../file-storage.md#a-file-the-aggregate-holds-attachment)).

Two rules shape the class, and the build enforces both:

- **Setters are `private set`.** A public setter on an aggregate is a build error
  ([RASK084](../diagnostics.md#rask084)): state changes only through its own methods.
- **No constructor.** The implicit one is what EF Core builds rows with. Creation is the factory's.

**Reading needs nothing more.** The build generates a **read face** beside the aggregate —
`Product.Where(…)`, `Product.OrderBy(…)`, `Product.Count()` — whose rows are `ProductRead`: the aggregate's columns
and its value objects as themselves (`Name` is the `ProductName`, `Price` the `UnitPrice`; `.Value` is what one holds),
no behaviour, nothing to save. Each read opens its own database context and disposes it before it returns, so it is
safe to call straight from a page, which lives as long as the browser keeps its socket open. See [the read face](../data.md#reading-the-read-face).

## 2. The pages

`Features/Products/ProductsPage.cs` — the list:

```csharp
using Microsoft.EntityFrameworkCore;

namespace Shop.Features.Products;

[Route("/products")]
public sealed partial class ProductsPage : Component
{
    private const int PageSize = 20;

    // Which page is on screen and what it is sorted by. The table draws these; it sorts and pages nothing itself.
    private Listing _listing = new(Page: 1, SortBy: "name", Descending: false);

    // Read once and kept, and read again by itself after any Product save, because they read Product. The rows on
    // screen stay while the next page loads, so paging and sorting never flash an empty table.
    private Query<int> Count => Query(() => Product.Count());
    private Query<List<ProductRead>> Rows => Query(ct => Read(_listing, ct));

    protected override string? PageTitle => "Products";

    protected override Component? Render()
    {
        var count = Count;
        var rows = Rows;

        return
        [
            Div.Class("flex flex-wrap items-center gap-3")[
                Ui.Heading.Level(1).Xl[$"Products ({count.Data})"],
                Ui.Spacer,
                Ui.Button.Primary.Href(Routes.ProductCreate())["New product"]
            ],
            Ui.Table.Class("w-full")
                .Paginate(Ui.Pagination
                    .Paginator(new UiPaginator { Page = _listing.Page, PerPage = PageSize, Total = count.Data })
                    .OnPage(page => { _listing = _listing with { Page = page }; }))[
                Ui.TableColumns[
                    Sortable("name", "Name"),
                    Sortable("price", "Price", "w-32"),
                    Ui.TableColumn.Class("w-28")["Stock"],
                    Ui.TableColumn.Class("w-52")["Updated"],
                    Ui.TableColumn.Class("w-16")[""]
                ],
                Ui.TableRows[
                    (rows.Data ?? []).Select(p => Ui.TableRow.Key(p.Id)[
                        Ui.TableCell.Variant(Ui.TableCellVariant.Strong).Class("truncate")[p.Name],
                        Ui.TableCell[Format.Money(p.Price.Value)],
                        Ui.TableCell[p.Stock],
                        Ui.TableCell[p.UpdatedAt],
                        Ui.RowActions.Edit(Routes.ProductUpdate(p.Id)).Remove(() => Product.Delete(p.Id))
                    ])
                ]
            ]
        ];
    }

    // A heading the reader can sort by. A second click on the sorted one turns it round.
    private Component Sortable(string column, string label, string? width = null) =>
        Ui.TableColumn
            .Class(width)
            .Sortable()
            .Sorted(_listing.SortBy == column)
            .Direction(_listing.Descending ? SortDirection.Descending : SortDirection.Ascending)
            .OnSort(() => { _listing = new(1, column, _listing.SortBy == column && !_listing.Descending); })[label];

    private static Task<List<ProductRead>> Read(Listing at, CancellationToken ct)
    {
        var sorted = (at.SortBy, at.Descending) switch
        {
            ("price", false) => Product.OrderBy(p => p.Price),
            ("price", true) => Product.OrderByDescending(p => p.Price),
            (_, false) => Product.OrderBy(p => p.Name),
            (_, true) => Product.OrderByDescending(p => p.Name),
        };

        return sorted.Skip((at.Page - 1) * PageSize).Take(PageSize).AsQueryable().ToListAsync(ct);
    }

    private sealed record Listing(int Page, string SortBy, bool Descending);
}
```

`Features/Products/ProductCreate.cs` — a new product, in a flyout over the list:

```csharp
namespace Shop.Features.Products;

[Route("/products/create"), Over<ProductsPage>]
public sealed partial class ProductCreate : Component
{
    ProductName? Name;
    UnitPrice? Price;
    StockLevel? Stock;

    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Ui.Heading["New product"],
            Ui.Form.OnSubmit(Add)[
                Ui.Field.Bind(() => Name).Label("Name"),
                Ui.Field.Bind(() => Price).Label("Price").Description("What a customer pays, before tax."),
                Ui.Field.Bind(() => Stock).Label("In stock"),
                Ui.Button.Primary.Submit["Add"]
            ]
        ];

    async Task Add()
    {
        await Product.Create(Name!, Price!, Stock!);
        Toast.Success($"{Name!.Value} added.");
    }
}
```

`Features/Products/ProductUpdate.cs` — a stored product, read into the same members:

```csharp
namespace Shop.Features.Products;

[Route("/products/{Id}/update"), Over<ProductsPage>]
public sealed partial class ProductUpdate : Component
{
    public ProductId Id { get; set; }

    ProductName? Name;
    UnitPrice? Price;
    StockLevel? Stock;

    protected override async Task OnMount()
    {
        var product = await Product.Find(Id);
        (Name, Price, Stock) = (product.Name, product.Price, product.Stock);
    }

    protected override Component? Render() =>
        Ui.Dialog.Flyout()[
            Ui.Heading["Edit product"],
            Ui.Form.OnSubmit(Save)[
                Ui.Field.Bind(() => Name).Label("Name"),
                Ui.Field.Bind(() => Price).Label("Price").Description("What a customer pays, before tax."),
                Ui.Field.Bind(() => Stock).Label("In stock"),
                Ui.Button.Primary.Submit["Save"]
            ],
            Ui.Button.Danger.OnClick(Discontinue)["Discontinue"]
        ];

    async Task Save()
    {
        await Product.Update(Id, Name!, Price!, Stock!);
        Toast.Success($"{Name!.Value} saved.");
    }

    async Task Discontinue()
    {
        await Product.Discontinue(Id);
        Toast.Success($"{Name!.Value} is discontinued.");
    }
}
```

Three small pages do the whole of create, read, update and delete. Here is what each part is doing.

**The form is the page's.** `Ui.Form.OnSubmit(…)` is a plain form over the component that draws it: its fields are the
component's own members — `ProductName? Name`, `UnitPrice? Price`, `StockLevel? Stock` — and its submit is the call of
the entry, written where you can read it. There is no form model and nothing to map. Nothing in the page states a rule,
and every rule is there:

- **A value object brings its rules to the control.** The `ProductName` field is given `maxlength="200"`; the
  `UnitPrice` field `min="0"` and two decimals. What is typed is made through the value object as it arrives, and its
  refusal is said under the field. `Ui.Field.Bind` picks the control and puts the label, the description and the
  field's own message around it.
- **The entry decides on submit.** `Product.Update(Id, …)` loads the product, runs `Update` and saves it in one
  transaction. Its refusals land on the form: `KeepsItsPrice` at the top — *A discontinued product keeps its last
  price.* — and a value refused under the field bound to the member of its name, case aside (`name` under `Name`).
- **What the page says is written in it.** `Toast.Success(…)` after the call is the page's own sentence; the form says
  nothing of its own once the save went through.
- **The edit reads its record in `OnMount`.** `await Product.Find(Id)` loads the product, and an id no product has is
  the app's 404. Values set there are where the form starts, not an edit, so an untouched form asks nothing on leaving.
- **It asks before unsaved changes are lost.** Typing and then closing the flyout asks *Leave without saving?* first.

See [a form that writes](../forms.md#a-form-that-writes).

**The dialogs live over the list, at addresses of their own.** `[Over<ProductsPage>]` says which list is drawn under
the page, so `/products/create` and `/products/<id>/update` show the list with the flyout over it. `Routes.ProductCreate()`
and `Routes.ProductUpdate(p.Id)` write those addresses, keeping the list's sort and page; a link, a reload or Back opens
and closes the flyout. It closes by itself — the cross, Escape, a press outside, or a submit that went through — and
goes back to the list's address. A refused submit leaves it open, the refusal under its field. A row's *Delete*
(`.Remove(() => Product.Delete(p.Id))`) asks in the page's `Ui.Confirm` first, and shows the delete's refusal if there
is one. See [a dialog over its list](../ui-kit.md#a-dialog-over-its-list).

**The table sorts and pages in SQL.** [`Ui.Table`](../ui-kit.md#tables) is Flux's table, and it **sorts nothing
and pages nothing** itself: the page keeps which page is showing and what it is sorted by, and the query that reads
`_listing` reads that page — `OrderBy` becomes `ORDER BY` and `Skip`/`Take` become `LIMIT`/`OFFSET`, so the
database does the work however large the catalog grows. `Key(p.Id)` identifies each row when the page redraws.

**Nothing refreshes by hand.** Both reads are **queries**: members written `Query(…)`, keyed by what they read —
`_listing` for the rows, so a new page or sort is a new read. Once any `Product` save commits — an add, a change, a
delete, on this screen or anyone's — every open query that reads `Product` reads again, so the list behind a flyout
shows the save as the flyout closes. See [queries and commands](../query.md).

`PageTitle` is what the page is called: the `App` that `rask new` wrote puts *Products | Shop* in the browser's tab.

**The toasts and the question are already on the page.** `Toast.Success` is said in a toast, which the host draws for
every app that places no `Ui.Toast` of its own, and a delete asks in the `Ui.Confirm` that `rask new` mounted beside the
router in `Features/Shared/App.cs` (`Render() => [Router, Ui.Confirm]`), so every page can reach both.

## 3. Already registered

There's nothing to register. `RaskApp.Create(args)` in `Program.cs` turned the database on, and it reads where the
database is from `appsettings.json`:

```jsonc
"Rask": {
  "ConnectionStrings": {
    "App": "Data Source=app.db"
  }
}
```

What that one line did for this slice:

- It registered `RaskAppDbContext` **as a factory**, never one shared context: every read and every write makes its
  own short-lived context. It opens SQLite with the production pragmas (WAL, `busy_timeout`, `foreign_keys`), so the
  writers of later chapters — jobs, mail, the outbox — share it without `database is locked`. A deploy overrides
  the connection string with `Rask__ConnectionStrings__App`.
- It pointed the model surface at that context, which is what lets `Product.Where(…)` and `Product.Update(…)` open a
  database with nothing injected.
- It added the interceptors that stamp times, bump versions, publish events and store attachments.

Nothing in the app injects that context: a page reads through the read face and writes through the aggregate's
own entries, one aggregate in one transaction ([the transaction boundary](../domain.md#the-transaction-boundary)).

## 4. Create the table

The code is ready, but `app.db` has no table for `Product` yet. EF Core **migrations** generate the schema from
your aggregates. `rask new` already created the first one — the batteries' tables — and `rask db` wraps the EF
tooling for every one after it:

```bash
rask db add AddProduct        # generate a migration for what changed in the model
```

`rask db add` writes into the `Migrations/` folder you commit alongside your code. There is no second command: the
app applies its pending migrations when it starts. Every time you change an aggregate later, it's the same:
`rask db add <Name>`, then (re)start the app.

## 5. Prove it

The rules are on the aggregate, so that is where they are tested — on a real database, but one that lives in memory
for one test. `Shop.Tests/Features/Products/ProductTests.cs`:

```csharp
using Shop.Features.Products;

namespace Shop.Tests.Features.Products;

public sealed class ProductTests
{
    [Fact]
    public async Task A_new_product_is_stored_with_what_it_was_given()
    {
        await using var database = await TestDatabase.Start();

        var made = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));

        var stored = await Product.Where(p => p.Id == made.Id).First();
        Assert.Equal("Anvil", stored.Name.Value);
        Assert.Equal(9.90m, stored.Price.Value);
    }

    [Fact]
    public async Task A_discontinued_product_keeps_its_price()
    {
        await using var database = await TestDatabase.Start();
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
        var product = await Anvil();

        var refusal = await Test.Concurrently(
            () => Product.Update(product.Id, product.Version, ProductName.Create("Sledge"), product.Price, product.Stock),
            () => Product.Update(product.Id, product.Version, ProductName.Create("Hammer"), product.Price, product.Stock));

        refusal.Whole();
    }

    // An anvil, made as the app makes one: through its generated entry, the values written out.
    private static Task<Product> Anvil() =>
        Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));
}
```

Each test is named as a sentence and shaped in three blocks — setup, action, checks — which the build holds you to
([RASK116](../diagnostics.md#rask116)). What each tool does:

- **`TestDatabase.Start()`** is a SQLite database in memory for this test alone, made from the app's own model, so a
  save runs exactly what it runs in production — the value objects' rules, the `KeepsItsPrice`, the interceptors, the
  version check. Tests run side by side, each on its own database. Nothing is mocked.
- **`Anvil()`** makes the product the test works on the way the app makes one — through `Product.Create`, the values
  written out — so the test runs into the same rules a page does.
- **`Assert.ThrowsAsync<KeepsItsPrice>(…)`** asserts the refusal by its type. **`Test.Refuses(…)`** asserts a value
  refused under a field, and `.Only("Price")` that it was refused under *Price* alone. The name is the place: the form
  says a refusal under the field bound to the member of that name, so `.Only("Name")` proves where the reader reads
  *Enter at most 200 characters.* — under the *Name* field.
- **`Test.Concurrently(…)`** starts two saves of the same version at the same moment and checks that exactly one
  went through and the other was refused — the version check, proved.

No call is handed a `CancellationToken`: inside a test, every Rask call that takes one and is given none uses the
test's own (xUnit's `TestContext.Current.CancellationToken`), so a test that is stopped stops its database work too.
See [testing the domain](../testing.md#testing-the-domain).

## 6. Run it

```bash
dotnet test        # the tests, on SQLite in memory
rask dev           # the app, on app.db
```

Browse to **`/products`**. You get a sortable, paged list with **New product**, a flyout over it for each row — its
details and *Discontinue* — and *Delete* in each row's menu. Create a product and refresh: it's still there, on disk in
`app.db`.

## Verify

- `Features/Products/` holds the aggregate and three pages — no configuration class, no form model, no service.
- `dotnet test` passes, and the app builds with no warnings.
- After `rask db add AddProduct` and a start, `/products` renders.
- Type `-1` as a price: the message appears under *Price*, and the form does not submit.
- Discontinue a product, then save a new price: *A discontinued product keeps its last price.* stands at the top of
  the form, and the flyout stays open.

> **Troubleshooting.** `rask db` can't find the project → `cd` into `Shop` first. `/products` fails with
> `no such table` → you skipped `rask db add AddProduct`, or the app was already running — restart it. The IDE can't
> find `Product.Update`, `Product.Find`, `Routes.ProductUpdate` or `Product.Where` → those are generated; build once and it catches up.

**Learn more:** [domain modelling](../domain.md) · [a form that writes](../forms.md#a-form-that-writes) ·
[testing the domain](../testing.md#testing-the-domain) · [tables](../ui-kit.md#tables) · [the `rask` CLI](../cli.md)

Next → **[Chapter 3: A second feature + locking it down](03-orders-and-auth.md)**
