# Rask.Data — storage: queries, conventions and the database

> **In practice:** [Tutorial Ch 2](tutorial/02-first-feature.md) · recipe [add a feature to an existing database](recipes.md#add-a-feature-to-an-existing-database) · [cheat sheet](cheatsheet.md).
> **The rest of Rask.Data:** [domain modelling — aggregates, entities, value objects, operations](domain.md) · [writing many rows](data-writes.md).

`Rask.Data` is a layer over **Entity Framework Core** with one goal: **you declare aggregates, and that is
all**. No `DbContext` class, no `DbSet` property, no `IEntityTypeConfiguration`, no registration, and
no context injected into a page that reads a row. The aggregates themselves — their value objects, children and
operations — are [domain modelling](domain.md); this page is the storage side: how a query reads them, how they map
to tables, and how one model runs on SQLite, SQL Server and PostgreSQL alike.

**Why two faces and not one.** An aggregate is a consistency boundary, and it holds another aggregate's *id*
and never a navigation to it — that is what stops a write crossing a boundary by accident, and
[RASK087](diagnostics.md#rask087) enforces it. A query that reached across a boundary from the write side
would be that border failing. So reading moves to a generated **read face** — columns and value objects, no behaviour, not in
the write context — which carries the navigations the aggregate is not allowed to have. **The border is on
the write side only; the read side has none.**

> Included in [`Rask.Server`](../README.md), so there is nothing to install. It is **on**; an app that does without it says so:
>
> ```csharp
> app.Configure(c => c.Data.Off());
> ```

## Code written for one database

An app's code names what it means, and Rask writes it for the database the app runs on. There is no SQL in an app
and no provider API — the same model, the same queries and the same tests run on SQLite, SQL Server and PostgreSQL:

| Say | Not | Where |
|---|---|---|
| nothing — a bare `OrderBy(x => x.Name)` is in the app's language; `x.Name.Loosely().Contains(typed)` for a search | `EF.Functions.Collate`, `UseCollation` | [app-wide model rules](#app-wide-model-rules-one-iraskmodel) |
| the value object's `Scale`/`MaxLength` (`Number(Value, Scale: 9)`), or `HasPrecision` | a store type written in SQL | [decimals](#decimals-what-each-database-keeps) |
| `.Covering(x => x.Amount)` | `IncludeProperties` | [an index that answers the query by itself](#an-index-that-answers-the-query-by-itself) |
| `b.Computed(…)`, a property initializer (`= Clock.Now.UtcDateTime`), `b.StoredDefault(…)`, `HasIndex(…).Where(x => …)` | `HasComputedColumnSql`, `HasDefaultValueSql`, `HasFilter` | [computed columns, defaults and filtered indexes](#computed-columns-defaults-and-filtered-indexes-in-c) |
| `end - start` | `EF.Functions.DateDiff*` | [how long between two dates](#how-long-between-two-dates-in-a-query) |
| `Unique`, `OnDelete(…)` with a message | catching a driver's `SqlException` | [unique values](#unique-values) |
| `Db.Lock(name)`, `X.Where(…).ForUpdate()`, `LockRead.ForUpdate` | `sp_getapplock`, `UPDLOCK`, `FOR UPDATE` | [Db.Lock](#one-holder-at-a-time-across-hosts-dblock), [rows read for update](#rows-read-for-update-forupdate), [LockedBy](domain.md#a-row-closed-by-its-parent-lockedby) |
| a LINQ query, a change through the aggregate | `FromSql`, `ExecuteSql*`, `SqlQuery` | [the read face](#reading-the-read-face), [operations](domain.md#operations-what-the-aggregate-does) |

Code only one database understands is [RASK177](diagnostics.md#rask177) — a suggestion, a warning under
`<RaskStrict>`; raw SQL is [RASK209](diagnostics.md#rask209), and a new migration's `Sql(…)`
[RASK213](diagnostics.md#rask213), both errors under `<RaskStrict>` — and what Rask writes instead is proven the same on all three by [the conformance
suite](#the-conformance-suite). So an app's tests run on SQLite in memory and mean what they say on the server
production runs on ([testing a model](domain.md#testing-a-model)). The one place an app names its database is the
call that selects the provider — `UseRaskDatabase(sp)` reads it from `Rask:Database:Provider` — and a migration,
which is written for the database it migrates.

## Reading: the read face

There are three doors on the aggregate type, one per need:

| To… | Write | You get |
|---|---|---|
| show one, many, or joined | `Product.Where(…)`, `Product.OrderBy(…)`, … | rows of `ProductRead` — the read face |
| change one | `Product.Find(id)` → its methods → `product.Save()` | the aggregate itself |
| fill an edit form | `Form.For(Product.Update, id)` | the fields `Update` takes, read off the stored product |

**Why two types.** `Product.Where(…)` answers rows of the read face, `ProductRead`, while `Product.Find(id)` answers the
aggregate, `Product` — because reading and writing are two jobs. A read only shows, so it gets plain rows: no behaviour,
nothing EF Core has to track, and joins across any border. A write goes through the aggregate, the one place its rules
and invariants live, so a change can only be made where it is checked — there is no `Reprice` on a `ProductRead` to
call by mistake.

A query is called on `Product`, but its rows are the generated **read face**, `ProductRead` — its columns, its
value objects as themselves, and navigations, no behaviour:

```csharp
await Product.All;
await Product.Where(p => p.Active).OrderBy(p => p.Name);
await Product.Where(p => p.Price.Amount > 10).OrderByDescending(p => p.Price.Amount).Skip(20).Take(20);
await Product.OrderBy(p => p.Name).Select(p => p.Name);   // reads one column
await Product.Single(id);                                 // by id — throws NotFound naming the id when there is no such row
await Product.SingleOrDefault(id);                        // …or null instead
await Product.Where(p => p.Name.Contains(typed));         // a Text searched as itself: the column's LIKE, no .Value
await Product.Where(p => p.Active).WithArchived();        // archived rows too (see below)
await Product.First(p => p.Name == "Anvil");
await Product.SingleOrDefault(p => p.Name == "Anvil");    // null for none, throws for two
await Product.Count(p => p.Active);
await Product.Any();
await Product.Search("red anvil").Take(20);               // full-text, best match first
await foreach (var p in Product.AsAsyncEnumerable()) { }
```

**One row by its id** is `Product.Single(id)` and `Product.SingleOrDefault(id)` — on the read face of every aggregate,
and of every child keyed by an `Id`, taking that type's own id (`DriverId`, not `DriverId?`). `Single(id)` throws
`NotFound` as `Find(id)` does ("No such product.", the id in the log), `SingleOrDefault(id)` answers null; both read
through the tenant in flight and without archived rows, so another tenant's id is no row. `Find(id)` stays the load of the
aggregate for a change. A filter by the id written out — `Product.Where(p => p.Id == id).First()`,
`(await Product.Where(p => p.Id == id)).SingleOrDefault()` — is [RASK299](diagnostics.md#rask299), whose Fix all
writes the call.

**A `Text` searches as itself.** `Contains`, `StartsWith` and `EndsWith` are the value object's own, character by
character in C#, and in a query the column's `LIKE` by its collation — `d.Name.Contains(typed)` is the same SQL as
`d.Name.Value.Contains(typed)`; case and accents aside is still `d.Name.Value.Loosely().Contains(typed)`. A value
object of one value orders as itself: `OrderBy(d => d.Name)`. The `.Value` between is
[RASK301](diagnostics.md#rask301), with a Fix all.

`First`, `FirstOrDefault`, `Single` and `SingleOrDefault` pick rows as they do in LINQ and EF Core: `First` and
`Single` hand back a non-nullable row, while the `…OrDefault` forms return `null` for "nothing matched". Where LINQ
throws `InvalidOperationException` for no row, Rask throws its `NotFound`, which it answers by itself
([not there](lifecycle.md#not-there-notfound)) — so no `catch` is written, and a `catch (InvalidOperationException)`
around one is RASK298. `Single` and `SingleOrDefault` still throw `InvalidOperationException` when two rows matched. Pick
`FirstOrDefault` wherever a missing row is an outcome your code handles — a stale id in a URL, a job whose row was
deleted since it was queued.

These are C# 14 static extension members, which is why nothing has to be declared or derived from a second
base. A member declared on the aggregate itself always wins, so your own static `Where` would be untouched.

**Keep few models per namespace.** Each model's queries are an extension block in the model's own namespace. For a
static call on a model type — `Product.Where(…)`, `Product.Query(…)` — today's C# compiler infers the generic member
of *every* such block in scope before it drops the ones that are not `Product`'s, and a LINQ lambda nested in another
multiplies that by the models again ([dotnet/roslyn#86684](https://github.com/dotnet/roslyn/issues/86684)). A handful
of models per feature namespace costs nothing; a few hundred in one namespace made a single nested query take minutes
to compile. If you cannot split the namespace, write the type argument of a generic call
(`Product.Query<List<string>>(…)`) and keep an inner LINQ chain in a method of its own instead of a nested lambda.

### A picker's rows: `X.Choice`, `X.Choices`, `X.ChoicePage`

A select over another table — a company, a driver, a vehicle — asks the read face for its rows, and every app used to
write the same three helpers for it: the row the form holds, a page of rows for what was typed, and how many there are.
The read face of every aggregate of the app has them, and so does every child entity keyed by an `Id` — a shooter's
pistol, a supply's part — read, as every read of a child is, [through its parent's tenant](multi-tenancy.md#a-child-belongs-to-its-roots-tenant)
and archiving (a battery package's own tables, built `RaskReadFacesOnly`, do not — nothing picks a stored file or a
queued job, and Rask.Storage must not reference Rask.Core):

```csharp
await Company.Choice(id, c => c.Name);                          // ChoiceRow<int>? — null for no row, or another tenant's
await Company.ChoicePage(c => c.Name, typed, skip: 0, take: 50, picked: [held]);
IChoiceSource<int> companies = Company.Choices(c => c.Name, c => c.City);    // the text, and a muted line under it
IChoiceSource<int> pistols = Pistol.Choices(p => p.Serial);    // a child's: only those under the tenant's shooters
await Company.Where(c => c.Active).Choices(c => c.Id, c => c.Name).Page(typed, 0, 50);  // any query of a read face
```

- **The page** is the rows whose text — or detail — holds what was typed, case and accents aside (`Loosely()`, where
  the provider has the collation: `UseRaskSqlite`, `UseRaskSqlServer`, `UseRaskPostgres`; case aside elsewhere), in
  the app's language's order ([text in the app's language](#app-wide-model-rules-one-iraskmodel)), then by id, so
  the pages follow on and no row is on two. `Total` is how many the search finds; it is read only when the page
  cannot say it. `Picked` names the rows the picker holds whether or not they are on this page, in the order given.
- **Through the tenant in flight**, as every read is, and without the [archived](#archived-rows) rows — except the one a picker holds (`Choice(id)`, `Picked` name it whatever became of it): an id of another tenant's row — a post, a
  stale link — is answered with nothing, by `Choice` and in `Picked`. So `Choice(id) is null` is also the check that
  an id is one the reader may pick; a save asks the same of every reference it sets
  ([multi-tenancy.md](multi-tenancy.md#a-reference-names-a-row-of-the-same-tenant)).
- **`IChoiceSource<TKey>`** (namespace `Rask`, in the `Rask` package) is what a picker reads: `Page(typed, skip, take,
  picked)` → `ChoiceRowPage<TKey>` (`Rows`, `Total`, `Picked`) and `Find(id)` → `ChoiceRow<TKey>?` (`Id`, `Text`,
  `Detail`). The read face's is one; a source of your own — rows worked out in C#, another service — implements the
  same two members, and `Question` when what it filters by can change between renders: a value of that filter, taken as
  the source is built, which a picker compares render to render to ask again once it differs. The read face's
  says it by itself — its query and every value the query's lambdas close over (`ids` in `t => ids.Contains(t.Id)`).
- The text and the detail run in the database, so they are columns and what SQL can make of them
  (`c.Code + " " + c.Name`). Words only C# can write — a date formatted for the reader — are a page you read yourself.

### What the read face is

One is generated for **every mapped entity**, children included — the read side has no borders, so a part is
queryable on its own even though it is only writable through its root.

It is a different type from the aggregate on purpose: `Product.Where(…)` answers `ProductRead` rows to show, and
`Product.Find(id)` answers the `Product` to change — reads get plain untracked rows, writes go through the one type
that checks them.

**A read face is generated into the assembly that DECLARES the aggregate**, the same as the writes and
the forms over them. Your own aggregates have one, and so do the aggregates a Rask package declares —
`Session.Where(…)` and `Passkey.Where(…)` are [Rask.Auth's](authentication.md). A package can ask for the read faces
*alone* with `<RaskReadFacesOnly>true</RaskReadFacesOnly>`, which is what those two do: they are mapped by
`modelBuilder.AddRaskAuth()` rather than by the registry, and nothing should be able to create a passkey
from a form.

| On the aggregate | On the read face |
|---|---|
| `string Name` | `string Name` — unchanged |
| `Money Price` (a value object of several values) | `Money Price` — **kept as itself**, on its `Price_Amount` and `Price_Currency` columns |
| `Plate Plate`, `Litres? Litres`, `FuelingMoment Moment` (a [one-value value object](domain.md#value-objects)) | the same type, nullable as declared — **kept as itself**, on its one column |
| `OrderStatus Status` (enum) | `OrderStatus Status` — one column, unchanged |
| `Guid CustomerId` | `Guid CustomerId`, **and** `CustomerRead Customer` — the navigation, inferred |
| `ProductId? ProductId` (a [typed id](domain.md#strongly-typed-ids) some entity is keyed by) | `ProductId? ProductId` — **kept typed**, nullable as declared, with its `ProductRead? Product` navigation |
| `BelongsTo<Vehicle>? Vehicle` ([another aggregate](domain.md#another-aggregate-belongsto)) | `VehicleId? VehicleId` — its column — and `VehicleRead? Vehicle`, named by the declaration, never guessed |
| `IReadOnlyCollection<OrderLine> Lines` | `IReadOnlyList<OrderLineRead> Lines` |
| *another aggregate's* `Guid OrderId`, on `Invoice` | `IReadOnlyList<InvoiceRead> Invoices` — the rows that point here, [below](#the-rows-that-point-here) |
| `HasOne<FileContent> Content`, `BelongsToThrough<Tank, TankPistol> Tank` ([the one row that belongs here](#the-one-row-that-belongs-here-hasone-and-belongstothrough)) | `FileContentRead? Content`, `TankRead? Tank` — one navigation each, read through its path |
| `bool IsShipped => …` (an expression-bodied getter) | the same getter — no column behind it; a query reads its body ([below](#a-getter-in-a-query-is-its-body)) |
| `[NotMapped] string Display` | *dropped* |
| every method, every domain event | *dropped* — there is nothing here to change or save |

**A navigation compares with an id, as the aggregate's `BelongsTo` does.** `Transaction.Where(t => t.Provider == id)`
is the reference's own column — the same SQL as `t.ProviderId == id`, no join — and `!=`, `== null` and the id first
(`id == t.Provider`) alike; a
navigation reached through another row (`f.Pistol.Tank == tankId`) compares that row's `Id` through the join. It works
for every face keyed by an id of a value type — a typed id over a `Guid`, a number or a string, a bare `Guid` or `int`
(not a bare `string` key, where `== null` would name two comparisons). `t.Provider == default` is the [RASK308](diagnostics.md#rask308) error:
no row is `== null`. In memory the loaded row is compared, so an
unloaded navigation is no row. `t.ProviderId == id` keeps working; [RASK300](diagnostics.md#rask300) offers the
navigation's word.

**The face holds what the aggregate holds; the columns are untouched.** `Price` is the same complex property on the
same `Price_Amount` and `Price_Currency` columns, `Plate` the same converted column, so no migration is involved in any of
this. A value object kept whole as JSON (`b.Json(…)`) is its JSON column. A
[`Password` or `Secret`](domain.md#passwords-and-secrets-password-and-secret) is left out.

A query reads a value object where the aggregate would: compared whole, ordered, or by what it holds, and every one of
these runs in the database, on SQLite, SQL Server and PostgreSQL alike:

```csharp
await Vehicle.Where(v => v.Plate == plate);                       // compared as the value object
await Fueling.OrderByDescending(f => f.Moment).Take(20);          // ordered by its column
await Fueling.Where(f => f.Moment.Day == today);                  // the moment's day, on the wall clock
await Product.Where(p => p.Price.Amount > 10 && p.Price.Currency == "EUR");
await Driver.Where(d => d.Name.StartsWith("Ko"));                 // a Text's own search: its column's LIKE
await Driver.Choices(d => d.Name);                                // a picker's words: the text the value holds
```

Show one through `Format` or a `Ui.TableCell.For(() => row.Moment)` — a moment on the wall clock of `Clock.Zone`, a day,
a number with its scale, a text as its text — and reach for `.Value` only where a protocol needs the bare value.

**The navigations are inferred from the ids**, which is what gives the read side its freedom: you write the
DDD-correct id on the aggregate and the join appears on the read face, having declared nothing. A relationship you
*did* declare in `Configure` is followed instead — [configured relationships win](#configured-relationships-win).

| Property on the aggregate | Target | Navigation |
|---|---|---|
| `Guid CustomerId` + a `Customer : Aggregate<Guid>` | exact name match | `Customer` |
| `Guid? ShippedByUserId` + a `User : Aggregate<Guid>` | name *ends with* an aggregate's name | `ShippedByUser` (nullable) |
| `int? SumSupplyId` on `Supply` itself | name *ends with* its own aggregate's name | `SumSupply` (nullable) — a join to another row of the same table |
| `Guid PistolId` + a `Pistol : Entity<Guid>` held by another aggregate | a child, for a name no aggregate takes | `Pistol` — read side only; the write side still holds just the id |
| `string VirtualTankId` + a `VirtualTank` child of `Tank` | exact child name, though it also *ends with* the aggregate `Tank` | `VirtualTank` — an exact name beats a suffix |
| `ProductId ProductId` + a `Product : Aggregate<ProductId>` | exact name match, typed key | `Product` — and the column stays a `ProductId` |
| `Guid CustomerId`, no `Customer` aggregate or child | none | none — an ordinary `Guid` column |
| `int CustomerId` + a `Customer : Aggregate<Guid>` | name matches, key type does not | none, **and [RASK089](diagnostics.md#rask089)** |
| `Guid CustomerId` where two aggregates end in `Customer` | ambiguous | none, **and [RASK089](diagnostics.md#rask089)** |

The first rule that matches wins, in this order: an aggregate's **exact** name, a child's **exact** name, the
longest aggregate name it **ends with**, the longest child name it **ends with**.

The navigation is named after the **property**, not the target, so two references to the same aggregate never
collide. (`CategoryId` on `Category` — the exact name of its own type — stays a plain column: it reads as the row's own id.) And it is the one thing the write model cannot do, so this is the join you came for:

```csharp
await Order
    .Where(o => o.Customer.Country == "HU"
             && o.ShippedByUser!.Name == "ada"
             && o.Total.Amount > 100
             && o.Lines.Any(l => l.Product.Sku == "ANVIL"))
    .OrderByDescending(o => o.ShippedAt)
    .Select(o => new { o.Reference, Customer = o.Customer.Name, o.Total });
```

Four aggregates in one statement, from a write model that holds nothing but ids. An id may name another
aggregate's **child** too — `Fueling.Where(f => f.Pistol.TankId == tank)` reaches the pistol under its pump — and
the child is filtered by its root's tenant like any other read.

### A getter in a query is its body

An expression-bodied getter on an aggregate or a child is usable in every query, and Rask writes its **body** into the
SQL — in `Where`, `OrderBy`, `Select`, a sum, inside a nested lambda and through a navigation, and a getter reading
another getter inlines both:

```csharp
public sealed class Fueling : Aggregate<int>
{
    public bool Counts => MergedParentId == null && State == FuelingState.Normal;
    public Litres Quantity => new(Parts.Sum(part => part.Quantity.Value));
    public bool IsFiled => Filings.Any(f => f.UnfiledAt == null);
    …
}

await Fueling.Where(f => f.Counts && f.IsFiled).OrderBy(f => f.Quantity);   // the comparisons, an EXISTS, a correlated SUM
await Fueling.Where(f => f.Quantity.Value > 100m);                          // the number the sum holds
await db.Fuelings.Where(f => f.Counts).ExecuteDeleteAsync();                // the entity's own queries too
b.HasIndex(f => f.Plate).IsUnique("…").Where(f => f.Counts);                // and a filtered index's filter
```

- **The read face carries the getter**, computed in C# from the row's columns as the aggregate computes it — a getter
  over children counts what the row holds, so read one that sums or tests children in the query, where it is SQL.
- **A getter is never a column**: nothing to `Ignore`, no migration. One made of a value object of one value
  (`new(…)`) is read as that value — its `.Value`, a comparison with it and an order by it are the number's.
- **What a body may say** is what a query can: the row's members and its children's, constants, operators, `?:`,
  `??`, LINQ with expression lambdas, and methods of .NET, EF Core and Rask. A method of the app, a field, a pattern,
  `?.`, a block lambda or a block-bodied getter is reported where the query reads the getter —
  [RASK297](diagnostics.md#rask297) — and such a getter is left off the read face. `[NotMapped]` keeps a getter to C#.
- A getter of a `BelongsTo<T>` is no getter of this kind: it is a reference, mapped as [`BelongsTo`](domain.md#another-aggregate-belongsto) maps one.

### Configured relationships win

A relationship your entity's own `Configure` declares is followed as written: the navigation points at the
`HasOne<T>()` you named, on the `HasForeignKey` you gave, and the id's name is never guessed at — the name rules above
apply only to an id nothing is configured on. (Laravel's `belongsTo(Category::class, 'fk')` and Rails'
`belongs_to :x, class_name:, foreign_key:` work the same way.)

```csharp
public sealed class Product : Aggregate<int>, IBelongsTo<Tenant>
{
    public int? ProductCategoryId { get; private set; }
    public int? ForeignTaxProductCategoryId { get; private set; }

    public static void Configure(EntityTypeBuilder<Product> b) =>
        b.HasOne<ForeignTaxCategory>().WithMany().HasForeignKey(p => p.ForeignTaxProductCategoryId);
}

public sealed partial class ProviderCountry : Entity<(int TransactionTypeId, Country)>
{
    public int TransactionTypeId { get; private set; }   // the legacy column the provider's id kept
    public string VatNumber { get; private set; } = "";

    public static void Configure(EntityTypeBuilder<ProviderCountry> b) =>
        b.HasOne<Provider>().WithMany().HasForeignKey(c => c.TransactionTypeId);
}
```

| Configured | Navigation | The rows that point here |
|---|---|---|
| `ForeignTaxProductCategoryId` → `ForeignTaxCategory` | `ProductRead.ForeignTaxProductCategory` (`ForeignTaxCategoryRead?`) — named by the id, which ends in the target's last word | `ForeignTaxCategoryRead.Products` |
| `ProductCategoryId`, nothing configured | `ProductRead.ProductCategory` — inferred, as before | `ProductCategoryRead.Products` |
| `TransactionTypeId` → `Provider` | `ProviderCountryRead.Provider` — named by the target, the id says nothing of it | `ProviderRead.ProviderCountries` |
| `PayeeId` and `AuditorId` → `Payee` | `Payee` and `Auditor` — an id that names itself keeps its name, and a second one to the same target is named by its id | `PayeeRead.Payrolls`, `PayeeRead.PayrollsAuditor` |

```csharp
await Provider.Where(p => p.Id == id)
    .Select(p => p.ProviderCountries.Where(c => c.CountryId == hungary).Select(c => c.VatNumber).First());
```

A relationship configured from the other end — `b.HasMany<ProviderCountry>().WithOne().HasForeignKey(…)` in
`Provider.Configure` — counts the same. The one a root holds its children by —
`b.HasMany(c => c.Countries).WithOne().HasForeignKey(row => row.ForeignTaxProductCategoryId)` — is the child's way back to the root (`row.ForeignTaxCategory`),
on that column, and gives it no second navigation. One joined on a `HasPrincipalKey`, or on several columns, gets no navigation
(the read face joins on the target's key) and no guess either. When every name a configured navigation could take is
already a column, a collection or another relationship's navigation, the build stops with
[RASK112](diagnostics.md#rask112). Only `Configure` is read: a relationship set up in `OnModelCreating` or an
`IEntityTypeConfiguration` is not seen, and its id falls back to the name rules.

### The rows that point here

Every navigation the read face infers also works backwards: the **target** gets a collection of the rows that point
at it. A distribution moves fuel from one fueling to another, and holds nothing but their ids:

```csharp
public sealed partial class Distribution : Aggregate<string>
{
    public static Task<Distribution> Create(CreateRequest r) => Create<Distribution>(r);
    public new void Delete() => base.Delete();

    public string FromFuelingId { get; private set; } = "";
    public string ToFuelingId { get; private set; } = "";
    public decimal Quantity { get; private set; }
}
```

`DistributionRead` gets `FromFueling` and `ToFueling`, as above, and `FuelingRead` gets the other end of each:

```csharp
await Fueling
    .Where(f => !f.DistributionsFrom.Any())
    .OrderBy(f => f.Quantity + f.DistributionsTo.Sum(d => d.Quantity));
```

That is one statement: `NOT EXISTS` for the `Any`, a correlated `SUM` for the sort. The same goes for `Count`,
`Select` and a `GroupBy` whose rows the collection filters, on SQLite, SQL Server and PostgreSQL alike.

| Id on the referencing entity | Collection on the target's read face |
|---|---|
| `Distribution.FromFuelingId` | `FuelingRead.DistributionsFrom` — the plural of the referencing type, then the id's words before the target's name |
| `Distribution.ToFuelingId` | `FuelingRead.DistributionsTo` — two ids to one target are two collections |
| `Distribution.FuelingId` | `FuelingRead.Distributions` — nothing before the name, nothing after the plural |
| `SupplyPart.VirtualTankId`, a child of `Tank` | `VirtualTankRead.SupplyParts` — a child target gets one too, by the same rules |
| `ReportColumnTotal.ReportColumnColumnId`, configured to `CatalogColumn` | `CatalogColumnRead.ReportColumnTotals` — named by the id, which ends in the target's last word, so nothing is added |
| `ReportColumnTotal.TotalColumnId`, configured to `CatalogColumn` too | `CatalogColumnRead.ReportColumnTotalsTotal` — the name above is taken, so it adds its own words |

**Two ids that would give one target the same name** are told apart rather than dropped: the first in source order
(by type, then by `Configure`'s order) keeps it, and each other one adds its own words — those before the words it
shares with the target's name (`TotalColumn` and `CatalogColumn` share `Column`, leaving `Total`), or its id without
`Id` when it shares all of them (`TransactionTypeId` to a `Provider`, named `Provider`, adds `TransactionType`).
A name of EF's own, `WithMany("TotalOf")`, cannot be given instead: EF refuses a navigation with no CLR property
behind it, and an aggregate holds ids, not navigations.

The collection is an `IReadOnlyList<DistributionRead>`, and it exists exactly when the navigation it mirrors does,
inferred by the same rules. **Its rows go through their own filters**: an archived distribution is not in it, and
when the referencing aggregate says `IBelongsTo<Tenant>`, only the current tenant's rows are, even if the target is shared by
every tenant. The target keeps its own filters too, so another tenant's fueling and the rows pointing at it never
appear. A name the target's face already uses — a column, a navigation, a child collection — or one that two ids
would both claim with no words of their own to tell them apart gets no collection and a
[RASK108](diagnostics.md#rask108) warning;
the forward navigation is still there. `Include(f => f.DistributionsTo)` loads one with each row. `ThenInclude` continues an `Include` with a navigation of what it loaded:
`Fueling.Include(f => f.DistributionsTo).ThenInclude(d => d.FromFueling)`.

### The one row that belongs here: `HasOne` and `BelongsToThrough`

The words that say how another row relates to this one read as Rails' and Laravel's do:

| Rails | Laravel | Rask | The other row |
|---|---|---|---|
| `belongs_to :vehicle` | `belongsTo(Vehicle::class)` | `public BelongsTo<Vehicle>? Vehicle { get; private set; }` | this row holds its id ([domain.md](domain.md#another-aggregate-belongsto)) |
| `has_many :lines` | `hasMany(Line::class)` | `public HasMany<OrderLine> Lines { get; } = [];` | children, or another aggregate's rows that belong here ([domain.md](domain.md#relationships-hasmany-belongsto-and-hasone)) |
| `has_one :content` | `hasOne(Content::class)` | `public HasOne<TransactionFileContent> Content { get; }` | the one child inside this aggregate whose reference names this one |
| `belongs_to_through :tank, through: :tank_pistol` (the `belongs_to_through` gem) | `belongsToThrough(Tank::class, TankPistol::class)` ([staudenmeir/belongs-to-through](https://github.com/staudenmeir/belongs-to-through)) | `public BelongsToThrough<Tank, TankPistol> Tank { get; }` | another aggregate's row, reached read-only through a link entity |

The first word names the aggregate boundary: `Has…` is inside this aggregate (owned), `BelongsTo…` reaches across to
another one — `BelongsTo<X>` through a key this row holds, `BelongsToThrough<X, Via>` read-only through a link.

```csharp
public sealed class TransactionFile : Aggregate<TransactionFileId> { public HasOne<TransactionFileContent> Content { get; } }   // Eszaf
public sealed class Pistol : Entity<PistolId> { public BelongsToThrough<Tank, TankPistol> Tank { get; } }                         // TA

PistolRead? pistol = await Pistol.Where(p => p.Id == id).Include(p => p.Tank).FirstOrDefault();
var name = pistol?.Tank?.Name;
await Fueling.Where(f => f.Pistol.Tank!.Name == "T1");
await TransactionFile.Where(f => f.Content == null).Select(f => f.Name);
```

**It is read, never written.** Either is declared `{ get; }` — no initializer, no setter (a setter is
[RASK302](diagnostics.md#rask302)) — holds nothing and maps no column; a save writes nothing of it. The link stays with
whoever owns it — the content's own `BelongsTo<TransactionFile>`, the tank's `TankPistol` rows — and changes there.

**The path:**

- **`HasOne<X>`** — the key sits on the other side: `X` holds a reference to this entity that a unique index covers
  alone (`b.HasIndex(c => c.File).IsUnique()`, `[Index(nameof(FileId), IsUnique = true)]`, or the dependent end of a
  one-to-one), so one row at most names it. None, or two, is [RASK302](diagnostics.md#rask302).
- **`BelongsToThrough<X, Via>`** — the second type argument names the link: `Via` holds a reference to this entity and one
  to `X`, or is a child of `X` (`TankPistol` is the tank's). Nothing is inferred and nothing is configured; a `Via` with
  no such pair of references, or two, is RASK302.

**On the read face it is one nullable navigation**, `PistolRead.Tank` a `TankRead?`. `Include(p => p.Tank)` loads it
(and `ThenInclude` goes on from it); in a `Where`, `Select` or `OrderBy` — through another navigation (`f.Pistol.Tank`)
or in a nested lambda too — it is the join it stands for, in SQL, on SQLite, SQL Server and PostgreSQL alike. It is
read through the rows that point here (`TransactionFileRead.TransactionFileContents`, `PistolRead.TankPistols`), which
stay on the face.

### By id: a row, or the aggregate

To *show* one, it is the narrowest query; to *change* one, `Find` it:

```csharp
ProductRead? row = await Product.SingleOrDefault(id);
Product product = await Product.Find(id);   // whole, children loaded — NotFound when none: a page shows the not-found page
Product? maybe = await Product.FindOrDefault(id);   // null when none
```

`Find` is a filtered query by key, not EF Core's `Find` — which **bypasses query filters** and would return an
archived row that `Where` hides. Both spellings agree: an archived or another tenant's row is not there —
`FirstOrDefault()`/`FindOrDefault(id)` return `null`, and `First()`/`Find(id)` throw `NotFound`, which Rask
answers by itself ([not there](lifecycle.md#not-there-notfound)): the app's not-found page and a 404 for a
page, a 404 problem for an endpoint, and nothing for a handler — the row is gone, the page stays. No `catch` is written.

**Every read is untracked, and every read opens and disposes its own context.** Composing holds nothing
open: the terminal call opens a context, runs, and disposes it before it returns — so this is a complete
statement anywhere, including a component's `OnMount`:

```csharp
protected override async Task OnMount() =>
    _products = await Product.Where(p => p.Active).OrderBy(p => p.Name);
```

That is the shape a live page needs, not a default to tune. A Rask page lives as long as the browser
keeps its socket open, and a `DbContext` is neither thread-safe nor meant to accumulate a session's worth
of entities — so nothing here holds one between calls, and there is no `AsTracking()` to ask for one.
Most reads are rendered and never written back anyway, and tracking them would cost a graph walk and an
identity-map entry to buy nothing.

**The consequence is now in the type system.** A `ProductRead` has no behaviour and is not in the write
context, so there is nothing on it to change and nothing that could save it. A change goes back through
the aggregate — [an operation's entry](domain.md#an-operation-run-as-one-write), [`Find` and
`Save`](domain.md#find-change-save) or [a write on the type](domain.md#crud-names-create-update-delete) — and each loads
the aggregate it is about to change.

For a shape this does not wrap — a group-by, a join, an aggregate — `Query` hands you the live
`IQueryable` inside a managed context:

```csharp
var byMonth = await Product.Query((q, ct) =>
    q.GroupBy(p => p.CreatedAt.Day.Month)
     .Select(g => new { Month = g.Key, Total = g.Sum(p => p.Price.Amount) })
     .ToListAsync(ct));
```

### Archived rows

A table whose class declares [`public Moment? ArchivedAt { get; }`](domain.md#archiving-archivedat) has an `ArchivedAt` column, and an archived row is out
of the way: left out of every read of the read face — `Where`, `Select`, `All`, a total, a read by id — and of every
picker (`Choices`, `ChoicePage`), so nothing new can pick it.

```csharp
await Lorry.Where(l => l.Plate.StartsWith("ABC"));              // in use only
await Lorry.Where(l => l.Plate.StartsWith("ABC")).Archived();   // archived only
await Lorry.Where(l => l.Plate.StartsWith("ABC")).Archived(showArchived);   // a list filter's switch: only archived, or only in use
await Lorry.Where(l => l.Plate.StartsWith("ABC")).WithArchived();           // both (what IgnoreQueryFilters() means)
```

What still sees an archived row:

- **A navigation from another row**: an old fueling still names the lorry it was made for, archived since.
- **A picker's held value**: `Choice(id)` and `page.Picked` name the row a form holds whatever became of it; the page
  offers only the rows in use.
- **The aggregate's own load** — `X.Find`, an editor — so an archived row can be read and
  [restored](domain.md#archiving-archivedat); a write to it is refused with `Archived`, `Restore` aside.

It is **not an EF Core query filter**, deliberately: a filter on a navigation's target would drop the rows that
reference it. Rask applies it to the queries of the read face, not to the model.

### Rows read for update: `ForUpdate()`

A check and the write it guards — "is the month still open?", then a claim into it — need the rows to stay as they
were read until the write commits. `ForUpdate()` reads them under an update lock held to the end of the
`Db.Transaction` the read runs in, so a second writer of the same rows waits for the commit instead of reading what
the first is about to change:

```csharp
await Db.Transaction(async () =>
{
    var month = await Month.Where(m => m.Id == id).ForUpdate().Single();
    if (month.Closed) throw new MonthClosed();   // sealed class MonthClosed : Conflict { … Sentence => "The month is closed."; }
    await Claim.Into(id).Save();
});
```

- It is written in each database's own words: `WITH (UPDLOCK, HOLDLOCK)` on the query's first table on SQL Server,
  `FOR UPDATE OF` it on PostgreSQL, and as it is on SQLite, whose one writer serializes the transactions already.
  Every terminal reads under it — awaiting the query, `First`, `Single`, a `Select(…)` — and the rows of a table it
  joins (an `Include`) are not locked: lock them by a query of their own.
- **Outside a `Db.Transaction` it is refused** where it runs: the lock would end with the read and hold nothing.
- **A `Count()` or `Any()` of a locked query is refused** on every database — a lock is held on the rows a read
  hands back, and PostgreSQL holds none for an aggregate. Read the rows, and count them in memory.
- An operation that only needs its own aggregate's row locked says so where it is declared —
  `b.Operation(x => x.M, forUpdate: true)`, or `await id.Load(version, forUpdate: true)` ([operations](domain.md#operations-what-the-aggregate-does)).

**Code generic over the type** — one lock for four kinds of refund — has no read face to call it on, so the same step
is on any query of a set, `IQueryable<T>.ForUpdate()`:

```csharp
public static Task Lock<TRefund>(DbContext db, int id) where TRefund : class, IRefund =>
    db.Set<TRefund>().Where(r => r.Id == id).ForUpdate().ToListAsync();

await Db.Transaction(async () =>
{
    await using var db = await contexts.CreateDbContextAsync();
    await Lock<GasRefund>(db, id);
    …
});
```

It is the read face's lock, in the same words on each database, refused outside a `Db.Transaction` where it is called,
and a `Count`, `LongCount`, `Any` or `All` of it is refused as the query is compiled. It runs on a Rask context — a
`RaskDbContext`, or one built with `AddRaskData()`'s interceptors — which is what writes the lock; an app's own tags
(`TagWith`) before it are kept.

### A reusable query: a scope

A filter several pages share — Rails' `scope :in_stock`, Laravel's `#[Scope]` — is a static on the aggregate
that returns the query, unrun. `Product.Where(…)` returns a `ModelQuery<ProductRead>`, so that is the type:

```csharp
public sealed partial class Product : Aggregate<Guid>
{
    public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public string Name { get; private set; } = "";
    public int Stock { get; private set; }

    public static ModelQuery<ProductRead> InStock => Product.Where(p => p.Stock > 0);

    public static ModelQuery<ProductRead> NamedLike(string prefix) => Product.Where(p => p.Name.StartsWith(prefix));
}
```

It composes like any other query, and nothing runs until it is awaited:

```csharp
await Product.InStock.OrderBy(p => p.Name);
await Product.InStock.Where(p => p.Name != "Anvil").Take(10);
await Product.NamedLike("An").Count();
```

Call it through the type — `Product.Where(…)`, not a bare `Where(…)` — and one scope can start from another:
`InStock.Where(…)`. Every operator returns a new query, so a scope held in a static is never changed by
the caller who composes on it. It is a read: the rows are `ProductRead`, as for any other query.

### Lists: paging, sorting, filters, totals

A list page reads the same four things every time — the filters it was given, the order its address names, one page of
rows with how many there are, and a total under the table. A model query says each in one step, and every one runs in
the database:

```csharp
[QueryParam] public string? Name { get; set; }
[QueryParam] public DateOnly? From { get; set; }
[QueryParam] public SortDirection Dir { get; set; }
[QueryParam] public int? Page { get; set; }

var shown = Supplier.All
    .When(Name, (q, name) => q.Where(s => s.Name.Contains(name)))   // only when typed; trimmed
    .When(From, (q, from) => q.Where(s => s.Since >= from))               // only when set
    .OrderBy(s => s.Name, Dir);                                            // ?dir=descending runs backwards

RowPage<SupplierRead> page = await shown.Paginate(Page ?? 1, UiPaginator.DefaultPerPage);
decimal owed = await shown.Sum(s => s.Balance.Value);
IReadOnlyDictionary<int, string> names = await Company.ToDictionary(c => c.Id, c => c.Name.Value);
```

- **`Paginate(number, size)`** hands back a `RowPage<T>` (namespace `Rask`): `Rows`, `Total`, `Number` and `Size`. The rows
  are read in the query's order **and then by the row's key** — unless the order already ends with it — so rows that
  tie (two suppliers of one name) keep one place and no row is on two pages; a query with no order is read by its key.
  The page and the count are two short reads, and the count is skipped when the page can say it (a last page that is
  not full). A page below one is the first. It works after `Select` too: `Supplier.OrderBy(…).Select(s => new
  Row(s.Id, s.Name)).Paginate(1, 15)`. Draw the pager from it: `Ui.Pagination.Paginator(page)`, or the total alone with
  `Ui.Table.PageIn("page", page.Total)`.
- **`OrderBy(key, direction)`** and **`ThenBy(key, direction)`** take a `SortDirection` (`Ascending`, `Descending`) —
  the page's own `[QueryParam] SortDirection Dir`, which a table's [`SortIn`](ui-kit.md#a-list-page) writes into the
  address as `?dir=descending`; a word it does not know leaves the page its initializer.
- **`When(value, (q, v) => …)`** applies the step only when the value was given: a text that is null, empty or only
  spaces is not given, and one that is reaches the step trimmed; a `DateOnly?`, an `int?`, an enum or a value object
  that is null is not given. Every filter of a page's form is one line, with no `if` around it.
- **`ToDictionary(key, value)`** reads those two columns alone, into a lookup — for the names beside the ids of a
  report, without reading whole rows. Two rows of one key throw, as LINQ's does.
- **`Sum`, `Average`, `Min`, `Max`** of one column are SQL's `SUM`, `AVG`, `MIN` and `MAX`: a sum of no rows is 0, and
  the mean, least and greatest of no rows are `null`. A value object's number is its `.Value` — `f => f.Litres.Value`,
  read straight from its column; `Min` and `Max` take any value the database orders (a `DateOnly`, a `DateTime`). Like
  `Count`, they are refused on a query read `ForUpdate()`.

From Rails or Laravel:

| Rails (ActiveRecord) | Laravel (Eloquent) | Rask |
|---|---|---|
| `.page(n).per(15)` (kaminari) | `->paginate(15)` | `.Paginate(n, 15)` → `RowPage<T>` |
| `.order(name: dir)` | `->orderBy('name', $dir)` | `.OrderBy(s => s.Name, Dir)` |
| `.where(...) if params[:q].present?` | `->when($q, fn ($q, $v) => ...)` | `.When(Q, (q, v) => q.Where(…))` |
| `.pluck(:id, :name).to_h` | `->pluck('name', 'id')` | `.ToDictionary(c => c.Id, c => c.Name)` |
| `.sum(:total)`, `.maximum(:day)` | `->sum('total')`, `->max('day')` | `.Sum(o => o.Total.Value)`, `.Max(o => o.Day.Value)` |
| `.average(:x)`, `.minimum(:x)` | `->avg('x')`, `->min('x')` | `.Average(…)`, `.Min(…)` |
| `.left_joins(:orders).group(:id).count` | `->withCount('orders')` | `.Select(c => new { c.Name, Orders = c.Orders.Count })` — the read face's [collection of the rows that point here](#the-rows-that-point-here) |
| `.where(...).sum` through an association | `->withSum('orders', 'total')` | `.Select(c => new { c.Name, Owed = c.Orders.Sum(o => o.Total.Value) })` |
| `.includes(:lines).where(lines: …)` | `->with(['lines' => fn ($q) => $q->where(…)])` | `.Include(o => o.Lines.Where(l => l.Open))` — EF Core's filtered include |
| `.exists?` | `->exists()` | `.Any()` |

### Lists: FilterBetween, FilterIn, SortBy, Paginate

A list page with a dozen filters says each one in one step on the aggregate's own query — no store class of its own,
no `if` around a filter, no hand-made order switch. A `Filter…` step is the user's OPTIONAL filter: a value
the address left out — null, or an empty list — filters nothing, so the step needs no `if` around it. That is the
opposite of Rails' `where(id: [])` and Laravel's `whereIn('id', [])`, where an empty list matches no row; write
`.Where(f => ids.Contains(f.Id))` when an empty list must mean none:

```csharp
public enum FuelingSort { Moment, Driver, Vehicle, Quantity }

[QueryParam] public DateOnly? From { get; set; }
[QueryParam] public TimeOnly? FromTime { get; set; }
[QueryParam] public DateOnly? To { get; set; }
[QueryParam] public TimeOnly? ToTime { get; set; }
[QueryParam] public List<DriverId> Drivers { get; set; } = [];
[QueryParam] public FuelingSort Sort { get; set; }                          // the newest first unless the address says
[QueryParam] public SortDirection Dir { get; set; } = SortDirection.Descending;
[QueryParam] public int? Page { get; set; }

var listed = await Fueling
    .Where(f => f.State == FuelingState.Normal)                 // what only this app knows: plain LINQ
    .FilterBetween(f => f.Moment, From, FromTime, To, ToTime)
    .FilterIn(f => f.DriverId, Drivers)
    .SortBy(Sort, Dir,
        (FuelingSort.Moment, f => f.Moment),
        (FuelingSort.Driver, f => f.Driver!.Name),
        (FuelingSort.Vehicle, f => f.Vehicle!.Plate),
        (FuelingSort.Quantity, f => f.Quantity))
    .Paginate(Page ?? 1, 15, sum: f => f.Quantity.Value);       // RowPage<FuelingRead, decimal>

var drivers = await Fueling.All.Distinct(f => f.DriverId);    // the drivers a filter offers
```

- **`FilterBetween(when, from, to)`** and **`FilterBetween(when, from, fromTime, to, toTime)`** keep the rows whose moment falls on
  those days, both included — to the minute when a time is given — on the wall clock of `Clock.Zone`. A side left out
  is open; neither given filters nothing. It reads a `Moment` (kept as UTC or as the wall clock, `StoredTimes.Local`), a
  `Day` (the times are not asked) or a `DateOnly`; anything else is refused when the query is built. The two days of the
  year the clock changes are worked out on the wall clock, not by adding to an instant: the end is the wall clock's next
  minute, made an instant only then. On the night summer time ends, `02:00`–`02:59` holds both passes of the repeated
  hour (adding a minute to the instant of `02:59` would have ended the window inside it and lost the second pass); a
  window inside the hour skipped in spring holds nothing, one across it holds what the clock showed on either side, and
  that Sunday is 25 hours long, the spring one 23. A window that starts or ends inside the repeated hour starts at its
  first pass and ends after its second: one stretch of time cannot tell the two apart, so it misses neither.
- **`FilterIn(key, values)`** keeps the rows whose column is one of the values, an `IN` in the SQL (`= ANY` on PostgreSQL); no values (null or an
  empty list) filters nothing. A nullable column (`DriverId?`) takes a list of the plain values, and a row with none is
  not among them.
- **`SortBy(sort, dir, columns…)`** orders by the column the page's `Sort` names, the way its `Dir` says — one enum on
  both sides: the table's headings name the same members (`Ui.TableColumn.Sortable(FuelingSort.Driver)` under
  `Ui.Table.SortIn(Sort, Dir)`), and the address holds `?sort=driver&dir=ascending`. The order with nothing in the
  address is the page's initializers; a word the enum does not know — an old address, a typo — leaves the initializer
  too. Every member is given a column ([RASK245](diagnostics.md#rask245)). Then by the row's key, so rows that tie keep
  one place and no row is on two pages.
- **`Paginate(number, size, sum: …)`** is `Paginate` with the figure under the table: a `RowPage<T, TSum>` (a `RowPage<T>`, so the
  pager draws from it as before) whose `Sum` is the column's sum over every page — 0 for no rows. The count and the sum
  are one read, then the page is the second. `int`, `long`, `decimal` and `double` columns, a value object by its
  `.Value`.
- **A page past the last is the last page**, for every `Paginate`: an address kept from before a filter narrowed the list
  shows the rows that are there, not an empty table. Below one is the first.
- **`Distinct(key)`** is the values the column holds over the rows, each once (`SELECT DISTINCT`), a null left out:
  what a filter offers to choose from. It runs where the query does, so `Fueling.Where(…).Distinct(…)` offers only what
  those rows hold. Rails' `distinct.pluck(:driver_id)`, Laravel's `distinct()->pluck('driver_id')`. It is keyed: it
  reads that one column and hands back its values (an `IReadOnlySet<TKey>`), never rows — a model query has no
  parameterless `Distinct()` of rows, and LINQ's own on an `IQueryable` (`AsQueryable().Distinct()`) is untouched.

Each step reads the tenant filter and leaves out archived rows as any query does. `FilterBetween`, `FilterIn` and `SortBy` are on any
`IQueryable` too — `Product.AsQueryable()`, an EF Core set — as `ListQueryableExtensions`. On an EF Core set `SortBy`
ties by the key as well; on `AsQueryable()` it cannot see the key yet, so end the order yourself (`.ThenBy(p => p.Id)`).

### Handing a query to a component: `AsQueryable()`

A component that composes its own LINQ — sorting with `OrderBy`, paging with `Skip`/`Take`, counting with
`Count()` — wants a standard `IQueryable<T>`, not a query somebody has to run. `Product.AsQueryable()` is
that, and it holds no context either: **each time it is executed, a context is opened for that one execution
and disposed after it.** So it is safe to keep in a field for as long as the page lives:

```csharp
[Route("/products")]
public sealed partial class ProductsPage : Component
{
    private readonly IQueryable<ProductRead> _products = Product.Where(p => p.Price.Amount > 0).AsQueryable();
    private int _page = 1;

    protected override Component Render() =>
        Ui.Table.Paginate(Ui.Pagination
            .Paginator(new UiPaginator { Page = _page, PerPage = 25, Total = _products.Count() })
            .OnPage(page => { _page = page; }))[
            Ui.TableColumns[Ui.TableColumn["Product"], Ui.TableColumn.End["Price"]],
            Ui.TableRows[
                _products.OrderBy(p => p.Name).Skip((_page - 1) * 25).Take(25).ToList().Select(p => Ui.TableRow.Key(p.Id)[
                    Ui.TableCell[p.Name],
                    Ui.TableCell.End[p.Price]
                ])
            ]
        ];
}
```

A list spanning two aggregates is possible here, because the read face carries the navigation:
`OrderBy(o => o.Customer.Name)` needs nothing declared. Where there is no navigation — a bare id — another read
face can be used inside the LINQ as a lookup, and it runs as a subquery of the same SQL statement, its own
filters (tenant, archived rows) included:

```csharp
Vehicle.AsQueryable().OrderBy(v => VehicleGroup.AsQueryable()
    .Where(g => g.Id == v.VehicleGroupId).Select(g => g.Name).FirstOrDefault());
```

The same works inside a model query's own `Where`/`OrderBy`/`Select`. A lookup EF Core cannot translate throws
an `InvalidOperationException` naming the part it could not translate.

The sort becomes `ORDER BY` and the page becomes `LIMIT`/`OFFSET`, in the database — the table never reaches
memory, however large it is. A synchronous `Count()` and an awaited `ToListAsync()` both work against it;
each is its own short-lived context. The [tutorial's product list](tutorial/02-first-feature.md#2-the-page)
does the same through a query, so the read stays off the render and a write refreshes it.

**EF Core's own operators go on first.** `Include` and `AsSplitQuery` are EF Core
extension methods, and EF applies them only to its own query provider — called on the queryable
`AsQueryable()` returns, they do nothing, silently. Put them on the model query, before the hand-off:

```csharp
Product.Include(p => p.Reviews).AsQueryable();        // ✓ travels with the queryable
Product.WithArchived().AsQueryable();                 // ✓ archived rows too
Product.AsSplitQuery().AsQueryable();                 // ✓ travels too

Product.AsQueryable().Include(p => p.Reviews);        // ✗ compiles, loads no reviews
```

## The current user — `Current`

A read or a write on a model is a static call — `Product.Where(…)`, a `Product.Create(…)` factory — so there
is no constructor to inject the signed-in user into. `User.Current` and `Current` answer from anywhere instead,
with nothing injected:

```csharp
public sealed class Product : Aggregate<Guid>
{
    public string Name { get; private set; } = "";

    public BelongsTo<User> Owner { get; private set; }

    public static Product Create(string name) => new()
    {
        Name = name,
        Owner = User.Current!.Id,
    };
}
```

| Member | What it answers |
|---|---|
| `User.Current` | the signed-in user's own row — your `User`'s read face (`UserRead?`) — or `null` when the work is for nobody, once your user aggregate says `IUser` (below) |
| `User.Current?.Id` | the signed-in user's id, in your user's key — its typed id (`UserId`, as `rask new` writes it), a `Guid`, or its own number ([`int` / `long`](#an-app-whose-users-are-numbered)) |
| `Tenant.Current` | the tenant's own row, once your tenant aggregate says `ITenant` — see [your tenant row](multi-tenancy.md#your-tenant-row-tenantcurrent) |
| `Current.Principal` | the session's or request's `ClaimsPrincipal` — roles, email, any claim |
| `Current.Claim(type)` | the value of the principal's first `type` claim (`string?`), or `null` when it has none or nobody is signed in |
| `Current.IsInRole(role)` | whether the signed-in user holds `role`; `false` when nobody is signed in |
| `Current.UseUser(id)` | a scope that runs the work for `id` — a test, or a tool acting for a user |
| `Current.UsePrincipal(principal)` | a scope signed in as `principal` — its claims, roles, user and tenant answer everything above; a test with no session around it |

**Where it is set.** For a live session's work (rendering, event handlers), for every HTTP request (a minimal API,
a controller, a CQRS endpoint), and for a background job — which runs for the user who enqueued it, because the
job row records `UserId` and the runner re-enters it. Anywhere else (a hosted service's own loop, startup)
`User.Current` is `null`, and `User.Current!.Id` throws rather than let an anonymous write through looking like a
signed-in one.

**The user's own row is `User.Current`.** Say which aggregate is your user — `rask new`'s
`public sealed partial class User : Aggregate<UserId>, IUser` already does — and the build generates `User.Current` (its read face,
`UserRead?`) on that type — `Member.Current` for the one below:

```csharp
public sealed class Member : Aggregate<Guid>, IUser { … }   // an app that keeps its users itself

var greeting = $"Hello, {Member.Current!.DisplayName}";
```

It is looked up by the signed-in user's id and is not a query: the row is read as each request, live event and background
job starts, and held per user for the process (per database: two apps or test databases in one process never
share a row) — a save of the user drops it, and another server sees the change
within 60 seconds. A signed-in user whose row is gone throws rather than reading as nobody — a deleted user's
sign-in should end with them. It is read-only — to change the user, load the aggregate:
`var me = await User.Find(User.Current!.Id);`. Two aggregates that say `IUser` are
[RASK113](diagnostics.md#rask113).

Inside a component, inject `IUserProvider` as before — it also raises `Changed` so the UI re-renders on sign-in.
`Current` is for the code that has no constructor to inject into.

### An app whose users are numbered

Users keyed by an `int` or a `long` — an app that kept its own users table long before Rask — need no new line:
the key on the aggregate that says `IUser` is the declaration, and `User.Current?.Id` is that number.

```csharp
public sealed class User : Aggregate<int>, IBelongsTo<Tenant>, IUser { … }
```

| Member | With `User : Aggregate<int>, IUser` |
|---|---|
| `User.Current?.Id` | `int?` — the signed-in user's number, or `null` for nobody |
| `User.Current!.Id` | `int`, or a throw when nobody is signed in |
| `Current.UseUser(12)` | a scope that runs the work for user 12 |

Before, the number was read off the principal by hand; now it is the same `User.Current` every other app reads:

```csharp
// before
var me = int.Parse(Current.Principal!.FindFirst("id")!.Value);

// after
var me = User.Current!.Id;
```

**Set `ClaimTypes.NameIdentifier` to the user's number on every request** — `"12"`, written out — which is where
the user's row is found from, in a live session, an HTTP request and a background job alike. The framework's own
rows (a job's, a queued mail's, an outbox message's, a push subscription's) keep recording a `Guid`: the number
travels inside it by the same fixed rule as a [numbered tenant](multi-tenancy.md) — user 12 is
`00000000-0000-0000-0000-00000000000c` — so a job enqueued by user 12 runs as user 12 and no battery table changes.
An app whose users are `Guid`s keeps its `Guid` id, and reads a numeric claim as nobody. With Rask.Auth the numbered
user is the account itself — declared `partial`, signed in by Rask, the claim set for you
([a users table numbered by the store](authentication.md#a-users-table-numbered-by-the-store)).

`User.Current` reads the user's row across tenants: it is found by the user's own key, so an administrator working
in another tenant (`Tenant.Use(other)`) is still themselves, even when the users table says `IBelongsTo<Tenant>`.

The generated `Current.UseUser(12)` lives in the global namespace, which C# searches before the namespaces a file
imports — so it wins over Rask.Data's `Guid?` one wherever `using Rask.Data;` sits at the top of the file, the placement every
Rask template enforces. A `using` written *inside* a namespace is searched first, and binds the `Guid?` one.

## Multi-tenancy

One trait partitions a table by tenant. Opt-in, so a table that does not name it is one table for everybody:

```csharp
public sealed class Invoice : Aggregate<Guid>, IBelongsTo<Tenant> { public Moment CreatedAt { get; } }

var invoices = await Invoice.OrderByDescending(i => i.CreatedAt).Take(20);   // this tenant's
```

That gives the table a `TenantId` column, a query filter no read can compose away and an index over `TenantId`
when none of its own [starts with it](multi-tenancy.md#every-tenant-table-is-indexed-by-its-tenant). Its other
indexes are [what you write](multi-tenancy.md#an-index-is-what-you-write): a unique one is a value object that says [`Unique<Tenant>`](#unique-values) (`Unique`, with no tenant, is unique across every tenant, like a sign-in name),
and any other names `TenantId` or leaves it out as you write it. The column is a shadow one; an aggregate that reads its tenant declares
`public Guid? TenantId { get; private set; }` — or `int?` / `long?` where tenants are numbered, and the declared
type is then the column's; a table of an `int` or `long` tenant gets a numbered shadow column without declaring
one, and a declared `TenantId` must match it. The tenant is the signed-in user's — it rides on the principal as the `rask:tenant`
claim — or whatever a resolver you register returns (`services.AddRaskTenant(sp => …)`), asked once by a request
and [at every event by a live page](multi-tenancy.md#from-the-request-a-resolver), so the read above
filters with nothing passed to it and a page follows its user into the tenant they chose; `Tenant.Use(id)` and `Tenant.Across()` say otherwise explicitly.
A tenant-scoped read with no tenant **throws** rather than return nothing, no read of the app's lifts the
tenant filter but `Across("why")` (`IgnoreQueryFilters()` is a [test's alone](testing.md#testing-the-domain)), and a create stamps the tenant while an update refuses to move a row between tenants.
Only the ROOT says the tenant: an entity under it — at any depth — is
[read through its root](multi-tenancy.md#a-child-belongs-to-its-roots-tenant), an `EXISTS` up the path the
aggregate's own collections make, one per parent for a table two aggregates hold (`Driver.Chips`, `Vehicle.Chips`),
and keeps [a copy of the root's tenant](multi-tenancy.md#the-childs-copy-of-the-tenant) Rask stamps on every write.
`RaskAppDbContext` applies it; a context of your own calls `modelBuilder.ApplyRaskConventions(this)`.

Where the tenant comes from, administrators, what it means for jobs, mail, the outbox, the cache, file storage
and accounts, and how each provider behaves: **[Multi-tenancy](multi-tenancy.md)**.

## Mapping rules the conventions don't cover

What a member says of itself — a default — is its initializer, and a refusal's wording is Rask's own
([below](#defaults-in-the-initializer-sentences-from-the-names)); what makes it unique is its type, [`Unique`](#unique-values). The rest — an index over several members, a relationship
that is not a `BelongsTo`, a lock, an operation's roles — goes in a **static `Configure`** on the entity itself. No
interface, no separate class. (A length, a scale or a required column is not here: the
[value object](domain.md#value-objects) says it, and the column follows.)

```csharp
public sealed class Product : Aggregate<ProductId>
{
    public Sku Sku { get; private set; }                       // Sku says Unique: unique across every product
    public BelongsTo<Category> Category { get; private set; }

    public static void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.HasIndex(p => p.Category).Covering(p => p.Sku);
    }
}
```

**The key.** An entity is keyed by the `Id` it inherits. A `Guid`, or a typed id over one, is the application's —
made in the factory with `XId.Create()`, a time-ordered version-7 `Guid`, and Rask's recommended default
([choosing the key](domain.md#choosing-the-key-a-typed-id-over-a-guid)); an `int` or a `long`, or a typed id over one,
is the database's identity, produced on insert, unless `Configure` says `b.Property(x => x.Id).ValueGeneratedNever()`.

It runs **last** — after Rask's conventions — so it can extend them or overrule them, overruling
a query filter or dropping the concurrency token. It is optional; an entity without one is
mapped by convention. An index declared here is kept exactly as written — on a
[tenant-scoped](multi-tenancy.md#an-index-is-what-you-write) table too, which gets its tenant's own index only when
[none of its indexes starts with `TenantId`](multi-tenancy.md#every-tenant-table-is-indexed-by-its-tenant).

**Reference data in code.** A fixed set of values that ships with the app — fuel types, kinds, modules — is a
[`Code`](domain.md#a-fixed-set-in-code-code), not a table: its column is its stored value (`fuel_type_id` for a `Code`,
indexed, as a `BelongsTo` names it; a text column as long as its longest value for a `Code<string>`), with no foreign
key and no seed. `==`, `!=`, `Contains` and ordering by the code translate on every provider; a value the code no
longer declares reads as unknown rather than failing the read.

The method is matched by signature, so a near miss (an instance method, a private one, the wrong
builder type) is reported as [RASK072](diagnostics.md#rask072) rather than silently not called.

### Defaults in the initializer, sentences from the names

What a column says of itself goes where C# already says it: the property's initializer. `Configure` keeps only the
rare things (an index over several members, `HasData`, `Computed`, `Numbered`, an operation's roles):

```csharp
public sealed class Tank : Aggregate<TankId>, IBelongsTo<Partner>
{
    public TankCapacity Size { get; private set; } = TankCapacity.Create(10000);   // column DEFAULT 10000
    public DateTime OpenedAt { get; private set; } = Clock.Now.UtcDateTime;        // the database's own UTC clock
    public BelongsTo<Site> Site { get; private set; }
}
```

- **Unique is the member's type**: a `TankName` that says `Unique<Tenant>` of itself ([unique values](#unique-values))
  is the index over the member and `TenantId`, and a collision says a sentence made of the `[Display]` names ("Ilyen
  néven már létezik tartály." on `Name`, "Ilyen adószám már létezik: beszállító." on another member).
- **The initializer is the column's default**, when the database can say it: a constant, a value object's
  `Create(constants)` / `new VO(constants)`, an implicit conversion from a constant count, and `Clock.Now`
  (`= Clock.Now.UtcDateTime` for a `DateTime`, `= Clock.Now` for a `DateTimeOffset`), which is the database's own UTC
  clock. A migration that adds the column fills the existing rows with it, and a row another writer leaves it out of
  gets it. Rask itself always writes the entity's value.
- **C#'s own nothing needs none**: `0`, `false`, `""`, `null` and the enum value `0` give no default, nor does a value object made of them (`new("")`, `Label.Create(0)`).
- **Any other initializer is C#-only**: the entity starts with it, the column has no default, and the model generator
  says so with the info diagnostic [RASK304](diagnostics.md#rask304) ("An initializer the database cannot default to").
- **`b.StoredDefault(x => x.M, stored)` stays** for a default the value object refuses: the value as the column stores
  it, past the value object.
- **SQLite cannot add a column whose default is an expression** (the clock), so there a clock column must exist from
  the start; a migration that adds one to a table with rows needs the other two databases.
- **A refused delete needs nothing.** Rask's own sentence is the two types' names, the referring one read off the
  foreign key that refused: "A sofőr nem törölhető, mert menetlevél hivatkozik rá. Előbb törölje a rá hivatkozó tételeket, vagy állítsa át őket máshová." (`ValidationInUseBy`), in the
  app's language whoever reads it. A tenant refused by a table that belongs to it names that table's entity too. A delete
  refused by a table the model does not map says "This is still in use, so it cannot be deleted. Delete or change what refers to it first." (`ValidationInUse`).
- **A missing reference needs nothing**: "Nincs ilyen tartály." / "No such tank." (`ValidationNoSuch`).
- **A required `BelongsTo` refuses the delete of the row it names** (`NoAction`) with no line at all. A schema that has
  always said `RESTRICT` states it once: `c.DeleteBehavior(others: DeleteBehavior.Restrict)` — not
  `Reference(x => x.Y).OnDelete(DeleteBehavior.Restrict)` per entity.

A type's name is its `[DisplayName]` (or `[Display(Name = …)]`), a member's its `[Display(Name = …)]`, else the name in
words; these sentences are the only wording there is, so there is nothing to override. [RASK303](diagnostics.md#rask303)
flags a `Configure` line the initializer or these sentences already say (`b.Default`, `WhenReferenced`, `WhenMissing`
— the methods no longer exist), and its fix removes it (Fix all for the whole project).

### Names: Rask's own, in PostgreSQL's style

Rask names every table, column and constraint itself, the same way on SQLite, SQL Server and PostgreSQL — so a model
says nothing about names, and `ToTable`, `HasColumnName` and `HasDatabaseName` are for the name that is *not* Rask's:

| | Rask names it | e.g. |
|---|---|---|
| a table | its class in snake case, plural (Rails' plural, of the last word) | `Fueling` → `fuelings`, `DeliveryNote` → `delivery_notes`, `Company` → `companies`, `Person` → `people` |
| a column | its property in snake case, after the value objects and owned types holding it | `PistolId` → `pistol_id`, `Km.Start` → `km_start`, `Address.Street` → `address_street` |
| a primary key | `pk_{table}` | `pk_fuelings` |
| a foreign key | `fk_{table}_{columns}` | `fk_fuelings_pistol_id` |
| a unique index or alternate key | `uq_{table}_{columns}` | `uq_users_tenant_key_email` |
| an index | `ix_{table}_{columns}` | `ix_fuelings_created_at`, and the one every [tenant's aggregate](multi-tenancy.md#every-tenant-table-is-indexed-by-its-tenant) gets: `ix_supplies_tenant_id` |
| a check constraint the model declares unnamed | `ck_{table}_{name}` | `ck_bookings_ends_after_start` |
| an [`Exclusive`](#non-overlapping-ranges) range | `xc_{table}_{key columns}_{start column}` | `xc_bookings_room_id_starts_at` |
| a column default (SQL Server names it) | `df_{table}_{column}` | `df_jobs_awaited` |

- **The table is the class's, never the `DbSet`'s**: `public DbSet<Fueling> Tankolasok` still maps `fuelings`. A
  hierarchy in one table is named once, after its root, and its discriminator is `discriminator`; an owned type in a
  table of its own (`OwnsMany`) after its class (`legs`); a many-to-many's join table after EF Core's join type, its two
  classes in order (`vehicle_vehicle_categories`, columns `vehicle_categories_id`, `vehicles_id`); a shadow foreign key like any column
  (`pistol_id`). A JSON column is named, what is inside it keeps its JSON names.
- **The plural is Rails'**, as Laravel's is: `-y` after a consonant → `-ies`, `-s`/`-x`/`-ch`/`-sh`/`-ss` → `-es`,
  `-f`/`-fe` → `-ves`, `-sis` → `-ses`, `-um` → `-a`, a word already ending in `s` kept (`stored_file_bytes`), the
  irregulars (`person`, `child`, `man`, `woman`, `foot`, `tooth`, `goose`, `mouse`, `ox`, …) and the uncountables
  (`equipment`, `information`, `series`, `species`, `money`, …). It is built in — EF Core's own pluralizer is in its
  design-time package, and Humanizer would be every app's dependency for one method.
- **63 bytes at most, on every database** — PostgreSQL's limit, within SQL Server's 128 — so a model's names do not
  depend on where it runs: a longer name keeps what fits, then `_` and an 8-hex hash of the whole name
  (`ix_monthly_excise_duty_return_for_agricultural_diesel_1f3a9c0e`). Two long names stay apart.
- **Rask's own tables follow it too**: `jobs`, `recurring_job_states`, `outbox_messages`, `queued_mails`,
  `cache_entries`, `stored_files`, `stored_file_bytes`, `push_subscribers`, `auth_instance_claims`, `auth_sessions`,
  `auth_passkeys`, `log_entries` — and the app's own user class (`users`). EF Core's `__EFMigrationsHistory` stays EF
  Core's.
- **A name stated wins**: `ToTable`, `HasColumnName`, `HasDatabaseName`, `HasConstraintName`, `HasName`, `[Table]`,
  `[Column]`, `[Index(Name = …)]` in an entity's `Configure` keep exactly what they say — how an app moves over one
  table at a time. A name that *is* Rask's is a line saying nothing: [RASK192](diagnostics.md#rask192) points at it,
  and its quick fix (Fix all included) deletes it.
- **A plain `DbContext`** — one deriving from neither `RaskDbContext` nor `RaskAppDbContext`, and not calling
  `ModelRegistry.ApplyConventions` — keeps EF Core's names.

To name by another pattern, say it once in the app's [`IRaskModel`](#app-wide-model-rules-one-iraskmodel) — the same
three rules, which replace Rask's: `TableNames`, `ColumnNames` and `ConstraintNames`. Each one's argument carries
Rask's own name (`t.SnakeCasePlural`, `n.SnakeCase`, `n.Prefixed`) and EF Core's (`t.AsDeclared`, `n.AsDeclared`, a
`null` constraint name), so a rule can change one thing and keep the rest:

```csharp
c.TableNames(t => "app_" + t.SnakeCasePlural);                 // app_fuelings
c.ColumnNames(n => n.AsDeclared);                              // EF Core's PistolId, Km_Start
c.ConstraintNames(n => n.Kind == ConstraintKind.Index ? $"{n.Table}_{n.Joined}_idx" : n.Prefixed);
```

**Adopting one existing table as it is** — a table another tool made, under a Rask context — needs no API of its own:
name the table in its `Configure` (`b.ToTable("Fueling")`), and let the column and constraint rules ask for it. A
column's `n.Table` and a constraint's `n.Table` are the table as the database names it, so:

```csharp
c.ColumnNames(n => n.Table == "Fueling" ? n.AsDeclared : n.SnakeCase);    // PistolId there, pistol_id elsewhere
c.ConstraintNames(n => n.Table == "Fueling" ? null : n.Prefixed);         // PK_Fueling there, pk_pistols elsewhere
```

Every other table keeps Rask's names. A project that states `TableNames` or `ColumnNames` is held to its own rule by
[RASK192](diagnostics.md#rask192), and gets no constraint-name report.

### App-wide model rules: one `IRaskModel`

What holds for every table — a string length, a decimal's precision, how a constraint is named, what a delete does —
goes in **one class** implementing `IRaskModel`, the way Rails puts it in `ApplicationRecord`. The source generator
finds it; there is nothing to register:

```csharp
public sealed class AppModel : IRaskModel
{
    public static void Conventions(ModelConfigurationBuilder c)
    {
        c.Properties<string>().HaveMaxLength(1000);
        c.Properties<decimal>().HavePrecision(32, 16);
        c.Conventions.Remove(typeof(ForeignKeyIndexConvention)); // a BelongsTo's column is indexed all the same
        c.ConstraintNames(n => n.Kind switch
        {
            ConstraintKind.PrimaryKey => $"{n.Table}_pkey",
            ConstraintKind.ForeignKey => $"{n.Table}_{n.Columns[0]}_fkey",
            ConstraintKind.Unique     => $"{n.Table}_{n.Joined}_key",
            ConstraintKind.Index      => $"{n.Table}_{n.Joined}_idx",
            ConstraintKind.Default    => $"{n.Table}_{n.Columns[0]}_df",
        });
        c.DeleteBehavior(children: DeleteBehavior.ClientCascade, others: DeleteBehavior.NoAction);
    }

    public static void Model(ModelBuilder m) => m.HasDefaultSchema("dbo");
}
```

- **`Conventions`** is EF Core's `ConfigureConventions` for the whole app; **`Model`** runs on the model after Rask's
  conventions and **before** each entity's own `Configure`. Both are optional. They reach `RaskAppDbContext`, an
  app's own context deriving from `RaskDbContext`, every battery's tables, and the read faces' context.
- **`DeleteBehavior(children: …, others: …)`**, or **`DeleteBehavior(others: …)`** to keep Rask's rule for an
  aggregate's children, says what a delete does to every key no `Configure` stated.
- **`ConstraintNames`**, **`ColumnNames`** and **`TableNames`** replace [Rask's names](#names-rasks-own-in-postgresqls-style)
  with the app's pattern — what a schema another tool made needs, said once instead of property by property:

  ```csharp
  c.ColumnNames(n => n.CamelCase).TableNames(t => t.Class);   // a Prisma schema: countedAt, kmStart; Fueling
  ```

  A constraint's `n.Kind`, `n.Table`, `n.Columns` (as the database names them), `n.Joined` (`name_tenant_id`),
  `n.AsDeclared` (EF Core's name) and `n.Prefixed` (Rask's) describe it; return `null` to keep EF Core's. A column's
  `n.Path` is the property after the value objects and owned types that hold it (`["Km", "Start"]`), and `n.SnakeCase`
  (`km_start`, Rask's), `n.CamelCase` (`kmStart`, `vatNumber` for `VATNumber`) and `n.AsDeclared` (EF Core's `Km_Start`)
  are its ready names; `n.Table` is the table it is in. A table's are `t.SnakeCasePlural` (`delivery_notes`, Rask's),
  `t.Class` (the class name, whatever its `DbSet` is called), `t.Plural` (`Companies`, `DeliveryNotes`: the class
  with its last word in the plural, EF Core's habit of naming a table after its `DbSet`), `t.SnakeCase`, `t.CamelCase` and `t.AsDeclared` (EF
  Core's: the `DbSet`'s name). An empty string keeps EF Core's. A name longer than the database allows is cut to its
  limit and ends in a hash of the whole name. What they leave alone:

  | | named? |
  |---|---|
  | a `HasColumnName`, `ToTable`, `[Column]` or `[Table]` in `Configure` | **no** — it wins |
  | a value object's columns (`Km_Start` → `kmStart`) | yes, after the whole path |
  | a JSON column (`ToJson()`, a value-object collection) | the column yes, the properties inside it no |
  | an owned type in its owner's table | yes, after its navigation (`depotStreet`); its key stays its owner's column |
  | a hierarchy in one table, its discriminator | the table once, after its root; `discriminator` too |
  | an owned type in a table of its own | yes, after its class (`t.Class` is `Leg`) |
  | a one-value value object inside another (`Price_Currency`) | yes, like its siblings (`priceCurrency`) |
  | a view (`ToView` always names it) | no |
  | the tables of Rask's own batteries (jobs, mail, auth, logs, outbox, …) | yes, like the app's own |

  The tables and columns are named as the model is finalized but **before** every other rule that reads a name — so a
  constraint's name, a unique index's filter and a full-text table see `countedAt` whatever order `Conventions` states
  them in — and the constraints after every other convention. They work on every provider.
- **`DeleteBehavior(children:, others:)`** says what a delete does: `children` for an aggregate's
  [children](domain.md#children) (Rask's own rule is `Cascade`), `others` for every other foreign key. `ClientCascade` keeps
  the children going with their aggregate while the database's key says `NO ACTION` — what a schema another tool made
  usually has.
- **Text is in the app's language — nothing to name.** The app's culture (`"Rask": { "Cultures": [ "hu" ] }` in
  appsettings.json, its first entry; `AddRask(culture: Culture.Hu)` or a `RaskApp`'s `c.Cultures` override it in code;
  **English** when it names none) decides how every text column orders and compares, on
  every database and in memory: **case aside, accents kept apart, in the language's alphabet** — in Hungarian `Á` stands
  with `A` (after it on a tie), `Cs` after every `Cu`, `Dzs` after `Dz`, `Ö`/`Ő` and `Ü`/`Ű` after their vowels, and a
  doubled letter as two (`kassza` after `kasza`, `meggy` after `megy`). A bare `OrderBy(x => x.Name)` is that order in
  the database — through `ToList`, `Count` and a grid's paging alike — and a bare `OrderBy(r => r.Name)` over a list in
  memory is too, because Rask makes the app's culture the process's default culture as the host starts
  (`RaskCulture.App`; `TextOrder.App` names it), runs every job, outbox handler and queued mail in it, and an app's
  tests adopt it from the appsettings.json beside them with no host started
  ([testing](testing.md#time-and-text-as-the-app-keeps-them)) — so no app writes `TextOrder.In("hu")`. `"KOVÁCS"` equals `Kovács` and `kovács`, `Contains("kovács")` and
  `StartsWith("kov")` find them, `"kovacs"` does not, and a unique index refuses `KOVÁCS` beside `Kovács`.
  **Identifiers compare binary, text in the app's language** — decided by the column's type, never its name: a
  primary or alternate key, a foreign key (a `BelongsTo` among them), the tenant column and every column of a
  [typed id](domain.md#strongly-typed-ids) (`ProductId? Product`, with or without a foreign key) compare byte for byte
  (SQL Server aside, below). A bare `string` holding an id is text, in the language — so comparing it with a key on
  PostgreSQL is refused (two collations, `42P22`); make it a typed id (RASK130) or a `BelongsTo`. What each database does:

  | | every text column | an identifier column of text | a bare `OrderBy(x => x.Name)` |
  |---|---|---|---|
  | **SQLite** (`UseRaskSqlite`, or a browser's `UseSqlite(…).UseRaskFullTextSearch()`) | `COLLATE "RASK_TEXT"`, the language's comparison registered on every connection | `COLLATE "BINARY"` | `ORDER BY "Name"` — the column's own |
  | **PostgreSQL 18+** (`UseRaskPostgres`) | `COLLATE rask_text`, a nondeterministic ICU collation (`hu-u-ks-level2`) its migrations create | `COLLATE "C"` | `ORDER BY "Name"` — the column's own |
  | **SQL Server** (`UseRaskSqlServer`), a database made before | as it is — **no column is migrated** | the database's default | `ORDER BY [Name] COLLATE Hungarian_100_CI_AS_SC` |
  | **SQL Server**, a database Rask creates | the database is created `COLLATE Hungarian_100_CI_AS_SC` | the database's default | `ORDER BY [Name]` |

  The languages and their collations: Hungarian `Hungarian_100_CI_AS_SC` / `hu-u-ks-level2`; English, German, Dutch,
  Italian, Portuguese, Catalan, Indonesian and Malay `Latin1_General_100_CI_AS_SC` / `<lang>-u-ks-level2`; and French,
  Spanish, Polish, Czech, Slovak, Slovenian, Croatian, Romanian, Turkish, Greek, Russian, Ukrainian, Lithuanian,
  Latvian, Estonian, Finnish, Swedish, Danish, Norwegian, Icelandic, Hebrew, Arabic, Albanian, Kazakh, Korean, Thai and
  Vietnamese by their own. A language SQL Server has no `_100_` collation of (Japanese, Chinese, …) is refused as the
  context is configured, naming these — so every database an app may run on orders its text alike. One place decides
  it (`TextCollation`), and a later per-reader order would ask it for another culture.

  **SQL Server, until the move to PostgreSQL.** A database made before keeps its columns' collations: rebuilding every
  index of every text column is the migration this avoids. So `UseRaskSqlServer` writes the language's collation into
  every text `ORDER BY` instead — a column, a value object's text, an expression, a window function's — and leaves a key,
  a foreign key and a column the model collated itself (`UseCollation`) as they are. It reads the database's default
  collation once per connection string, in the probe that reads its compatibility level, and writes no `COLLATE` where
  the default is the language's already (`Hungarian_CI_AS`, `Hungarian_100_CI_AS`, … whatever its version): an index on
  the column then serves the `ORDER BY`. A pinned `Rask:SqlServer:CompatibilityLevel` asks the server nothing, so there
  the `COLLATE` is always written. A database Rask creates (`EnsureCreated`, the first `Migrate`) is created in the
  language's collation unless the model names one. **Equality stays the database's**: `=`, `LIKE` and a unique index
  compare by its default collation — on the usual `_CI_AS` ones case aside and accents apart, as above, but in that
  collation's alphabet. **Keys follow the database's default** there too: a key column collated otherwise than the
  foreign keys to it is refused by SQL Server (error 1757), so they stay as the database makes them until PostgreSQL.
  SQL Server's Windows collations sort by word — a hyphen or an apostrophe counts only after the letters — so
  `Kis-Nagy` and `Kisnagy` sit side by side in either order there, while ICU (PostgreSQL, SQLite, memory) puts
  `Kis-Nagy` first. Inside a `SELECT DISTINCT`, whose `ORDER BY` must repeat the select list, the order is the column's
  own; a `Distinct()` followed by an `OrderBy` is pushed into a subquery by EF Core and ordered in the language.

  On SQLite every connection Rask opens registers the language's comparison as
  [`RASK_TEXT`](sqlite.md#text-in-the-apps-language), every text column but a key is created with it, and `instr` and
  `LIKE` — what EF writes `Contains`, `StartsWith` and `EndsWith` as — compare the same way. So a test on SQLite finds
  `Csaba` for `"csaba"`, `Árvíztűrő` for `Contains("árv")`, and a unique index refuses `CSABA` beside `Csaba`. A column
  given a collation of its own (`UseCollation`) keeps it. **An existing SQLite database** gets the collations through
  its next migration, which EF Core writes as a rebuild of each table (SQLite cannot alter a column's collation in
  place) — generate it with `dotnet ef migrations add`, and back the file up first. Every Guid on SQLite is one
  lower-case text — a plain `Guid`, a typed id, Rask's own tables — so they compare equal in a join and a foreign key;
  a database an older build wrote in upper case is lowered by its next migration ([one Guid text](sqlite.md#one-guid-text)).

  On PostgreSQL through `UseRaskPostgres` the comparison is a *nondeterministic* ICU collation, `rask_text`
  (`CREATE COLLATION rask_text (PROVIDER = icu, LOCALE = 'hu-u-ks-level2', DETERMINISTIC = false)` — `ks-level2` ignores
  case, keeps accents), which the migration (or `EnsureCreated`) creates before the first table that uses it, and every
  text column but a key is created with it: `=`, a unique index, `ORDER BY` and `LIKE` (`Contains`, `StartsWith`,
  `EndsWith`) compare in the language. **It needs PostgreSQL 18 or later**: `LIKE` refuses a nondeterministic collation
  before 18, so on an older server the migration stops at that statement and says so. The collation is made
  `IF NOT EXISTS`, and a database whose `rask_text` was made for **another language** stops the migration with the
  reason rather than ordering in a language the app does not speak. **An identifier is binary**: a primary or alternate
  key, a foreign key, the tenant column and a typed id's column of text get `COLLATE "C"`, so an id compares byte for
  byte, a typed id compares with the key it names (two collations in one comparison are refused), its index deduplicates,
  and a foreign key matches its principal by an equality no ICU rule can make ambiguous. A trailing space is not padded
  away as SQL Server pads it (`'ABC' = 'ABC '` is true there, false under `rask_text` and SQLite's `RASK_TEXT`). A
  search that cuts a Hungarian double letter in two (`cs`, `sz`, `gy`, …) differs too: SQL Server's `Hungarian_100`
  keeps the letter whole, so `Kovács Béla` does not end in `s Béla` there, while SQLite and PostgreSQL find it;
  `EndsWith("ács Béla")` is the same on all three. A plain `UseNpgsql` or `UseSqlite`, with nothing of Rask's, leaves
  every column as the database makes it.

  PostgreSQL refuses every substring search by a nondeterministic collation but `LIKE` — `strpos`, `replace`, the
  regular expressions and `ILIKE` fail with *nondeterministic collations are not supported* — and Npgsql writes several
  string members as those. So on a column in `rask_text` (or `rask_search`, `x.Loosely()`'s), `UseRaskPostgres` writes
  them as below; *the language's collation* is its deterministic ICU one (`"hu-x-icu"`; `"und-x-icu"` for
  `rask_search`). A column given a deterministic collation of its own is left to Npgsql, and so is a plain `UseNpgsql`.

  | On PostgreSQL through `UseRaskPostgres` | written as | compares | vs SQL Server / SQLite |
  |---|---|---|---|
  | `Contains` / `StartsWith` / `EndsWith` of a constant or a parameter | Npgsql's `LIKE @p`, the value's `%`, `_` and `\` escaped | by `rask_text`: case aside, accents apart | the same |
  | the same of another column or an expression | `LIKE '%' \|\| (escaped value COLLATE rask_text) \|\| '%' ESCAPE '\'` — not `strpos`, `left`, `right` | by `rask_text`, `%`/`_` in the value literal | the same |
  | `IndexOf(string)` / `IndexOf(char)` | `strpos(lower(x COLLATE "hu-x-icu"), lower(v COLLATE "hu-x-icu")) - 1` | case aside, accents counted | the same |
  | `Replace` | `replace(x COLLATE "hu-x-icu", …) COLLATE rask_text` | the exact value, **case counted** | as SQLite; SQL Server's `REPLACE` matches case aside |
  | `Regex.IsMatch` / `Replace` / `Count`, `EF.Functions.ILike` | Npgsql's, the text `COLLATE "hu-x-icu"` | as .NET's `Regex` and PostgreSQL's `ILIKE` do | PostgreSQL only |
  | `==`, `ToUpper()`/`ToLower()`, `Trim`, `Substring`, `Length`, `OrderBy` | unchanged | by `rask_text` | the same |

  A text `Replace` or a regular expression answers is given `rask_text` back, so `x.Name.Replace(a, b) == "KOVÁCS"`
  still compares case aside. `lower()` maps `İ` to two characters, so `IndexOf` past one is off by one — Hungarian has
  none.

  ```csharp
  // before — the collation named in the model, and asked for in every query
  c.OrderTextBy("Hungarian_100_CI_AS");
  .OrderBy(x => x.Name.InTextOrder())
  // after — the app's culture says it, once, for everything: appsettings.json's "Rask": { "Cultures": [ "hu" ] }
  .OrderBy(x => x.Name)
  ```

  `OrderTextBy` and `InTextOrder()` are gone: there is one way to say it, the app's culture.
- **`x.Loosely()`** is the text compared **case and accents aside**, in no one language's order — what a search box
  wants beside the app's own order: `Driver.Where(d => d.Name.Loosely().Contains(typed))` finds `Kovács` for
  `"kovacs"`, and `"c"` in `Csaba`, which the Hungarian order (where `cs` is one letter) would not. It needs no
  convention and changes only the query it is written in — no column, no index, no migration on SQL Server and SQLite:

  | | written as | `Contains` / `StartsWith` / `EndsWith` |
  |---|---|---|
  | **SQL Server** | `[Name] COLLATE Latin1_General_100_CI_AI` | by that collation |
  | **SQLite** (`UseRaskSqlite`, or a browser's `UseRaskFullTextSearch()`) | `"Name" COLLATE "RASK_SEARCH"`, registered on every connection | `rask_search(…)`, the same comparison (SQLite's `instr`/`LIKE` see no collation) |
  | **PostgreSQL 18+** (`UseRaskPostgres`) | `"Name" COLLATE rask_search`, a nondeterministic ICU collation (`und-u-ks-level1`) | `LIKE` by it |
  | anything else | refused, naming the options that have it | |

  `==` and `OrderBy` on it compare the same way. On PostgreSQL the collation is created `IF NOT EXISTS` at the start of
  every migration (and `EnsureCreated`); a database migrated before Rask had it gets it with its next migration.

  ```csharp
  // before — one database's collation, which SQLite has never heard of
  .Where(d => EF.Functions.Collate(d.Name, "Latin1_General_100_CI_AI").Contains(typed))
  // after
  .Where(d => d.Name.Loosely().Contains(typed))
  ```
- `ConstraintNames` and `DeleteBehavior` are applied as the model is finalized, so they see every table — **and an
  entity's `Configure` still wins**: a `HasDatabaseName`, `HasConstraintName` or `OnDelete` written there is kept as
  written. A unique value's [refusal](#unique-values) and a
  [referenced delete's sentence](#what-deleting-a-referenced-row-says) find their index or key under the name the rule
  gave it.
- A battery states the length of every text column it owns (a job's payload, a mail's body are unbounded), so an
  app-wide `HaveMaxLength` never cuts one off.

One per app: a second class implementing `IRaskModel` in the same project is [RASK110](diagnostics.md#rask110), and
two assemblies each bringing one refuse the start, naming both.

### Unique values

A value that no two rows may share says so in its type. The database is the only place that can enforce it without
a race, so the type makes a unique index. The value object says it: `Unique<…>` (namespace `Rask.Values`), and every
property of an aggregate or a child that holds the type gets the index. A plain `string` or `int` cannot be unique:
give it a value object first.

```csharp
public sealed partial record LicensePlate(string Value) : Text(Value, MaxLength: 20), Unique<Tenant>;   // unique per tenant, wherever held
public sealed partial record UserName(string Value) : Text(Value, MaxLength: 60), Unique;               // across every tenant

public sealed class Vehicle : Aggregate<VehicleId>, IBelongsTo<Tenant>
{
    public LicensePlate Plate { get; private set; }               // one index over (TenantId, Plate)
}

public sealed class Driver : Aggregate<DriverId>, IBelongsTo<Tenant>
{
    public UserName Login { get; private set; }                   // one index over Login alone
}

await Driver.Named(model.Name).Save();   // nothing else at the call site
```

The value object keeps its own base (`Text`, `Integer`, a typed id, …) and its column: `Unique` adds the index and
nothing else; a null never clashes. A trailer that also holds a `LicensePlate` gets an index of its own, over its own rows.

`Unique` and `UniqueWhen<E>` are named as what the value is, with no `I` prefix, on purpose: Rask's suppressor
RASKSUP005 answers CA1715 (and Sonar's S101, the IDE's IDE1006) on them, so the app writes no pragma and no
`.editorconfig` line.

What the type arguments of `Unique<…>` say is the index's key, in any order. The tenant is explicit: no tenant
argument means global.

| Type arguments | The index is over |
|---|---|
| `Unique<Tenant>` | the column and the tenant. `Tenant` is the type the aggregate's `IBelongsTo<Tenant>` names, or any `ITenant` |
| `Unique` | the column alone: unique across every tenant — a sign-in name. It takes no reason string and raises no warning |
| `Unique<Pump>` (`record PistolNumber(int Value) : Integer(Value), Unique<Pump>;`) on a child of the aggregate `Pump` | the column and the parent: unique within one pump. Among the rows of one save the later row is refused, as a stored one would be |
| `Unique<Provider, Country, Tenant>` | the column and the `Provider` and `Country` the row refers to — the entity's one `BelongsTo<Provider>` (or `ProviderId` property) and one `BelongsTo<Country>` join the key |

**A condition** — unique among some rows only — lives on the value object too, as `UniqueWhen<TEntity>`: its static
`When` becomes the index's filter, so it is the row's columns compared with constants, joined by `&&`; anything else
is [RASK324](diagnostics.md#rask324). It reads `TEntity`'s rows, so only `TEntity` may hold the value; held by any
other entity it is [RASK327](diagnostics.md#rask327):

```csharp
public sealed partial record LiveCompany(int Value) : Integer(Value), Unique<Tenant>, UniqueWhen<QueuedFile>
{
    public static Expression<Func<QueuedFile, bool>> When =>
        p => p.Api == QueuedFile.Distribution && p.State == QueuedFileState.Waiting;
}

public LiveCompany? Company { get; private set; }   // on QueuedFile; a null never clashes
```

A type argument that does not say a key, and a value Rask cannot store as one column, are
[RASK323](diagnostics.md#rask323).

**`CreateOrUpdate` and `FindOrCreate` find by it.** Each unique property is a key the generated
`X.CreateOrUpdate(key…, create, update)` and `X.FindOrCreate(key…, create)` take: the value (the value object), then each aggregate the key names — the tenant aside, which the ambient one pins. A
value's `UniqueWhen` condition keeps the search among the rows the index holds:
`QueuedFile.FindOrCreate(company, create: () => QueuedFile.For(company))` finds only a waiting one.

**The column does not change.** `Unique` changes only the index, so a model that already holds the value object owes
no column change — and the index is a filtered one, so a null never clashes on any provider, SQL Server included.

**What a refusal says.** A save that breaks the index fails the way a [validator's rule](validation.md#a-rejected-request)
does — an `UnprocessableContent` (422) whose `Errors` carry a sentence under the field, instead of the provider's
`DbUpdateException`, whose text names tables and holds the conflicting value. There is no sentence in the type: the
strings catalog's is made of the `[Display]` names, and each reader hears it in their language. A property called
`Name` says `ValidationNameTaken` ("Ilyen néven már létezik tartály." / "A tank with this name already exists."); any
other says `ValidationValueTaken` ("A vehicle with this plate already exists."). Every save through the context does
this — `Save()`, `Create`, `Update`, plain `SaveChangesAsync`, and an `ExecuteUpdateAsync` that writes a duplicate,
whose rows are no form's, so its failure is the root's.

**The app's own sentence.** Where the catalog's sentence is not the app's wording — TA's VAT number, its pump host — the
value object says `UniqueRefused` and its static `Refused`, which is read as each refusal is made, so a resource string
follows the reader's culture (an index's `.Refused(() => …)` does the same):

```csharp
public sealed partial record VatNumber(string Value) : Text(Value, MaxLength: 13), Unique<Tenant>, UniqueRefused
{
    public static string Refused => Texts.VatNumberTaken;   // "Ez az adószám már rögzítve van."
}
```

**Naming the row that holds it.** Where the sentence names the clashing row — Eszaf's "Ez az adószám már XY Kft.-é." —
the value object says `UniqueRefused<THolder>` instead, `THolder` the read face of the entity holding the value, and its
static `Refused` takes the stored row:

```csharp
public sealed partial record TaxpayerVatNumber(string Value) : Text(Value), Unique<Tenant>, UniqueRefused<CompanyRead>
{
    public static string Refused(CompanyRead holder) => CompanyTexts.VatNumberTaken(holder.Name);
}
```

The holder is read as the refusal is made — the save's, and a form's dry run as the field is left — through the refusing
save's own connection and transaction — after EF Core's savepoint is rolled back to, so on SQLite and PostgreSQL the
`Db.Transaction` around a refused save goes on; SQL Server under `XACT_ABORT ON` has rolled the whole transaction back,
and the holder is read on a connection of its own. It is read among the refused row's own tenant's rows only, whatever the index's key: a value unique across
every tenant (`Unique`) that another tenant holds never reads that tenant's row, and is refused with the catalog's
sentence. So is a clash no stored row can be read for — two rows of one save holding the value, a row a concurrent save
has not committed yet. `Refused` runs per refusal, so a resource string follows the reader's culture. The value is held
only by the entity whose read face `THolder` is; held by any other it is [RASK327](diagnostics.md#rask327).

**A type held by more than one property** says `Unique<…>` only if every one of them is unique: the type's index is made
on each property that holds it. A VIN a vehicle holds once but the tachograph rows hold many times is unique on the
vehicle alone — that property's own EF Core index, `HasIndex(v => new { v.Vin, v.TenantId }).IsUnique()`, which
[RASK325](diagnostics.md#rask325) leaves alone, as it does a filtered one.

**An index a property cannot say** — several values of the row, a one-to-one reference, a computed key — is EF Core's
own `HasIndex(…).IsUnique()` in `Configure`. A collision on it is refused the same way, under each of its fields (the
tenant aside), with the sentence their `[Display]` names make — a key that names nothing itself by the row it refers to,
never by its member's name: "A vehicle with this plate, name already exists." (`ValidationValueTaken`), a one-to-one
reference "The lorry already belongs to another trailer." (`ValidationTakenByAnother`). Where that sentence would say too
much — a record kept once over twelve columns — the index says the app's own with `.Refused(…)`:

```csharp
public static void Configure(EntityTypeBuilder<Fueling> b) =>
    b.HasIndex(f => new { f.Number, f.DriverChip, f.Moment, f.Quantity }).IsUnique().Refused(FuelingTexts.AlreadyRecorded);
```

A string is shown as written — the app's sentence in the app's language; `.Refused(() => Strings.Fuelings.AlreadyRecorded)`
reads it as each refusal is made, so it follows the reader's culture, and is kept beside the model, out of the migration
snapshot. On an aggregate, [RASK325](diagnostics.md#rask325) flags an index a `Unique<…>` value could say instead (a
plain `string` or `int` property first needs a value object), with a quick-fix for an index over one property (and
`TenantId`).

A collision is ONE failure (`Failures`, the shape a form reads) whose source is the index's name; `Errors`, the shape
that crosses the wire, carries it under the field:

| The value is | `Failures` | `Errors` |
|---|---|---|
| `DriverName Name` (`Unique<Tenant>`) | one, over `Name` | `"Name"` |
| a unique `Start` in a complex property `Km` | one, over `Km.Start` | `"Km.Start"` |
| `PistolNumber Number` (`Unique<Pump>`) on a child row | one, over that row: `Pistols[1].Number` | `"Pistols[1].Number"` |

- **The field is the form's name for it.** A member of a complex property is named by its path (`Km.Start`, not
  `Start`). A child row an aggregate holds is named by its place in the collection, as a form's list names its rows
  (`Pistols[1].Number`) — so the sentence is shown under that row, not in a toast. When the error does not say which
  of several new or changed rows collided, it goes under each of them.
- **The index is recognised by the provider's own error**, not by the text of a message a server may
  translate: SQLSTATE `23505` and the constraint name on PostgreSQL, error `2601` / `2627` and the index name on
  SQL Server, and on SQLite — which names no index — the table and columns it lists. It needs no provider
  package of Rask's: a plain `UseSqlServer` works. On a table that already exists the index's name in the
  database has to be the one in the model — EF Core's `IX_{Table}_{Columns}`, or say `HasDatabaseName("…")`,
  which is kept as written.
- The original exception is the `InnerException`, for the log.

**In a `Form` the sentence appears under the field** with nothing written in the submit handler: the exception
names its fields (`IFieldFailures`), and a form shows such a failure where it can be corrected instead of failing the
submit. Over [remote dispatch](validation.md#a-rejected-request) it is the same 422 with field errors a validator
produces. Thrown from a handler that is no form's submit — a list's delete — it is an error toast:
[a handler that refuses](composition-lists.md#a-handler-that-refuses).

The sentence never names the row it collided with, nor its value: "already taken" is the whole of what a reader of
another tenant's data may learn.

#### The database decides: a save asks nothing first

A save never asks a unique rule as a query before it writes — not on a schema Rask created, not on
[a table that already exists](#mapping-tables-that-already-exist). The index refuses the duplicate and the violation
is translated after the fact, so a refusal costs a write nothing: a batch of a thousand rows sends exactly the commands
it would with a plain unique index. On a database somebody else made, the index the model declares has to be there for
the rule to hold — create it ([taking over an existing schema](#taking-over-an-existing-schema)).

What DOES ask the rule as a query is a form, before anything is saved — a form's dry run as a field is left
([F-47](domain.md#where-each-rule-lives)) and a generated form's field check — so "already taken" shows at the field:

- over exactly the index's columns: the row's tenant for a `Unique<Tenant>` value, every
  tenant's rows for a `Unique` one ([an index is what you write](multi-tenancy.md#an-index-is-what-you-write))
- a NULL in one of the index's columns is not checked, as a database does not let NULLs collide
- an index filter that only says its own columns are `NOT NULL` counts as no filter; an index filtered with a value's `UniqueWhen<T>` condition or
  [`Where(…)`](#computed-columns-defaults-and-filtered-indexes-in-c) is asked over exactly the rows its C# keeps, and
  a row it leaves out (a revoked grant) is not checked at all; an index with any other filter is skipped, because its
  condition is SQL that Rask will not guess at
- two rows of one dry-run save that break a rule between them are refused too
- the row being edited does not collide with itself
- the rows of one dry run are asked per rule, 2,000 at a time: an aggregate with 10,000 new children costs five
  queries, not 10,000; only a row a stored row may collide with is asked again on its own

**It is a courtesy, not a lock:** two people can pass it at the same instant, and the index refuses the second save,
reported the same way. An index declared with EF Core's plain `IsUnique()` is the database's alone and is not asked.

### An index that answers the query by itself

A query that finds rows by one column and reads a few others can be answered from the index alone, if the index
carries them. Say which, on the index — once, for every database:

```csharp
builder.HasIndex(p => p.PayeeId).Covering(p => new { p.Amount, p.Note });   // or Covering(p => p.Amount)
```

- **SQL Server** writes `CREATE INDEX … ([PayeeId]) INCLUDE ([Amount], [Note])` — EF Core's own
  `IncludeProperties`, so the model snapshot and the migration read exactly as if you had written that.
- **PostgreSQL** writes `… ("PayeeId") INCLUDE ("Amount", "Note")`.
- **SQLite** has no included columns: the index is its key columns alone, and nothing of the declaration reaches
  the model or a migration — an app that runs its tests on SQLite carries no SQL Server call into them.
- The covered columns are carried, not ordered by: they are no part of the index's key, and a unique index stays
  unique over its keys alone.
- A value object of several members stored in columns of its own is covered by each of them:
  `Covering(l => l.Km)` over a `KmRange(int Start, int End)` named `StartKm` and `EndKm` writes
  `INCLUDE ([EndKm], [StartKm])` — the columns as they are named, `Columns(…)` patterns included. One member of it
  is `Covering(l => l.Km.Start)`, or `Covering("Km.Start")`.
- A `BelongsTo` is covered by its column: `Covering(f => f.Vehicle)` carries `VehicleId`.
- A covered member that is not a mapped property of the entity (a navigation, a value object stored as JSON, an
  ignored member), or one that is already a key of the index, fails the model build with its name.

It is read as the model is finalized by every `RaskDbContext`. A plain `DbContext` gets it by calling
`ModelRegistry.ApplyConventions(configurationBuilder)` in its `ConfigureConventions`.

### Computed columns, defaults and filtered indexes, in C#

A model that says `HasComputedColumnSql("CONCAT(Year,'.',Month)")`, `HasDefaultValueSql("CURRENT_TIMESTAMP")` or
`HasFilter("[TeaorId] IS NOT NULL")` is written in one database's SQL, and the SQLite the tests run on reads it
differently or not at all ([RASK177](diagnostics.md#rask177) says so under `<RaskStrict>`, as it does for every other
API only one database understands). Say the same three things in C# (a default is the property's initializer, `= 1000` or `= Clock.Now.UtcDateTime`, [above](#defaults-in-the-initializer-sentences-from-the-names)), and Rask writes each provider's own SQL as the
model is finalized:

```csharp
static void Configure(EntityTypeBuilder<Fueling> b)
{
    b.Computed(f => f.Period, f => f.Year + "." + f.Month);            // a column the database computes
    b.StoredDefault(f => f.HardwareNumber, 0);                          // as the column stores it, past the value object
    b.HasIndex(f => f.Partner).IsUnique().Where(f => f.RevokedAt == null);   // or a value object saying Unique<Tenant>, UniqueWhen<LiveGrant>
}
```

**`Computed(property, value)`** is a stored computed column: `PERSISTED` on SQL Server, `GENERATED ALWAYS AS (…)
STORED` on PostgreSQL and SQLite. The database keeps it with the row, it can be indexed, and a save reads it back
into the entity (give the property a `private set`). The value is a closed subset, chosen because it means the same
on all three databases as it does in C#:

| Takes | Written as |
|---|---|
| the entity's mapped members, a value object's too (`f.Amount.Value`, a one-value one stored in a column of its own included) | the column |
| constants, captured fields, enums, strongly-typed ids | a literal, as the column stores it |
| `a ?? b`, `x.GetValueOrDefault()`, `x.GetValueOrDefault(v)` | `COALESCE`; on SQL Server `ISNULL` when both sides are stored alike (the same column type, or a number constant beside a number column) |
| `+ - * / %` and unary `-` on whole numbers and doubles; `Math.Abs` | the same operators; `ABS` |
| text joined with `+` (or `string.Concat`), whole numbers among it | `+` on SQL Server, `\|\|` elsewhere; a number `CAST` to text, a null as no text — as C# joins it |
| `== != < <= > >=`, `&&`, `\|\|`, `!`, `x.HasValue` | a condition that is true or false, never unknown: `a == b` is true for two nulls and `a != 5` for a null, as in C# |
| `c ? a : b`, and a condition in a value's place | `CASE WHEN … END` |

Anything else fails the model build, naming the node and the declaration: a method call (`ToUpper()`), `.Value` off a
nullable (C# throws on a null, SQL does not — write `??`), arithmetic on a `decimal` (SQLite computes it as a double),
a `double` or a date joined into text (each database writes it its own way), and a property outside the row
(`DateTime.Now` would be read once, as the model is built). Text compares as the column's collation does
([the app's language](#app-wide-model-rules-one-iraskmodel)); integer overflow and division by zero are the database's.

On SQL Server `ISNULL(a, b)` with a fallback that is never NULL is a `NOT NULL` column, where `COALESCE(a, b)` is a
nullable one whatever it holds — so a required `int` computed as `ModifiedPistol ?? Pistol` is stored `NOT NULL` there,
as on PostgreSQL and SQLite. Text and `decimal` stay `COALESCE`: `ISNULL` would cut the result to the first side's
length or scale.

#### A reference the database computes: an expression-bodied `BelongsTo` getter

A reference that is one of the row's other references — the pistol a fueling counts at is the one it was moved to, or
the one it was taken at — is a getter, and nothing else:

```csharp
public BelongsTo<Pistol> OriginalPistol { get; private set; }       // column OriginalPistolId
public BelongsTo<Pistol>? ModifiedPistol { get; private set; }      // column ModifiedPistolId
public BelongsTo<Pistol> Pistol => ModifiedPistol ?? OriginalPistol; // column PistolId, computed by the database
```

**Only an expression-bodied getter whose type is `BelongsTo<T>` or `BelongsTo<T>?` becomes a column**; every other
getter stays C# alone, as before. Its column is `{Name}Id` in the target's key type, a stored computed column written
from the body with the rules above, `NOT NULL` when the type is `BelongsTo<T>` (on SQL Server the body must then come
out as `ISNULL` — two references to the same aggregate always do; one stored otherwise fails the model build, naming
the getter) and nullable for `BelongsTo<T>?`. It is never written and has no foreign key — a computed column cannot be
one; the references it is computed from have theirs. It reads like any `BelongsTo`: `f.Pistol.Id`, `Where(f =>
f.Pistol == pistolId)`, `OrderBy(f => f.Pistol)`, `HasIndex(f => f.Pistol).Covering(f => new { f.Litres })`,
`Property(f => f.Pistol).HasColumnName("countedAt")`. In C# the getter is computed as it is written, so a fueling
moved in memory counts at its new pistol before it is saved.

The body is read at compile time: the row's own mapped members (its `BelongsTo` references among them), constants and
enum members, `??`, `?:`, arithmetic, comparisons, `&&`, `||`, `!`, casts, `HasValue`, `GetValueOrDefault`,
`Math.Abs` and `string.Concat`. A method call, another entity or a navigation, a pattern (`is null`), `?.`, a member C#
computes with no column behind it, a private member or another computed reference is
[RASK295](diagnostics.md#rask295), naming the part. A `b.Computed(…)` over a `{ get; private set; }` reference is
[RASK296](diagnostics.md#rask296), whose quick-fix turns it into the getter — the same column, so no migration:

```csharp
// before
public BelongsTo<Pistol> CountedAt { get; private set; }
b.Computed(f => f.CountedAt, f => f.ModifiedPistol ?? f.Pistol);
// after (RASK296's quick-fix)
public BelongsTo<Pistol> CountedAt => ModifiedPistol ?? Pistol;
```

**A property's initializer** (`public TankCapacity Size { get; private set; } = TankCapacity.Create(1000);`) is the database's default: it fills a row written by something other than Rask — a
script, another app — and the rows a migration finds when it adds the column. **Rask always writes the value the
entity holds**: a `Size` of `0` is saved as `0`, where EF Core's own `HasDefaultValue` would leave a column holding
its type's default to the database and save `1000`. The entity's own starting value is the same initializer, or its
factory's. The constant is written as its column stores it — an enum's number, a strongly-typed id's key, a value
object's value — and it is written as **SQL**, `HasDefaultValueSql("1000")`, never EF Core's `HasDefaultValue`: a
model moving from a hand-written `HasDefaultValueSql("1000")` (or `"0"` for a SQL Server `bit`, which Rask writes bare)
to `= 1000` on the property makes a migration with nothing in it. On SQL
Server, where a default is a named constraint, an app's
[`ConstraintNames`](#app-wide-model-rules-one-iraskmodel) rule names it (`ConstraintKind.Default`, the clock's too), so
`{table}_{column}_df` needs no `HasDefaultConstraintName`; PostgreSQL and SQLite defaults have no name.

**`StoredDefault(property, stored)`** gives the default as the column stores it, for the one a value object would
refuse — a legacy schema's `0` for a `HardwareNumber(int Value) : Integer(Value, Min: 1)`:
`b.StoredDefault(p => p.HardwareNumber, 0)`. The type is checked as the model is built: an `int` column takes an `int`.

`= Clock.Now` (or `= Clock.Now.UtcDateTime` for a `DateTime`) is **the database's
clock, in UTC**: `SYSUTCDATETIME()` on SQL Server (`TODATETIMEOFFSET(…, 0)` for a `DateTimeOffset`), `now()` on
PostgreSQL, `strftime('%Y-%m-%d %H:%M:%f', 'now')` on SQLite — the text a `DateTime` is stored as there. It is the
moment the database writes the row, on the database server; `Clock.Fake` does not move it. A row Rask writes takes
its moment from the entity, which reads `Clock.Now` — an aggregate's declared `CreatedAt` and `UpdatedAt` are stamped that way.

There is no other clock default: a column of moments defaults to `Clock.Now` (or `Clock.Now.UtcDateTime`
for a `DateTime`). Any other initializer is C#-only, with no column default ([RASK304](diagnostics.md#rask304)); `Clock.Today` too. SQLite cannot add a column whose default is an expression, so there the clock column must exist from the start. In an app that keeps moments as
the wall clock ([`StoredTimes.Local`](#how-moments-are-stored-utc-or-the-wall-clock)) a moment column's default is the
database's clock on that wall, the zone written into the SQL: `CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Central Europe
Standard Time' AS datetime2)` on SQL Server, `(now() AT TIME ZONE 'Europe/Budapest')` on PostgreSQL,
`rask_moment_wall(strftime(…, 'now'), 'Europe/Budapest')` on SQLite (a function Rask registers, marked innocuous so it
runs under `trusted_schema=OFF`).

**`HasIndex(…).Where(rows)`** is a filtered index on SQL Server and a partial one on PostgreSQL and SQLite; a unique
one holds among the rows the filter keeps — one live grant per partner, however many revoked. The filter is the
plainest condition, because SQL Server's filtered index takes no other:

- columns compared with constants or `null`, joined by `&&`; a boolean column as itself (`x => x.Active`) or with `!`
- a `BelongsTo` is its column: `f => f.MergedParent == null` and `f => f.Vehicle == vehicleId` compare `MergedParentId`
  and `VehicleId`
- a one-value value object is its column: `x => x.Number.Value > 0` compares the number it holds, and
  `x => x.Number != FuelingNumber.Unset` writes the constant as the column stores it — both `[Number] > 0`-shaped, the
  same text a hand-written `HasFilter` had
- `||`, two columns compared, and a `!=` on a nullable column fail the model build — C# keeps the nulls for
  `x.Level != 3`, a filtered index leaves them out, so say it in both: `x.Level != null && x.Level != 3`
- on SQL Server a unique index also leaves out the rows with a NULL in a nullable key column, as EF Core's own unique
  index there does, so NULLs never collide on any of the three

All three are read as the model is finalized by every `RaskDbContext` (a plain `DbContext` calls
`ModelRegistry.ApplyConventions`), and the model a migration is made from carries the provider's SQL alone —
`HasComputedColumnSql`, `HasDefaultValueSql`, `HasFilter` — as if you had written it. A provider other than the
three refuses the model; say it in that provider's own SQL there.

### A key from a sequence: `FromSequence`

```csharp
static void Configure(EntityTypeBuilder<Provider> b) => b.Property(p => p.Id).FromSequence("Providers", start: 1000);
```

The key of each new row is taken from a database sequence as the row is added — before its insert — so an aggregate
that derives something from its own key (`"p" + Id`) saves once, and a key the app worked out as `MAX + 1` and
retried on a collision is no longer needed. It is a real sequence on SQL Server and PostgreSQL, made by the
migration (the name defaults to the entity's and `Ids`); SQLite has none, so there it is a row of Rask's own
`__RaskSequences` table, advanced in one statement under SQLite's writer lock and started above the highest key the
table already holds. An `int` or `long` key, or a strongly-typed id over one.

### A member behind a gate: `Gated`

```csharp
static void Configure(EntityTypeBuilder<Driver> b) => b.Gated(d => d.Card, Module.Tachograph);

services.AddRaskGate<Module>((scope, module) => scope.GetRequiredService<Modules>().IsOn(module));
```

A screen that hides a field from someone without the module must not clear what someone with it stored. With the
gate shut for the work in flight, every save — a generated `Update(…)`, an operation, an import — leaves a
gated member as it was stored, and a row added then stores nothing there; the rest of the row is written as usual.
Only an optional member can be gated — a value, a value object, or a reference (`b.Gated(f => f.CountedAt, …)` keeps
the id a `BelongsTo` holds, to an aggregate or to a child of one). Whether a gate is open is the app's to say, once, per kind of gate; a save
that writes a gated member with no rule for its kind is refused rather than guessed at.

The generated forms leave it out too. While the gate is shut, `Ui.Field.Bind(() => m.Card)` draws nothing — on a
`Form.For` over an entry whose parameter writes the gated member (the generated `Driver.Create`/`Driver.Update`, or
`Describe(name, card)`, matched by name) — and the operation's form does not read
what the field holds: a `Change<T>` parameter is kept, any other is given `null`, and the save keeps what is stored
either way. A form asks as it renders (`GeneratedGates.IsShut`), so a gate that opens for the signed-in tenant shows
the field on the next render. A read face hands back no gated member while its gate is shut — `Driver.Where(…)`
empties `Card` on every row, so neither a page nor the wire to a browser carries it — a gated reference empties its
id and the row it joins (`CountedAtId` and `CountedAt`) alike (a `Select` projection is its own shape and is not
touched). The gated members are declared at startup from the `Configure` as written — a gate
that is an enum member or a reachable static — so all of this holds before the EF model is first built.

### What deleting a referenced row says

A row that other rows still point at cannot go, and only the database knows. Say what that means once, on the
relationship being deleted through, or say nothing and Rask's own sentence answers:

```csharp
public static void Configure(EntityTypeBuilder<Trailer> b)
{
    // a relationship the model maps: its own sentence
    b.HasMany<DeliveryNote>().WithOne()
     .HasForeignKey(n => n.TrailerId)
     .OnDelete(DeleteBehavior.Restrict, "The trailer is on a delivery note and cannot be deleted.");

}

await Trailer.Delete(id);   // nothing else at the call site
```

A delete the database refuses then fails as an `InUse` (a `Conflict`, 409) with ONE failure that names **no
field** — it is about the delete, not about anything on a form — where the provider's `DbUpdateException`
would have named tables and constraints. Its `Sentence` (and its one failure's `Message`) is the sentence.
A delete its own `Deleting()` refuses is the same `InUse`. Every delete through
the context does this: `Trailer.Delete(id)`, plain `db.Remove(…)` + `SaveChangesAsync`, and
`db.Set<Trailer>().Where(…).ExecuteDeleteAsync()`.

Which sentence, in this order:

| The database says | The failure carries |
|---|---|
| which constraint (PostgreSQL, SQL Server), and it is a relationship in the model | that relationship's sentence, else the two types' names |
| which constraint, and it is no relationship onto the deleted type — Rask's own [reference to the tenant](multi-tenancy.md), another entity's key — or which table (PostgreSQL's `TableName`, SQL Server's message), and an entity is mapped to it | the two types' names, the referring one that table's entity |
| which constraint, and no entity is mapped to its table — a table that is not mapped | `ValidationInUse`: "This is still in use, so it cannot be deleted. Delete or change what refers to it first." |
| nothing (SQLite) — Rask asks which mapped relationship still holds a row, and one does | that relationship's sentence, else the two types' names |
| nothing (SQLite), no mapped relationship holds a row, and a table's reference to the tenant does | the two types' names |
| nothing (SQLite), and nothing mapped holds a row — a table that is not mapped | `ValidationInUse` |

The two types' names: "The driver cannot be deleted: a delivery note refers to it. Delete or change that delivery note first." — "A sofőr nem törölhető, mert
menetlevél hivatkozik rá." — the deleted type's `[DisplayName]` and the referring row's aggregate's, the catalog's
`ValidationInUseBy`. So a mapped relationship never needs a sentence for the delete to be told.

**The sentence is in the app's language**, as the names in it are: a `[DisplayName("Sofőr")]` is written once, in the
language the app names (`AddRask(culture: Culture.Hu)`, `RaskCulture.App`), so the catalog's template around it is read in that
language too — whoever reads it, a test under an English culture included — never "The sofőr cannot be deleted". The
same holds for every sentence Rask makes of the model's names: `ValidationInUseBy`, `ValidationInUse`,
`ValidationNameTaken`, `ValidationValueTaken`, `ValidationTakenByAnother`, `ValidationNoSuch` and `NoSuchKey`. An app
that names no language leaves them to the visitor's.

- **SQLite answers as SQL Server and PostgreSQL do**, so an app whose tests run on SQLite alone sees the same
  sentence and the same `Source` (the constraint's name). SQLite's `FOREIGN KEY constraint failed` names no
  constraint, so after a refused delete Rask asks, on the same connection and in the same transaction, ONE
  statement with a cheap `EXISTS` per relationship that can refuse (not `Cascade`, not `SetNull`) — those with a
  sentence first — over the keys of the rows the delete was removing. Only a failed delete pays for it.
- **An `ExecuteDelete` is answered the same way**, from the statement that failed: the table it deleted from, and
  — on SQLite — its own `WHERE`, run again to select the keys it was deleting.

- **Only a refused DELETE is translated.** A row inserted or updated with a key that points nowhere fails with
  the same provider code and keeps the provider's exception.
- **A context that already tracks the referencing row refuses before the database does.** EF Core throws an
  `InvalidOperationException` from `Remove` itself for a required relationship that does not cascade.
  `Trailer.Delete(id, db: context)` answers that with the same sentence (the two types' names when the relationship has no sentence); a plain `context.Remove(trailer)` is
  EF Core's own and keeps its exception — delete in a context that is not holding the referencing rows. An
  **optional** reference EF Core does not refuse: it would null the tracked row's key and save it, writing another
  aggregate behind its back — so `Trailer.Delete(…)` refuses that row too, with the same sentence, as the database
  refuses the rows the context does not track.
- **A nullable `BelongsTo` that says `ClearsOnDelete()` is cleared instead of refusing** — in the same save, each
  referencing aggregate loaded whole, its rules asked and its `XUpdated` raised
  ([deleting across the border](domain.md#aggregate-boundaries)); a row it did not clear (another tenant's) still refuses.
- **`OnDelete(behavior)` with no string is still EF Core's own**, and such a relationship has no sentence of its own. The
  string is also accepted when the relationship is written from the other end (`HasOne<Trailer>().WithMany()`)
  and on a one-to-one.
- **The message is shown as written**; the original exception is the `InnerException`, for the log. To say how many
  rows still point at it and name one, see below.
- **Recognised by the provider's own error**, with no provider package of Rask's: SQLSTATE `23503` on
  PostgreSQL, error `547` on SQL Server, and SQLite's `FOREIGN KEY constraint failed`. On a table that already
  exists the constraint's name in the database has to be the one in the model
  (`FK_{Dependent}_{Principal}_{Column}`, or `HasConstraintName("…")`) for the relationship's sentence to be
  found; under any other name `ValidationInUse` answers.
- **The other side — a key that points at no row — is told under the key**: see
  [what a missing reference says](#what-a-missing-reference-says).

### What a missing reference says

**Every reference is checked by default**, with nothing to declare: a `BelongsTo<Vehicle>`, a typed-id foreign key, a
relationship `Configure` maps with `HasOne(…).HasForeignKey(…)`. A save that sets one to a row that is not there is
refused by the database's own foreign key, and Rask turns that refusal into a field error **under the reference** — no
query is asked before the save, so a save whose rows are all there costs nothing more:

```csharp
await Fueling.Create(vehicleId, litres);   // a vehicle somebody deleted a moment ago
                                           // UnprocessableContent: Vehicle → "No such vehicle."
```

- **The sentence is the referenced aggregate's name**: "No such vehicle." — "Nincs ilyen jármű." in Hungarian, the
  strings catalog's `ValidationNoSuch` ([localization](localization.md#every-key)). The name is the referencing
  member's `[Display(Name = "Jármű")]` — on the `BelongsTo<Vehicle>`, the typed-id key, or the entry's parameter (else
  the aggregate property of its name the entry writes): the label the reader picked the row under, so the form and the
  sentence say one word — else the type's name in words (`VehicleCategory` → "vehicle category"), lowered to read
  mid-sentence. The aggregate names nothing itself: a `[DisplayName]` on it is not read, since one aggregate is
  referenced under many names (a driver's `Vehicle`, a trailer's `Tractor`).
- **Under the member**: `Vehicle` for a reference, `CompanyId` for a hand-written id, `Axles[1].DepotId` for a child's.
  Every reference that misses is told at once. PostgreSQL and SQL Server name the constraint that refused; SQLite names
  none, and a save that set several keys is answered by asking the database which of them point nowhere — one
  statement, after the refusal, never before.
- **A row of another tenant is missing too**, and told in the same words, so the answer never says that somebody else
  has it. The foreign key cannot see tenants, so a reference a tenant's row sets to a tenant's table is the one thing
  asked before the save — one query per referenced table
  ([multi-tenancy.md](multi-tenancy.md#a-reference-names-a-row-of-the-same-tenant)).
- **An id an operation is handed** that no column holds — a list of products applied through an event — has no foreign
  key to refuse it, so the [entry asks it](domain.md#an-operation-run-as-one-write) before the step: one query per
  aggregate, a failure under the parameter (`Products[2]`). The save does not ask again for an id found there.
- **A dry run asks the same** — a form over the aggregate or the operation — as queries, since it never writes: one per
  referenced table, through its filters, so an archived row is not there to pick either.

### How long between two dates, in a query

`end - start` between two `DateTime`s or two `DateTimeOffset`s is a `TimeSpan` in C#, and a query can order by it,
compare it with a `TimeSpan` and read its `TotalHours` the same way on every database:

```csharp
// before — SQL Server's own function, which SQLite and PostgreSQL do not have
.OrderBy(n => EF.Functions.DateDiffSecond(n.StartDate, n.EndDate))
// after — the length of the trip, on every provider
.OrderBy(n => n.EndDate - n.StartDate)

var slow = await DeliveryNote.Where(n => n.EndDate - n.StartDate > 90.Minutes);
var hours = await DeliveryNote.AsQueryable().Select(n => (n.EndDate - n.StartDate).TotalHours).ToListAsync();
```

PostgreSQL's provider translates all of it itself. SQL Server's and SQLite's translate none of it, so
`UseRaskSqlServer` and `UseRaskSqlite` add the translation (a plain `UseSqlServer`/`UseSqlite` does not):

| Database | `n.EndDate - n.StartDate` is written | Exact to |
|---|---|---|
| SQL Server | `DATEDIFF_BIG(microsecond, [StartDate], [EndDate])` | the microsecond |
| SQLite | `CAST(round((unixepoch([EndDate], 'subsec') - unixepoch([StartDate], 'subsec')) * 1000000.0) AS INTEGER)` | the millisecond |
| PostgreSQL | `"EndDate" - "StartDate"` (an `interval`) | the microsecond |

The length is a count of microseconds, so a `TimeSpan` on the other side of a comparison is sent as the same count,
and a projection of the length itself reads a `TimeSpan` back. `TotalDays`, `TotalHours`, `TotalMinutes`,
`TotalSeconds` and `TotalMilliseconds` divide it down in the database. A `TotalHours` is a `double`: `hours.ToDecimal()`
(namespace `Rask`) is the decimal it reads as, rounded to the 15 digits a double holds — an hour and twenty minutes
is `1.33333333333333m`, where .NET 11's exact `(decimal)` conversion gives `1.3333333333333332593184650250`. A `DateTimeOffset` is measured in UTC, as its
subtraction is; a nullable date makes a nullable length, which no comparison matches. SQLite stores a date as text and
reads three fractional digits of it, hence the millisecond. A date column stored through a value converter of the
app's own (ticks, Unix time) is left untranslated — EF Core says so — rather than measured wrong.

### Dates and moments: what each database keeps

A `DateTime` and a `DateTimeOffset` mapped by EF Core come back, compare and order the same on SQL Server and on SQLite
through `UseRaskSqlite` — which is what lets an app whose production database is SQL Server test on SQLite in memory.
PostgreSQL differs in three ways it cannot be made not to. The parity suite (`DateTimeParityTests` in
`tests/Rask.Providers.E2E.Tests`) pins every row of this table on all three:

| | SQL Server (`datetime2(7)`, `datetimeoffset(7)`) | SQLite (`UseRaskSqlite`) | PostgreSQL (`timestamptz`) |
|---|---|---|---|
| Smallest step kept | a tick (100 ns) | a tick (stored as text, seven fractional digits) | a microsecond: the seventh digit is rounded away |
| A `DateTime` reads back as | `Kind = Unspecified` | `Kind = Unspecified` | `Kind = Utc`, and writing one that is not UTC is refused |
| A `DateTimeOffset` keeps its offset | yes | yes | no: it is written in UTC alone (Npgsql refuses another offset, in a value **or** a query parameter — a parameter as an `InvalidCastException` around the `ArgumentException`) and read back in UTC |
| Order, `=`, `<`, `Min`/`Max` on a `DateTimeOffset` | by instant | by instant | by instant |
| A unique index on a `DateTimeOffset` | refuses the same instant in another offset | refuses it too | refuses it too |
| A `Moment` value object | the UTC instant, kept to the tick, in a `datetime2` | the UTC instant, kept to the tick, as text | the UTC instant, kept to the microsecond, in a `timestamptz` |
| Order, `=`, `<`, `Min`/`Max` on a `Moment` | by instant | by instant | by instant |
| `GroupBy(f => f.At.Day)`, `f.At.Day == day` | the day in the app's `Clock.Zone` (`AT TIME ZONE`) | the same (`rask_moment_wall_day`) | the same (`timezone(zone, …)::date`) |

SQLite has no date type, and EF Core's provider stores a `DateTimeOffset` as text with its offset — then refuses
`OrderBy`, `<`, `>` and `Max` over it, because the text's order is not the time's. `UseRaskSqlite` keeps the text as
EF Core writes it (`2026-03-04 10:00:00.1234567+01:00`, every tick and the offset) and creates the column
`COLLATE "RASK_MOMENT"`, which compares two values by their UTC instant: `10:00+01:00` and `09:00+00:00` are one
moment, as on SQL Server. A property the model gives a converter of its own (`DateTimeOffsetToBinaryConverter`,
Unix time) keeps that column. A `DateTime` needs nothing: its text, written to the tick in one format, orders as the
time does. An existing SQLite database with `DateTimeOffset` columns gets the collation through one migration
(`rask db add MomentOrder`); the stored values do not change.

A `Moment` value object is the same instant on all three, **stored as UTC** (unless the app [keeps the wall clock](#how-moments-are-stored-utc-or-the-wall-clock)): the column holds `.Utc` — every
tick of it, the two `02:30`s of an October night kept apart — and the row comes back as that instant, `.Utc`: time is
always UTC, in the column and in the code. A query compares moments — `Where(f => f.At > since)` with a moment
`since` (`FuelingMoment.Create(cutoff.UtcDateTime)`, `Moment.At(Clock.Now)`), or its `.Utc` with an instant —
`Where(f => f.At.Utc > Clock.Now.AddDays(-7))`, `MinAsync(f => f.At.Utc)` — the column itself either way, an index
seek; a local time typed by a
person is made one first with `FromLocal` ([Moment and Day](domain.md#moment-and-day)). A moment's day reads the
calendar of `Clock.Zone` in SQL on every provider: `GroupBy(f => f.At.Day)` and
`f.At.Day == day` group and filter by the day the app shows, in `Clock.Zone` as the query runs — a query run again
after the zone changed (a test under a zone of its own) is compiled again for the new zone.
A part of the time — `.Date`, `.Year`, `.Hour` of the UTC instant — would be an hour or two off the day of
`Clock.Zone` near midnight, so it is not read in SQL: `.Day` for the day, a comparison of moments for a stretch of time,
`.Utc` in memory once the rows are read.

**A moment inside a JSON document** (`b.Json(…)`, a `ToJson()` complex or owned type) holds its instant too, with its
`Z`: `"2026-10-25T00:30:00Z"`. SQL Server and SQLite keep it as that text — SQLite's own JSON writer of a `DateTime`
drops the `Z` (`"2026-10-25 00:30:00"`), which would make it unreadable from what a document held before — and
PostgreSQL's `jsonb` held the instant from the start. No migration rewrites a document, so a document may mix both
forms for a while: a value without `Z` or an offset was written while documents kept the wall clock, and reads as a
wall-clock time of `Clock.Zone` (the first occurrence of an hour shown twice, as ever); the document holds the instant
once its row is saved again. A query that compares a moment INSIDE a document in SQL compares the stored text, so
until every document of the table has been saved once, an older wall-clock value is compared as text with an
instant: filter and order by a moment column, not a moment in a document.

**A database that kept moments as the wall clock is rewritten by its next migration** — under `StoredTimes.Utc`; an app
that chooses [`StoredTimes.Local`](#how-moments-are-stored-utc-or-the-wall-clock) keeps them and owes none. Until Rask stored them as UTC,
SQL Server and SQLite kept a moment as the wall clock. Each of their moment columns is now marked in the model, the
marking is in the migration snapshot, and a model whose snapshot lacks it has changes pending — so the app refuses to
start over rows it would read an hour or two off, saying to add a migration. `rask db add MomentsInUtc` then writes one
step per column, with the ZONE its wall clock was kept in fixed into it as the migration is added — the zone the app
NAMES, `"Rask": { "TimeZone": "Europe/Budapest" }` in appsettings.json (or, overriding it, `AddRask(timeZone: …)` or a
RaskApp's `c.TimeZone`), never the zone of the machine that adds it: `TZ=UTC rask db add` writes `[Europe/Budapest]` just
as a Budapest laptop does. Under `dotnet ef` Program.cs does not run — Rask's generated design-time factory builds the
context — so the factory builds the configuration the app starts with (appsettings.json, `appsettings.{Environment}.json`,
the environment, the command line) and hands it to `AddRask`, which reads `Rask:TimeZone`, `Rask:StoredTimes` and
`Rask:Cultures` there as the running app does; a zone, a `StoredTimes` or a language the code names overrides them only
as a **constant** (an `IDesignTimeDbContextFactory` of the app's own calls `services.AddRask(…)` itself). An app that
names no zone, or one only the running app can work out, has the migration **refused**, naming where to set it, rather
than fixed in the machine's zone an hour or two off:

```csharp
migrationBuilder.Sql("-- rask:exclusive — Rask: this column's moments, kept as the app's wall clock until now, are rewritten to UTC as the migration applies: [dbo].[Fueling].[At].[Europe/Budapest]");
```

As the migration applies, Rask's SQL generator writes it as the `UPDATE` it is, in that fixed zone —
`rask_moment_utc("At", 'Europe/Budapest')` on SQLite — inside the migration's transaction, with its history row, so it
runs once and whole. On SQL Server the result is row for row what
`CAST(([At] AT TIME ZONE N'Central Europe Standard Time') AT TIME ZONE 'UTC' AS datetime2)` gives, but `AT TIME ZONE`
costs about a third of a millisecond of CPU a row (a 360,000-row column took five minutes), so it is asked once a DAY
instead: for each wall day the column holds, how far SQL Server's own `AT TIME ZONE` moves its first instant (`00:00`)
and its last (`23:59:59.9999999`). A day whose two agree
is in one offset, and its rows move by it in one set-based `DATEADD`; a day whose two differ is a day the clocks change,
and its rows go through `AT TIME ZONE` itself — so the hour shown twice is its first occurrence and the hour skipped
moves forward, exactly as before, and NULLs stay NULL. Every offset is SQL Server's (`sys.time_zone_info`), never the
applying machine's .NET zone data, so a historical year the two disagree on is rewritten as SQL Server reads it. A
column of a million moments takes seconds rather than tens of minutes (the provider suite measures both forms on a
million rows and writes the times to its output). It stays ONE statement in the migration's transaction, not batches:
an open transaction keeps its log anyway, and a rewrite stopped half way could not be told from one not begun — so
leave the log room for one row version per moment (roughly 100 bytes a row). The SQL is written as the migration
APPLIES, from the zone in the step: a migration added by an older Rask gets the faster form without being added again. **The zone of the process applying it never counts**: `TZ=UTC dotnet ef migrations script` and a
UTC container write the same `UPDATE`s as the laptop that added it. An app that names a zone of its own
(`c.TimeZone`, `AddRask(timeZone: …)`) other than the migration's is refused, naming both, rather than rewritten an
hour off; a step added by an older Rask, which names no zone, is rewritten in the app's named zone and refused where
none is named and the machine runs on UTC. The step marks the migration exclusive (`rask db pending` says so): an older
release beside it would go on writing wall-clock times into the UTC column, so stop it first. Apply it at the app's
start, or with `dotnet App.dll rask db migrate` ([a one-off migration](deployment.md#migrations-as-a-one-off-step)). PostgreSQL kept
moments as UTC from the start and owes nothing.

One migration may do both moves at once — a database still under EF Core's names (`Fuelings`, `At`) taking
[Rask's](#names-rasks-own-in-postgresqls-style) (`fuelings`, `at`) and its moments' rewrite: each column is found under
the name the same migration renames it from, and the rewrite runs after the renames, on the new name
(`UPDATE [fuelings] SET [at] = …`).

**A bare `DateTime` on an aggregate or an entity is refused on PostgreSQL** as the model is built: Npgsql would refuse a
wall-clock one only when the row is saved, long after the model was written. Hold an instant as a `Moment` and a
calendar day as a `Day` ([RASK147](diagnostics.md#rask147) points at each one); a column that must stay a `DateTime`
says how it is stored with `HasConversion(…)`. A table that is no entity of the domain is left as Npgsql maps it. No
name and no namespace is exempt: Rask's own tables hold their times as moments too (see below).

**Rask's own times are moments.** `CreatedAt`, `UpdatedAt` and `ArchivedAt` on every entity, and the times of Rask's
own tables — a job's `RunAt`, a session's `ExpiresAt`, a queued mail's `ProcessedAt` — are a `Moment`
(`Rask.Values.Moment`, Rask's one instant type), stored as the UTC instant on every database: `.Utc` is the
instant, `.Day` its day in `Clock.Zone`, `Format.Moment(stamp)` what a person reads. Rask always wrote these columns as UTC, so the upgrade changes
the CLR type only: the next migration has no operation for them, and no row is rewritten. In a query they are moments
like any other — `OrderByDescending(p => p.CreatedAt)`, `p.CreatedAt >= since` with a `Moment since`,
`EF.Property<Moment>(p, Columns.CreatedAt)` for a shadow column, `.Day` for the day in `Clock.Zone`. A read face holds
one as the `Moment` it is — UTC, never a wall-clock `DateTime` — as it holds any moment.

### How moments are stored: UTC or the wall clock

An app chooses how its database keeps moments, once, beside its zone. A new app (`rask new`) keeps them on the wall
clock of its zone, in its appsettings.json — which a RaskApp reads where its code says nothing. The zone is its home
region's ([localization](localization.md#the-time-zone-comes-from-it): `"Cultures": [ "hu" ]` is Europe/Budapest),
named only where that country keeps several (`en` is the US) — never the machine's:

```jsonc
"Rask": {
  "Cultures": [ "hu" ],            // home region HU: the wall clock is Europe/Budapest's
  "StoredTimes": "Local"           // or "Utc"
}
```

A host wired by hand reads the same two keys: `builder.AddRask()` takes them from the configuration the
builder made. Code may still override them — `AddRask(timeZone: …, storedTimes: …)`, a RaskApp's `c.TimeZone` and
`c.StoredTimes` — but Program.cs need say nothing: `RaskApp.Create(args).Run<App>()`.

An app that says nothing — no setting, no code — keeps the UTC instant, as every app did before the choice existed, so
upgrading Rask never changes how an existing database is read.

| | `StoredTimes.Utc` (when nothing is said) | `StoredTimes.Local` (a new app's scaffold) |
|---|---|---|
| A moment column holds | the UTC instant | the wall clock of the app's zone |
| SQL Server / SQLite / PostgreSQL column | `datetime2` / text / `timestamptz` | `datetime2` / text without offset / `timestamp without time zone` |
| The code | `Clock.Now` is UTC, a `Moment` is the UTC instant, `Format`/`FromLocal` go through `Clock.Zone` | the same — nothing in the code changes |
| `f.At > since`, `==`, `OrderBy`, `Min`/`Max` | by instant | by the wall clock: the query's moment is converted the same way as the column |
| `f.At.Day` in a query | the day in `Clock.Zone` (`AT TIME ZONE`, `timezone(…)`, `rask_moment_wall_day`) | the column's own date (`CAST(… AS date)`, `::date`, `date(…)`) |
| `f.At.Utc` in a query | the column itself, an index seek | the column too, read through the zone: a compared instant is sent as its wall time (still an index seek), a projected one reads back as UTC — the same code under both |
| The hour the clock shows twice in October | both instants kept apart | read back as its FIRST occurrence (the column cannot tell the two apart) |
| A migration from a wall-clock `DateTime` column | rewrites it to UTC (`MomentsInUtc`, below) | none: the rows already hold the wall clock |

**Only the storage boundary changes.** A moment is the UTC instant in memory either way. With `Local`, Rask's
converter writes the wall time the instant shows in the app's zone and reads a wall time back as the instant it names.
A write never meets the hour the clock skips in March (no instant shows it); the hour the clock shows twice in October
names two instants, and a row holding `02:30` that night reads back as the first, `00:30Z` — the rule a `Moment` follows
everywhere ([`FromLocal`](domain.md#moment-and-day), SQL Server's `AT TIME ZONE`). Ordering by the column orders that
hour's rows by wall time, so the second `02:30` sorts with the first.

**`Moment`s are UTC under both.** `CreatedAt`, `UpdatedAt`, `ArchivedAt` and every time in Rask's own tables (jobs,
outbox, sessions, cache, logs, mail) are `Moment`s that Rask always wrote as UTC, so they stay UTC: no rewrite under
either mode, and a job's `RunAt` stays monotonic across the October hour. A moment inside a JSON document keeps its
instant with its `Z` under both.

**When to choose which.** `Local` — what `rask new` writes — keeps each column readable by eye and by anything else that
reads the database (a report tool, an import, a legacy client), and an app whose wall-clock `DateTime` columns become
moments needs **no data migration**; its one cost is October's repeated hour, read back as its first occurrence. `Utc`
keeps every instant apart and needs no zone to read a column — for an app that spans zones, or whose times must order
exactly through the clock change. Both are fully supported, on every provider. `Local` needs the zone named
(`AddRask(storedTimes: StoredTimes.Local)` alone is refused). The design-time factory reads both from the code as
constants, else from `Rask:TimeZone`/`Rask:StoredTimes` in the configuration, as the running app does, so `dotnet ef` /
`rask db add` never write a `MomentsInUtc` step for a `Local` app. The app's tests read them the same way, so a
`TestDatabase` keeps moments as the app's database does ([testing](testing.md#1-driving-the-app-the-way-a-person-does);
`Test.StoredTimes(…)` for a test of the other mode).

**A column whose values arrive as UTC.** Under `Local` a column is UTC only when its values really come in as UTC from
an external source — a tachograph's card download, whose activity times are UTC by regulation. Mark it, and it keeps the
instant (read, written, compared and its `.Day` read as a UTC column's), never rewritten:

```csharp
public static void Configure(EntityTypeBuilder<CardActivity> b) => b.Property(a => a.StartedAt).StoredInUtc();
```

Everything the app makes itself — `Clock.Now`, a time a person typed, a wall time read off a file — is stored local;
[RASK167](diagnostics.md#rask167) flags a moment of the app's own clock written into a marked member (an error under
`<RaskStrict>`). Under `Utc`, `StoredInUtc()` tells the next migration the column already holds UTC, so no step rewrites it.

### Decimals: what each database keeps

A `decimal` with a declared precision (`HasPrecision(18, 2)`, a value object's `Scale`/`Precision`) is held alike on
all three — `DecimalParityTests` in `tests/Rask.Providers.E2E.Tests` pins it:

| | SQL Server (`decimal(p, s)`) | SQLite (`UseRaskSqlite`) | PostgreSQL (`numeric(p, s)`) |
|---|---|---|---|
| Digits kept | to the scale | to the scale (stored as text) | to the scale |
| More places than the scale | rounded half away from zero (`1.005` → `1.01`) | rounded the same, as it is written | rounded the same |
| More whole digits than `p - s` | the save fails (`DbUpdateException`) | the save fails (`DbUpdateException`) | the save fails (`DbUpdateException`) |
| `Sum`, `Min`/`Max`, `+`, `*`, `<`, order | exact | exact | exact |

SQLite has no decimal type, and EF Core's provider keeps every digit of the text it writes; `UseRaskSqlite` gives such
a column a converter that rounds the number to its scale and refuses one too large, so a test on SQLite holds the
number production would. A column with no precision, a store type written for one database, or a converter of its own is left as EF Core
maps it.

### The conformance suite

`tests/Rask.Providers.E2E.Tests` holds one suite per behaviour, written once and run on SQLite, SQL Server and
PostgreSQL (`scripts/run-providers-local.sh`; the `providers` gate, in CI on Testcontainers — locally the server legs
skip unless `RASK_PROVIDERS_LOCAL=1`): text order and case-insensitive matching
(`TextOrderParityTests`), dates (`DateTimeParityTests`), durations (`DurationQueryTests`), decimals
(`DecimalParityTests`), JSON columns (`ValueCollectionParityTests`), computed columns, defaults and filtered unique
indexes (`NeutralModelTests`), `Db.Lock` (`DbLockTests`), a parent read `LockRead.ForUpdate`
(`ParentLockParityTests`), a read face's `ForUpdate()` (`ReadForUpdateParityTests`), and the sentences of a unique index and of a referenced delete — through a save,
`ExecuteUpdate` and `ExecuteDelete` (`UniqueViolationParityTests`, `ReferencedDeleteParityTests`). What passes there
is what lets an app run its own tests on SQLite in memory alone.

A server leg exists only where Rask writes provider-specific SQL or translates a provider's error: collations, row and
named locks, sequences, the DDL the conventions write, decimal scale, constraint violations, and migrations' and the
batteries' own SQL. What is the same on every provider — audit rows, the bulk writes' rules, read-face shapes, value
objects and collections EF Core translates — runs on SQLite alone.

## One holder at a time, across hosts: `Db.Lock`

Some work must never run twice at once however many hosts the app runs on — talking to one pump, closing one
month. `Db.Lock(name)` takes a lock the **database** keeps, held until you dispose it:

```csharp
await using var turn = await Db.Lock("pump:" + pumpId).For(2.Minutes);
await pump.Talk();
```

- **`.For(wait)`** is the most it waits for the current holder — a step at the end, as every timing in Rask is. With no
  step, `await Db.Lock("pump:7")` waits as long as it takes; `.For(TimeSpan.Zero)` does not wait at all. A wait that
  runs out throws a `TimeoutException` naming the lock and the wait — catch it to answer "busy, try
  again". The call's cancellation token (or the work it runs in) cancels the wait.
- **It is its own connection's**, kept open while the lock is held and never the one of a `Db.Transaction` in
  progress — so a lock taken inside a block outlives its commit or rollback, and a host that dies gives the lock back
  with its connection. Disposing twice lets go once.
- **SQL Server** takes it with `sp_getapplock` (owned by the session, names up to 255 characters), released with
  `sp_releaseapplock`. **PostgreSQL** takes `pg_advisory_lock(hashtextextended(name, 0))` — a 64-bit hash, so two names
  would share one lock only if they hashed alike (about once in 2⁶⁴; the 32-bit `hashtext` before it collided at a
  few tens of thousands of names) — bounded by `lock_timeout`, which is put back as it was. **SQLite** has no lock across
  connections and a SQLite app runs on one host, so there the lock is the process's own, one per database file and
  name. Any other provider throws `NotSupportedException`.

**Several names at once** — the chip codes a driver's save touches, say — go in one call, never in a loop:

```csharp
await using var chips = await Db.Lock(driver.Chips.Touched.Select(c => "chip:" + c.Code)).For(30.Seconds);
```

Rask takes them one after another in **ordinal order** (on PostgreSQL, the order of their `hashtextextended`, the
locks it really takes), whatever order you gave them in — so two saves that share some codes can never each hold one the other
waits for. A name given twice is taken once, and an empty list takes nothing. `.For(wait)` is the whole call's wait,
not each name's. All or none: when one is not granted, the ones already taken are let go before the
`TimeoutException`. Disposing the handle lets go of every one.

## Optimistic concurrency

Every aggregate's `Version` is an EF Core concurrency token, bumped on every save that changes the
aggregate or any of its children. The writes check it for you, against the version the caller **read** — a freshly
loaded row's version is whatever the database holds now, which would make every check pass:

- an operation's entry takes it: `Supply.Update(id, version, …)` is `Find(id, version)`, the method and `Save()`, and
  hands back the saved aggregate (its new `Version` included);
- `Find(id, version)` refuses an aggregate that has moved on before anything is changed, and `Save()` compares the
  version `Find` read;
- `Form.For(Supply.Update, id)` submits at the version the form was read at — and once more by itself when a save made
  since changed nothing the form shows ([a save made meanwhile](forms.md#a-form-over-an-operation)) — and `Update(id, p => …)` and `Delete(id)`
  take a `version:`.

A save that lost the race writes nothing and is a `Stale` (a `Conflict`, 409) about the whole form — *Someone else
changed this in the meantime. Reload it and try again.* — which a form shows at its top with the reader's changes
still on screen ([find, change, save](domain.md#find-change-save)). A test proves it with
[`Test.Concurrently`](testing.md#two-at-once-testconcurrently).

### A stale save says why, when the step itself would refuse

"Reload and try again" is the wrong answer when trying again could only fail. Two people press **Close** on the same
period from two screens read at version 3: the second save finds version 4 and is refused — and after the reload the
period says it is closed already. So when a versioned entry is refused because the version moved on, Rask runs the
**same step as a dry run on the aggregate as it now stands** — read afresh, nothing saved, its events discarded — and
answers with what that says:

- **The step refuses there** — a `Conflict` the method throws, `Saving()`, `Creating()`, `Updating(changed)` or `Deleting()`, a store rule
  (a unique value, a reference) asked as a query: the caller hears that refusal — still a `Stale`, carrying the step's
  sentence and its fields — *This period is already closed.*
- **There is no row any more** — deleted meanwhile: *Someone else deleted this in the meantime.*
  (`RaskString.ValidationDeletedSince`).
- **The step would go through**: the concurrency refusal stands — the reader reviews what changed and saves again.

Nothing is written in any case. It covers every versioned entry — `Supply.Close(id, version, …)`,
`Supply.Update(id, version, …)`, `Supply.Delete(id, version)`, the aggregate-taking `Supply.Close(supply, …)` and
`Supply.Delete(supply)` (on a page, [told once](#the-page-checks-what-it-showed)), a `Form.For(…)` saving through them, the model writes `Update(id, model)` /
`Update(id, p => …, version:)` / `Delete(id, version:)` that save on a context of their own — and the editor's
Delete, which first tries the record as it is stored now and says it is gone rather than closing as if it had deleted it.
An entry without a version is untouched: it runs on the row as it stands anyway. A versioned entry over an id no row
has any more is a `NotFound` saying *Someone else deleted this in the meantime.* Code that holds the aggregate itself
(`Find(id, version)`, change, `Save()`) keeps the plain concurrency refusal: Rask does not know which step it ran.

**A step must be pure.** It changes its own aggregate and calls nothing outside it — no mail, no HTTP, no other
aggregate's `Save()`: what has to happen elsewhere is an event's handler, after the commit. A dry run (this one, and a
form's as it is filled in) refuses a save tried inside it with an `InvalidOperationException`, takes no `Db.Lock`, and
publishes no event, so it cannot write an outbox row; but it cannot stop a call out of the process.

### The page checks what it showed

A page needs no version in any call. An entry its event calls **without one** — `Supply.Close(id)`, `Supply.Update(id,
name, …)`, `Supply.Delete(id)`, a custom step's version-less overload, the model writes `Update(id, p => …)` and
`Delete(id)` — is checked against **the version the page showed**, as if the reader had passed it:

```csharp
Ui.Button.OnClick(() => Supply.Rename(Id, Name))["Save"]  // checked against the Supply this page showed
Ui.Button.OnClick(() => Supply.Close(row.Id))["Close"]   // the row the reader saw, at the version they saw
```

What the page showed is what it read for the reader: the rows its queries drew — aggregates, read faces, a list or a
page of them, a row of your own holding them, a row a query reading that one aggregate projects with its `Version`
(`.Select(d => new DriverRow(d.Id, d.Version, d.Name))`) — and the aggregates its code loaded by hand: `Find`, `Load`,
`UpdateRequest.Of` in a hook (`OnMount`, `OnUpdated`), in a query's lambda, or in a handler. A load inside a handler is
noted when the handler ends, so an entry called after it in the same handler still checks what the reader saw. When
the page shows one aggregate twice — a dialog over the list it was opened from — the handler's own component and its
ancestors answer first, then the rest of the page, the latest read first: a dialog opened at version 4 over a list
that shows 5 is refused. Nothing is copied as the page renders; the rows are searched only when an entry asks.

- **Someone saved it since**: the entry is refused as a `Stale` saying *Someone changed this meanwhile. We reloaded
  it — review it and try again.* (`RaskString.ChangedMeanwhileReread`; *Közben valaki módosította. Frissítettük – nézze
  át, és próbálja újra.*), unless the step itself refuses on the aggregate as it now stands
  ([above](#a-stale-save-says-why-when-the-step-itself-would-refuse)), whose sentence says more. The page's queries
  that read the aggregate read it again at once, and a form over one keeps the reader's input. What a component loaded
  by hand into its own fields is never written over: the toast carries a **Reload** that runs that component's loads
  again, on the reader's word. The next try is checked against the version stored now.
- **A delete tells once, and only what the reader can see.** Every save moves the version, a background job's too, so a
  delete is not refused for the version alone: when it moved, Rask reads what the page shows of the record again — the
  fields of a form open over it, the row, the aggregate its code loaded — and compares. Nothing shown changed: it is
  deleted on the first press, with nothing said. Something did: nothing is deleted, the reader is told in the sentence
  above with the same **Reload**, and the next press deletes it (a `.Confirm(…)` asks again, as the record is not the one
  they said yes to). What the page shows is what it showed as a `.Confirm(…)` asked, when the press is its yes: a list
  that read the change while the dialog was open does not make it seen. It holds for `Supply.Delete(id)`, `Supply.Delete(supply)`, a row menu's `Remove`, the buttons of
  `Ui.FormButtons`, an [aggregate's editor](ui-kit.md#the-editor-over-its-list) and `User.Delete(id)`. A form is asked before the list behind it,
  which may have read the change already; a whole aggregate or read face is compared by its public properties but
  `Version` and `UpdatedAt`, a row of your own by all it projects. `Supply.Delete(id, version)` stays strict at every press.
- **Someone deleted it meanwhile**: the page says so itself — a delete *Someone deleted this in the meantime.*
  (`RaskString.DeletedAlready`; *Ezt közben valaki már törölte.*), a change *Someone deleted this meanwhile.*
  (`RaskString.DeletedMeanwhile`; *Ezt közben valaki törölte.*) — and its queries read it again, so the row leaves the
  list. Nothing reaches the app to catch: no `try`/`catch` around the entry. On no page it stays the `NotFound` (404)
  it always was.
- **The page's own save** is remembered (the last 256 per page) until it shows that version or a later one: a second
  click before the list has read the first save again is not refused. One rolled back with its transaction is forgotten.
- **Inside a `Db.Transaction` of yours** a refusal refuses there, and what it does to the page — the queries read again,
  the next press's version — waits until the outermost transaction has ended: rolled back by the refusal, or committed
  because your code caught it. A read beside an open transaction would wait for the rows it has locked. A delete is judged by
  a read inside the transaction, so a version that moved alone still deletes on the first press; the write itself is tried
  once, not again. A save landing between that read and the write is therefore told even when nothing shown changed, and
  the reader's next press deletes. An entry called with a request read by the page behaves the same. To have it tried
  again unseen, call the entry outside a transaction.
- **A version the call gives wins**: `Supply.Close(id, version)` is checked against that one, as it always was.
- **A projected row with no `Version`** shows no version, so a write keyed by it is unchecked: the compiler says so
  ([RASK378](diagnostics.md#rask378), with a quick-fix that carries `Version` in the projection). So does a projection
  whose query reads more than one aggregate, whose version cannot be told whose — give the version in the call there.
- **An id the page never showed** — a route's id, a field set from elsewhere, a service's answer — is written
  unchecked, and Development logs it (`Rask.Data`): show it — a query's rows, or a `Find` in a hook — for the write to be
  checked.
- **No page, no change.** A job, an HTTP request, a live-event handler (`static Task On(E e)`), a test's own call, a
  lifecycle hook's write and work a handler started without awaiting are checked from their own load to their own
  save, as before: `var s = await Supply.Find(id); s.Close(); await s.Save();` is refused when someone saved it in
  between. A tenant's [shared query](query.md#shared-across-a-tenants-sessions-when-it-depends-only-on-the-tenant) reads on no page too: it is no one session's, so a `Find` inside it
  notes nothing for whichever session's page started it.
- **A WebAssembly page is checked the same**: its handlers, hooks and queries run in the browser over Rask.Data there,
  and what it showed is checked as on a server page.

Code that holds the aggregate itself in a handler (`Find`, change, `Save()`) compares the version it loaded.

## Using EF Core the usual way

An app that already has a `DbContext` of its own — a schema another tool made, tables a library maps — keeps it,
and its aggregates work through it exactly as through Rask's: the read faces, the operations' entries, the rules and
the interceptors. A class that does not derive from `Entity<TId>` stays an ordinary EF Core entity of that context.

Registering an `IDbContextFactory<YourContext>` is all it takes at the app level. Rask binds
the model surface and every database-backed battery to the context you registered, and
`RaskAppDbContext` is never constructed. Call `modelBuilder.ApplyRaskConventions(this)` from its
`OnModelCreating` to keep the query filter (the
[tenant](multi-tenancy.md)) and the concurrency tokens, or `ModelRegistry.Apply(modelBuilder)` to keep every
declared entity mapped as well. A context with a tenant-scoped table implements `ITenantScoped`, as
`RaskDbContext` does; the parameterless `ApplyRaskConventions()` is for one without.

### Named sets: `db.Orders`

Every mapped entity also gets an accessor on `DbContext`, beside the `Set<T>()` that always worked:

```csharp
await using var db = await contexts.CreateDbContextAsync(ct);

var order = await db.Orders.FindAsync([id], ct);   // children come with it
if (order!.Total.Amount > limit) { order.Hold(); }

await db.SaveChangesAsync(ct);
```

`db.Orders`, `db.OrderLines` — children too, since they are in the write context, but a save that writes a child
it reached that way [without its root is refused](domain.md#children). These are extension members on `DbContext` itself, so an app that brings its
own context gets them without the context having to be `partial`.

The name comes from one documented rule — `s`, `es` after `s`/`x`/`z`/`ch`/`sh`, and `y` → `ies` after a
consonant — and nothing cleverer, because an irregular guess is worse than a predictable one. A name two
entities want, or one `DbContext` already declares, is [RASK090](diagnostics.md#rask090) rather than a silent
rename.

## Wiring, when Rask is not hosting

A Rask app needs none of this — the host does it. Anything else registers the context and points the
model surface at it once, after the container is built:

```csharp
builder.Services.AddRaskCqrs();                  // domain-event dispatch
builder.Services.AddRaskData<AppDbContext>();    // interceptors + names the context the models use

builder.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseSqlite("Data Source=app.db")
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

var app = builder.Build();
Db.Configure(app.Services);
```

Derive that context from `RaskDbContext` rather than `DbContext`. That is what maps the classes you
declared — and it also brings `ConfigureConventions`, where the value converters for strongly-typed ids
are registered, which EF reads *before* it builds the model:

```csharp
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);  // every Entity<TId> you declared
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        modelBuilder.ApplyRaskConventions(this); // query filters + concurrency tokens — always last
    }
}
```

Over plain `DbContext` this compiles, boots and migrates with every entity silently absent, so the first
`Product.Where(…)` throws saying the type is not part of the model. If you
cannot change the base type — it is already someone else's — call `ModelRegistry.Apply(modelBuilder)` in
place of `base.OnModelCreating`, and `ModelRegistry.ApplyConventions(configurationBuilder)` from an
overridden `ConfigureConventions`.

**Who is signed in.** A Rask host also registers a scoped seam, and a host of your own registers it too:

| Seam | What it answers | Without it |
|---|---|---|
| `IPrincipalSource` | `Current` — the principal of the session or request, and through it `User.Current` and the tenant a [tenant-scoped](multi-tenancy.md) read filters by | `User.Current` is `null`, and a tenant-scoped read throws unless a `Tenant.Use` scope says which tenant |

It is **scoped**, because the principal is, and a read is a static call that runs outside any DI scope — so
open `Db.UseScope(scope)` around each request's work, after authentication, and every read and write inside
it resolves them from that scope:

```csharp
builder.Services.AddScoped<IPrincipalSource, HttpPrincipalSource>();   // yours: returns HttpContext.User

app.UseAuthentication();
app.Use(async (context, next) =>
{
    using (Db.UseScope(context.RequestServices))
    {
        await next(context);
    }
});
```

Outside any scope — a hosted service's loop, a test — say who the work is for with `Current.UseUser(id)` and
`Tenant.Use(id)`, or clear the tenant with `Tenant.None()`; `Current.UsePrincipal(principal)` signs a whole principal in
instead — claims, roles, user and tenant read from it as from a request's.

**In a WebAssembly app none of this is yours to write.** Rask.Data's browser build does it from
`AddRaskData<AppDbContext>()`: it points the model surface at the context before the first render, and the browser
host makes the page's services ambient around its renders and handlers, and a save reads the page's
[queries](query.md#a-query) about what it wrote again — as every save does, in any host:

```csharp
host.Services.AddRaskData<AppDbContext>();
host.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseSqlite("Data Source=app.db")
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
host.Services.AddRaskCqrs();

.OnSubmit(note => Note.Create(note))        // a Query(() => Note.Where(…)) member reads again
```

## Mapping tables that already exist

An app that already has a database — its own `DbContext`, its own classes, its own migrations — can model
its domain with aggregates over the tables it has. A bare aggregate carries one column of the framework's — its
`Version`, which one migration adds — so the rest of the work is naming only the traits the table really has, on the
entity that maps it.

```csharp
public sealed class Destination : Aggregate<int>, IBelongsTo<Tenant>   // filtered and stamped by TenantId — nothing else
{
    public int? TenantId { get; private set; }                // the column's own type: int?, long? or Guid?
    public string Name   { get; private set; } = "";

    public static Destination Named(string name) => new() { Name = name };
    public void Rename(string name) => Name = name;

    public static void Configure(EntityTypeBuilder<Destination> b)
    {
        b.ToTable("Destinations");                                // the default would be the class name
        b.Property(d => d.Name).IsRequired().HasMaxLength(255);
        b.HasIndex(d => new { d.Name, d.TenantId }).IsUnique();   // names the tenant, so it stays as written
    }
}
```

| What Rask can map | What an existing table usually has | How to say so |
|---|---|---|
| `CreatedAt` and `UpdatedAt` | neither, or one | declare `Moment CreatedAt { get; }` / `UpdatedAt` for the one it has — on the root; a [child](domain.md#children) says it on its own class |
| a `Version` concurrency token | none | nothing to say — every aggregate has one; the migration adds the column and seeds existing rows with 1. A write without a version is the [unchecked one](domain.md#the-version-on-every-aggregate) |
| a delete | a hard one | the `Delete` opener (`public new void Delete() => base.Delete();`); no opener, and there is no `Delete` — a declared `Moment? ArchivedAt` to keep the row |
| a table named after the class | a plural, or a name of its own | `b.ToTable("Destinations")` in `Configure` |
| an integer key the database numbers | a key the application numbers | `b.Property(d => d.Id).ValueGeneratedNever()` in `Configure` — the aggregate then takes its key as [`Create`'s first parameter, `id`](domain.md#create-and-update-from-a-draft) |
| a `Guid?` tenant column | an `int` one | an `int` tenant (`Tenant : Aggregate<int>, ITenant`), `IBelongsTo<Tenant>`, and declare `public int? TenantId { get; private set; }` to read it — see [numbered tenants](multi-tenancy.md#tenants-that-are-numbered) |
| — | `TenantId` in a per-tenant index | write it into the index: it is [left exactly as written](multi-tenancy.md#an-index-is-what-you-write) |

Column names, lengths, precision, conversions and relationships are ordinary EF Core in the same `Configure`.
Tables this context does not map still hold foreign keys onto the ones it does: a delete they refuse says `ValidationInUse`,
[as above](#what-deleting-a-referenced-row-says).

### A second context, beside the one you have

The app's own context and classes stay exactly as they are. Beside them goes one more context — Rask's model,
over the same tables — and nothing has to make an aggregate live inside the old one:

```csharp
public sealed class DomainContext(DbContextOptions<DomainContext> options) : RaskDbContext(options);
```

On a host you wire yourself — `AddRask()` and `MapRask<TApp>()` rather than `RaskApp` — that is two calls from
`Rask.Server`:

```csharp
builder.AddRask();
builder.Services.AddRaskData<DomainContext>(o =>
    o.UseSqlServer(configuration.GetConnectionString("Default")));   // the same database as the legacy context
builder.Services.AddRaskTenant(sp => sp.GetRequiredService<ICurrentRequest>().TenantId);

var app = builder.Build();
app.UseAuthentication();
app.UseRaskData();                       // after authentication, before the endpoints
app.MapRask<App>(pathBase: "/new");
```

`AddRaskData<TContext>(o => …)` registers what a `RaskApp` wires for data and a hand-wired host otherwise goes
without: the context factory with Rask's interceptors on it (the tenant stamp lives there), the read context on
the same database, who is signed in — for an HTTP request and for a live session — the scope a live page's
work runs in, and the mediator and query cache a save refreshes. An `(sp, o) => …` overload hands the callback
the app's services. `app.UseRaskData()` makes each request's services ambient and points the model surface at
the context — the `Db.Configure(app.Services)` a host used to call.

**Neither creates, migrates or checks anything** — until you say the context's migrations own the schema. No
connection is opened until the first read, and `Rask:Database` is not read: the database is the one the callback
names. Add `.OwnsSchema()` and the host applies its migrations as it starts, the way a `RaskApp` does — see
[taking over an existing schema](#taking-over-an-existing-schema).

Without ASP.NET — a worker, a console app — the [wiring above](#wiring-when-rask-is-not-hosting) is the same
thing by hand: `AddRaskData<DomainContext>()`, the two context factories, `Db.Configure`, and `Db.UseScope`
around each unit of work.

```csharp
await Destination.Named("Budapest").Save();                  // TenantId stamped with the resolved tenant
var first = await Destination.OrderBy(d => d.Name).Take(15); // only the resolved tenant's rows
await Destination.Update(id, d => d.Rename("Pest"));         // no version to pass
```

Three things keep the two contexts honest with each other:

- **The old context goes on owning the schema.** Never point `dotnet ef migrations` at the Rask context, and
  never call `EnsureCreated` or `Migrate` on it: it maps tables, it does not define them.
- **Nothing checks the mapping against the database.** A column the table has and the class does not is left
  alone on an update and must be nullable or defaulted for an insert; a property the table has no column for
  is an error from the first query that selects it. Map one table, run it, then the next.
- **Each context tracks its own changes.** A row saved through one is not seen by an instance of the other
  that already loaded it, and a save through each is two transactions unless you open one on a shared
  connection yourself.

Where the tenant comes from, what a request with no tenant reads, and every path that reads or writes without
the filter: **[Multi-tenancy](multi-tenancy.md#from-the-request-a-resolver)**.

## What the interceptors do

- **`WritableChildrenInterceptor`** — first of all: hands a held collection EF Core can fill, and asks the domain's
  rules of the save ([what every save asks](domain.md#what-every-save-asks)) before any other interceptor touches a row.
- **`ProjectionInterceptor`** — next: raises each [declared projection](domain.md#declared-projections-projects)'s event onto
  the rows the save changed, before the outbox and the publish read the events.
- **`AuditingInterceptor`** — stamps `CreatedAt`/`UpdatedAt` (a `Moment` of now, from an injectable `TimeProvider`) and
  increments each aggregate's `Version` on update, so the stored token changes (SQLite has no rowversion).
  It also refuses, before anything is written, a write to an archived aggregate (anything but `Restore`) and any write in
  an archived tenant: `Archived`.
- **`DomainEventInterceptor`**: after the change commits, publishes each entity's `DomainEvents`
  through `IDispatcher.Publish` (in a fresh scope) and clears them, so every `[Immediate]` handler and component reacts in memory.
  A durable `On(E e)` is not run here: [`Rask.Outbox`](outbox.md)'s interceptor stored it in the save's own
  transaction, reading the same events. The events are cleared only after the commit, so the order of the two
  interceptors doesn't matter. With no `AddRaskCqrs()` there is nothing to reach, and nothing is published.

## Non-overlapping ranges

A chip held by a driver, a room booked by the hour, a price valid for a period — the rule is always the same: **two
rows that share a key may not cover the same moment**. A `UNIQUE` index cannot say it — it only stops *identical*
rows, so `100–200` and `150–250` both sail through. The range's value object says it of itself, exactly as a
[unique value](#unique-values) does — `Exclusive<…>`, and every provider holds it:

```csharp
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode, Tenant>;
public sealed partial record Booking(DateTime From, DateTime? To) : Range(From, To), Exclusive<Room>;
```

No two rows that share what the type arguments name may share a moment of the range. The arguments (up to four) are:

- **the tenant** — the type the aggregate's `IBelongsTo<Tenant>` names. On a child it is its root's tenant, the
  [copy of `TenantId`](multi-tenancy.md#the-childs-copy-of-the-tenant) every child row keeps;
- **an aggregate the row references** (its one `BelongsTo<X>` / `XId`) or **a child's parent** — `Exclusive<Room>`;
- **a value type the row holds in exactly one property** — `ChipCode` held by `Chip.Code`.

The tenant is explicit: with no tenant argument the rule holds **across tenants**, on purpose and with no warning;
`Exclusive` alone is across every row. Every property of an aggregate or child that holds the range type gets the
rule, and the range must be a value object of two columns — a record deriving from `Range` (or a `DateRange`).

A rule that holds only some rows says so on the range too, `ExclusiveWhen<TEntity>`, the same way
[`UniqueWhen<TEntity>`](#unique-values) does:

```csharp
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To),
    Exclusive<ChipCode, Tenant>, ExclusiveWhen<Chip>
{
    public static Expression<Func<Chip, bool>> When => c => c.DriverId != null;   // only the chips a driver holds
}
```

`When` is the rows the rule holds: the row's own columns compared with constants, joined by `&&`, as a filtered
index reads them — anything else is [RASK324](diagnostics.md#rask324). Holding a conditioned range on another entity
is [RASK327](diagnostics.md#rask327); a range whose type arguments say no key (not a range, a type the row neither
belongs to, references nor holds once, a type held twice) is [RASK323](diagnostics.md#rask323).

A save that breaks it is refused **under the range's field** (`Period`) with **the catalog's `ValidationOverlapsWith`,
naming the row it overlaps** — "This period overlaps ABC-123, 3/1/2026 –
3/10/2026." ("Ütközik ezzel: ABC-123, 2026. 03. 01. – 2026. 03. 10.") — so the reader sees what to fix: an
`UnprocessableContent`, as a unique value's duplicate is, shown where the user typed. The row is named by its title —
its [`[Title]`](#row-titles) member, else its `Name`, else its type's name — and a child row by its aggregate's (the
driver that holds the chip); the period as `Format.Value` writes it, an open end "3/1/2026 – open-ended" (`RangeOpenEnded`).
A row of a child entity is refused **under the collection that holds it** (`Chips`), with the range marked
(`Chips[2].Period`). A form's dry run asks the rule before anything is written; a save is held by the database, and
when it refuses, the row it met is looked up after the save's transaction ended — through a fresh context of the same
type and options, the same question the dry run asks — and named the same way. Only when nothing is found is the
refusal **the catalog's `ValidationOverlaps`** ("This period overlaps another one."): another save got there at the same
moment and is not visible yet, a write that never went through a save (`ExecuteUpdate`), or a context whose constructor
takes more than its options. Two saves at the same moment never both get through.

- **What stood may stand.** A rule asks a new row, and a changed row whose change is the rule's — its key, its range,
  or whether the rule holds it at all — in the dry run and in the database alike. On SQL Server and SQLite, overlaps a
  table held before the rule was added stay — two rows of one key and one start too, which a new row could never be —
  and an edit of another column of such a row goes through; moving its range is asked. PostgreSQL's exclusion constraint cannot be added over an existing overlap at all (below): clean those first.
- **A row with a still-empty tenant copy** (an older release wrote it during a deploy) conflicts with nothing until its
  aggregate saves it again.

What counts as an overlap is PostgreSQL's, on all three databases, and follows the range's own meaning:

- **Half-open, `[from, to)`, for a `Range`.** A hold ending at 10:00 on the 5th and one starting then are neighbours,
  not a conflict. An empty range (`from` = `to`) overlaps nothing.
- **Whole days, `[from, to]`, for a `DateRange`.** Its `To` is its last day, so `[1st..10th]` and `[10th..20th]` share
  the 10th and conflict; `[1st..10th]` and `[11th..20th]` do not (PostgreSQL's `daterange(from, to, '[]')`).
- **A null end is open**: the row holds from its start for ever, and overlaps every later range of its key. A
  `Range` answers the same question of one moment: `period.Contains(Clock.Now)` — from the start, inclusive, to the
  end, exclusive.
- **A key holding a null conflicts with nothing** — a booking with no room is no room's.
- **The key compares as the app's language says**: its text columns compare case aside, so `C-1` and `c-1` are one
  chip on every provider, and `árvíz` stays apart from `arviz`.
- **Only the rows the rule holds count**: its `ExclusiveWhen<TEntity>` condition (a filtered index's subset —
  columns compared with constants, joined by `&&`). An archived row still counts, as the database's index counts it.

An entity may hold several ranges, each with its rule. Each is one database object named `xc_{table}_{key columns}_{start column}`:

| Database | Holds it as |
| --- | --- |
| **PostgreSQL** | `EXCLUDE USING gist (key WITH =, …, tstzrange(from, to, '[)') WITH &&) WHERE (…)` — the migration creates the `btree_gist` extension first (`IF NOT EXISTS`; a trusted extension the database's owner may create). The range is the start column's type: `tstzrange`, `tsrange`, `daterange`, `int4range`, `int8range` or `numrange`. A refusal is SQLSTATE `23P01` naming the constraint. |
| **SQL Server** | an index over the key and the start, and an `AFTER INSERT, UPDATE` trigger that looks for an overlapping row under `UPDLOCK, HOLDLOCK` — the key's range stays locked to the end of the transaction, so a second save waits for the first and then sees its row (or is chosen as a deadlock's victim) — and `THROW`s error 51101 with the rule's name. It asks only the rows the statement inserts, and those whose key or range it changes or that enter the rule's rows (compared with `deleted`). EF Core is told the table has a trigger, so it saves without the `OUTPUT` clause a trigger refuses. |
| **SQLite** | an index and an `AFTER INSERT` / `AFTER UPDATE OF` (the key, the range and the columns the rule's rows read) trigger pair that `RAISE(ABORT, 'rask no overlap: …')`, written again at the end of every migration that touches the table, since SQLite rebuilds a table to alter it and takes its triggers with it. |

**It arrives through migrations.** Adding a rule to an existing table is a migration of its own, even when no column
changes; removing one drops it; changing one, or a column under it, drops it first and creates it again last. Rows
already in the table are checked as the rule is created on PostgreSQL (the `ALTER TABLE … ADD CONSTRAINT` fails on an
existing overlap) and are not re-checked on SQL Server and SQLite — find existing overlaps with a query and clean them
before the migration.

Requires the Rask providers — `UseRaskSqlite`, `UseRaskSqlServer` or `UseRaskPostgres`, whose migrations write the
rule. On any other — a plain `UseSqlite`, `UseSqlServer` or `UseNpgsql` — the rule would be silently ignored, so
`AddRaskData<TContext>` **refuses to boot** instead ("X declares an exclusive range, but … does not enforce it"). The rule is read by Rask's conventions, which every `RaskDbContext`
applies; a plain `DbContext` calls `ModelRegistry.ApplyConventions(configurationBuilder)` in its `ConfigureConventions`.
It composes with [`Rask:Sqlite:StrictTables`](sqlite.md#strict-tables--making-the-store-enforce-your-types).

### Row titles

What a sentence about one row calls it — the row an overlap meets — is its **title**: the member marked `[Title]`
(`[Title] public Plate Plate { get; private set; }`), else a `Name` member, else the type's display name
(`[Display(Name = "Sofőr")]`, else its name in words). A child row is named by its aggregate's title.

A row named by what it belongs to says so: `[Title] public BelongsTo<WharfOperator> Operator { get; private set; }`
names a shift by its operator's own title — "This period overlaps North Crew, …". Only a refusal pays for it: the
operator is read once, by its id, through the tenant in flight. When no row answers to the id — deleted, or another
tenant's — the shift is named by its type ("Dock shift"), never by the id and never by another tenant's name.

## Full-text search

A search box over your models wants ranked, word-aware matching, not `Contains` — which is a
`LIKE '%…%'` scan that cannot rank and misses `kérés` for `keres`. Declare which text is searchable, and
the migration creates a real full-text index:

```csharp
modelBuilder.Entity<Product>().HasFullTextSearch(p => new { p.Name, p.Description });
```

Then search from the read face or a context:

```csharp
await Product.Search(query).Where(p => p.Active).Take(20);
await db.Set<Product>().Search(query).CountAsync();
await Product.Search(query).Skip(20).Take(20);      // a table's second page, best match first
```

`Search(text)` keeps every row containing all of the typed words — any order, any case, diacritics
ignored, the last word as a prefix — **best match first**, and keeps composing; a later `OrderBy`
replaces the rank order. The text is always words, never query syntax, so nothing a user types can break
the query. `FullText.Highlight(p.Name)` and `FullText.Snippet(p.Description)` inside a `Select` return the
matched terms marked, for the page to wrap in `<mark>` ([how](full-text-search.md#showing-why-each-row-matched)).

It runs on **SQLite** (`UseRaskSqlite`, or a plain `UseSqlite` plus `UseRaskFullTextSearch()`), **in the
browser** on the same FTS5 index, and on **PostgreSQL** (`UseRaskPostgres`, a generated `tsvector` column with a
GIN index). The database keeps the index current, so raw SQL and other processes are searchable too. On SQL
Server `AddRaskData<TContext>` **refuses to boot** rather than letting the first search fail. How it works on
each, the tokenizers and the costs: **[Full-text search](full-text-search.md)**.

A filter on a value inside a JSON column gets an index the same way — `HasJsonIndex(o => o.Meta.Status)`, on
SQLite: see [Rask.SQLite](sqlite.md#indexing-a-value-inside-a-json-column).

## Migrations apply themselves on start

Change the model, add a migration, start the app:

```bash
rask db add AddProducts     # writes Migrations/…_AddProducts.cs — commit it with the code
dotnet run                  # applies it, then starts
```

A `RaskApp` applies its pending migrations when it starts — to `RaskAppDbContext`, or to your own context if you
registered one — before any battery's worker runs and before the web server listens, so `/health` never answers
Healthy over a database that isn't migrated yet. A fresh clone or a fresh deploy needs `dotnet run` and nothing else.
A `rask dev` session that is already running picks the new migration up the next time it restarts.

What it refuses to guess:

- **No migrations at all** — the app starts, leaves the database alone and logs *"RaskAppDbContext has no migrations
  yet, so the database was left as it is. Create the first one with `rask db add Init`…"*. It never creates the schema
  with `EnsureCreated`, which no later migration could evolve. (`rask new` adds `Init` for you.)
- **A model changed since the last migration** — the start fails: *"The RaskAppDbContext model has changed since its
  last migration, so the database cannot be brought up to date. Add a migration for the change with
  `rask db add <Name>` and start the app again…"*. Silently running on an un-migrated model is the bug this prevents.
- **A migration that fails** stops the start with EF's error and the migration's name, rather than serving on half a
  schema.

Two instances starting together are safe: EF Core takes its migration lock on every provider — `sp_getapplock` on SQL
Server, a table lock on PostgreSQL, a lock table on SQLite — so each migration runs once.

When something else applies migrations — a release pipeline running `rask db update` or an idempotent SQL script —
turn it off:

```csharp
app.Configure(c => c.MigrateOnStart = false);
```

or set `Rask:Database:MigrateOnStart` to `false` (`Rask__Database__MigrateOnStart=false` in the environment). The code
line wins over the setting — and it decides whether anything applies at start, so with it off a
`c.Data.OwnsSchema(…)` beside it takes nothing over either. A host wired by hand (`AddRask()` + `MapRask<TApp>()`)
migrates on start only when its `AddRaskData<TContext>(…)` says `.OwnsSchema()`.

The release step itself can be the app: `dotnet App.dll rask db migrate` builds the host without starting it, applies
the pending migrations the way a start would (`OwnsSchema` included), runs their [data steps](data-writes.md#moving-data-in-c-with-bdata),
and exits — with `MigrateOnStart` on or off. `dotnet App.dll rask db pending` lists the migrations the database has not
had, one a line, in the order they apply; one that rewrites what the rows hold (and so no older version of the app may
run beside) ends in ` exclusive` — what [`rask deploy`](deployment.md#one-command-deploy--rask-deploy) asks a new image
before it starts it. A host wired by hand answers them too (`AddRask()` or `AddRaskData(…).OwnsSchema(…)` puts them in
front of its start): the command runs and the process exits with its code, before any hosted service, migration or
the web server starts. An app with no migrations of its own (no database, or no `OwnsSchema`) has none pending.

### What leaves the model: kept one migration, dropped by the next

A deploy is blue-green: the new release's migrations run while the release before still serves, so a migration must
not drop a column — or a table — that release still writes or reads. Rask splits the drop into two migrations by
itself; you write nothing.

- **The first migration after a property (or an entity) leaves the model keeps its column (or table)**, and the snapshot
  marks it `Rask:Retired`. This release never reads or writes it; the release before goes on doing both.
- **A `NOT NULL` column stays `NOT NULL` and gets a default.** This release's inserts leave the column out, and the release
  before still reads those rows, through a property that is never null: a `NULL` there would throw *"The data is NULL"* in
  every query that meets one. The default is a value it can read:

  | The column holds | A row this release adds has |
  |---|---|
  | a moment (`Moment`, `DateTime`, `DateTimeOffset`) · a day | now · today, in UTC, by the database's clock |
  | a number · a `bool` · a time | `0` · `false` · `00:00` |
  | a text, or a value object over one | the empty text |
  | an enum as its number · as its name | `0` · its first name¹ |
  | a `Guid`, bytes | all zeros, none |
  | a list — `List<string>`, a JSON document of many | an empty one |
  | anything with a default of its own | that default |

  ¹ Read off the snapshot, which keeps it from this version of Rask on. In a snapshot made by an older one the column is
  a plain text, so the default is the empty text, which an enum's converter refuses: change it in the migration.

  It is a **placeholder**: readable, not true. The migration says what each one is, in a comment before the column's mark —
  `/* Rask: the release before reads SYSUTCDATETIME() in CreatedAt of a row this one adds. */`. Change the `defaultValueSql:`
  there when the release before would act on it — an app's own converter that refuses an empty text, say.
- **Where no value is safe, the migration says so.** A foreign key, a column of a unique key, a discriminator, a column a
  check constraint reads, one JSON value object, a type Rask does not know: the column is relaxed to `NULL`, and the
  comment reads `/* Rask: WARNING, no default is safe for depot_id, a foreign key: … */`. The release before fails on every
  query that meets a row this release added. Keep the property for one more release, write a default of your own into the migration, or
  have the old release stopped first ([`b.Exclusive("…")`](#moving-an-apps-int-keys-to-guid)).
- **A table keeps everything but its foreign keys**: its columns, its rows — seeded ones too — and its indexes, so a unique
  one still refuses what the release before adds twice. Its foreign keys go, or they would refuse this release's deletes.
- **The next migration you scaffold drops it.** Its snapshot already says the column is retired. Until you scaffold one,
  the model has no pending change: a retired column waiting for its drop is not a missing migration.
- **A property that only moved to a new column — a rename — is copied.** The migration adds the new column, copies the
  old one into it, and retires the old one the same way. While both releases run, each writes its own column alone: the
  release before reads the placeholder under the old name of a row this release adds (an empty text, `0`, now), and this
  one reads the new column's default for a row the release before adds. Good enough for a label on a list; where either
  release acts on the value — an amount, a status — do not rename in place: add the new property, write both for one
  release, and drop the old one in the next. What the release before wrote during the overlap is still in the old column:
  the migration that drops it does not copy it again, as it cannot tell it from a value cleared since, so copy it
  yourself before you apply that one (`b.Sql("UPDATE crates SET title = label WHERE title = ''")`). A soft delete's `DeletedAt` beside a new `ArchivedAt` is copied
  into it (the rows it hid are archived). The copy runs again right before the drop, for rows the old release stamped
  during the overlap.
- **Expand and contract in one run are refused.** Applying both in one `rask db update`, start-up migration or SQL script fails, and
  says to deploy the first one on its own:
  *"This migration drops crates.note, and the migration that retired it ran in this same run. Deploy the migration that
  retired it first, on its own…"*. Two scaffolds in one release ship together, so deploy each on its own.
- **A soft delete's rows.** When a `DeletedAt` leaves a table that keeps no `ArchivedAt`, the rows it hid would come back.
  On Rask.Auth's own tables (`auth_sessions`, `auth_passkeys`) the migration deletes them, at both steps. On an app's
  table the migration fails while any are left — *"crates still holds rows its soft delete hid (DeletedAt set)… Keep them
  archived (declare `public Moment? ArchivedAt { get; }`) or delete them (`X.DeleteWhere(x => …)`) first"* — and Rask
  deletes none of them.

### A running number: the migration numbers the table

A [`b.Numbered(…)`](data-writes.md#a-running-number) numbering declared on a table that already has rows, or whose
rules change (`within`, `by`, `skip`, `Same`, `SkipWhen`), is numbered by the next migration: the snapshot keeps each
numbering's rules on its property, `rask db add` writes one exclusive step for the column, and the provider turns it into
one set-based `UPDATE` (`ROW_NUMBER()` per group in the declared order, skipped rows none, a `Same` row its fill's
number) in the migration's transaction, writing only the numbers that changed. There is no hand `Renumber`: every write
goes through a save. The first migration after an upgrade to this Rask finds no rules in the snapshot, and numbers
every numbered table once.

### Rask's names: the next migration renames

A database made before Rask named the model has EF Core's names (`Fuelings`, `PistolId`, `IX_Fuelings_PistolId`), or
the ones its `Configure` stated. Once those lines are gone, the next migration moves it to
[Rask's names](#names-rasks-own-in-postgresqls-style) — and only renames, nothing dropped or added, so no row moves:

```bash
rask db add RaskNames      # RenameTable, RenameColumn, RenameIndex — and each key renamed in place
```

EF Core has no operation that renames a primary, foreign or unique key, and writes a drop and an add for one; Rask's
migration differ turns each such pair — the same key of the same entity, over the same properties — into the
database's own rename: `ALTER TABLE … RENAME CONSTRAINT` on PostgreSQL, `sp_rename … 'OBJECT'` on SQL Server. SQLite
checks no constraint by name, so there the pair is left out rather than rebuilding the table for a name. SQLite also
refuses a rename that changes only a name's case (`Fuelings` → `fuelings`, `Id` → `id`), so there it goes through
a name of its own (`Fuelings_rask_renamed`) in two steps; a SQL Server default constraint is renamed in place too,
found by its column, whatever the server named it. Read the
migration before it runs: anything that is not a rename is a change the model made besides the names.

A step at a time works too: keep a table's old names with `ToTable`/`HasColumnName` until its turn, or restate the old
pattern for the whole app (`c.TableNames(t => t.AsDeclared).ColumnNames(n => n.AsDeclared).ConstraintNames(_ => null)`)
and drop it later. Raw SQL, views and reports that name the old tables and columns change with them.

### Keys and indexes the database has already

A migration snapshot can lose an object the database still has — one an older Rask did not write down, or a snapshot
merged by hand — and the next migration then adds it again. For the keys and indexes Rask's own conventions make, that
is no error: the tenant's key (`TenantId → Tenant`), a `BelongsTo`'s key, the index over either's columns, and the
[index every tenant's aggregate gets](multi-tenancy.md#every-tenant-table-is-indexed-by-its-tenant), added to a table
already there, carry `.Annotation("Rask:IfMissing", true)` in the migration file, and each provider adds them
only when the database has none of that name:

| Provider | What the migration runs | When the object is there |
|---|---|---|
| SQL Server | `IF OBJECT_ID(N'[dbo].[FK_…]', N'F') IS NULL BEGIN ALTER TABLE … END` (`sys.indexes` for an index) | `PRINT N'Rask: the foreign key FK_… is on dbo.Driver already, so the migration kept it.'` |
| PostgreSQL | a `DO` block that looks in `pg_constraint` (`to_regclass` for an index) | `RAISE NOTICE` with the same line |
| SQLite | `CREATE INDEX IF NOT EXISTS …` (a key is part of its table, which SQLite rebuilds) | nothing |

Only those: a key or an index your own configuration wrote (`HasOne(…).HasForeignKey(…)`, `HasIndex(…)`), and anything
on a table the migration creates, is added as EF Core writes it — a name the database already has still stops the
migration there, as it should. The check is by name: an object of the same name but another shape is kept as it is, so
read the migration's log on its first run against a database that drifted.

### Taking over an existing schema

An app moving onto Rask has a live database its new migrations did not make. Their first migration — the baseline —
makes the schema that database already has, so there it must only be *written down* as applied; running it would fail
on tables that exist. `OwnsSchema` says so — on the Data battery of a `RaskApp`, which applies its migrations as it
starts anyway:

```csharp
app.Configure(c => c.Data.OwnsSchema(s => s.TakesOverFrom("Init").WhenTable("Users").Patience(10.Minutes)));
```

or on the context a hand-wired host registered — the same word and the same `s => …` steps:

```csharp
// Before: a SchemaOwner class of the app's own — sp_getapplock, a raw OBJECT_ID check, a hand-built history row,
// SetCommandTimeout — called from Program.cs after Build(), and an *AtDesignTime factory beside it.
builder.Services.AddRaskData<ShopContext>(o => o.UseSqlServer(connection));
await SchemaOwner.Take(app.Services.GetRequiredService<IDbContextFactory<ShopContext>>(), app.Logger);

// After
builder.Services.AddRaskData<ShopContext>(o => o.UseSqlServer(connection))
    .OwnsSchema(s => s.TakesOverFrom("WallClockMoments").WhenTable("Tenant").Patience(20.Minutes));
```

As the host starts — before any hosted service and before the web server — it takes EF Core's migration lock, so of a
blue and a green starting together only one writes anything, and:

| The database | What happens |
|---|---|
| does not exist, or has no `Tenant` table | made by the migrations from the first, as for any new database |
| has `Tenant`, and its history shows `WallClockMoments` applied | the baseline is written down as applied; the migrations after it run |
| has `Tenant`, but no `WallClockMoments` in its history | the start stops: its schema is not the one the baseline describes |
| already has the baseline in its history | nothing to take over; pending migrations run |

Each step is optional:

- **`WhenTable("Tenant")`** — a table the baseline creates. Alone, it takes over a database that has the table even
  with no migration history at all (a schema made by `EnsureCreated`, by hand, or by another tool).
- **`TakesOverFrom("WallClockMoments")`** — the last migration of the set the baseline replaces, by its full id or just
  its name (any moment matches). Alone, a history that shows it applied is proof enough; with `WhenTable`, it is the
  guard in the third row above.
- **`Patience(20.Minutes)`** — the command timeout each migration runs with, instead of the provider's thirty seconds:
  a migration that moves the data takes minutes.

On a hand-wired host, `.OwnsSchema()` with nothing in it just applies the pending migrations on start. The checks a
`RaskApp` makes hold here too: no migrations is a warning, a model changed since its last migration stops the start.

On a `RaskApp`, `c.Data.OwnsSchema(…)` says *how* the migrations apply and `MigrateOnStart` says *whether*: with
`c.MigrateOnStart = false` or `Rask:Database:MigrateOnStart=false`, nothing is applied or taken over at start — the
release step running `rask db update` owns the schema then. Beside `c.Data.Off()` it refuses the start, naming
both: there is no schema to own.

### Moving an app's own context to `RaskAppDbContext`

An app that registered a context of its own (`AddRaskData<ShopContext>(…)`, a `ShopContext : RaskDbContext` that
maps a battery or two) moves to `RaskApp`'s, which maps every aggregate and every battery's tables. The database keeps
its schema and its migration history: `__EFMigrationsHistory` records a migration's id and EF Core's version, never
the context, and EF finds an app's migrations and its snapshot by their `[DbContext(typeof(…))]` attribute. So the
move is the attribute, and one migration:

```bash
# 1. Every migration, its designer file and the snapshot name the new context (the ids and the files stay).
sed -i '' 's/typeof(ShopContext)/typeof(RaskAppDbContext)/' Migrations/*.cs   # GNU sed: sed -i 's/…/…/'
# 2. Delete ShopContext.cs, and the AddRaskData<ShopContext>(…) / AddRaskOutbox<ShopContext>() / … lines in Program.cs.
# 3. The battery tables the old context did not map (the cache's, the mail queue's, …), diffed against the same snapshot.
rask db add RaskAppBatteries
```

Until step 3 the start stops at the model check, naming `rask db add`: the model has the batteries' tables, the
snapshot does not. The snapshot keeps its class name (`ShopContextModelSnapshot`); EF finds it by the attribute and
updates it in place. A migration left naming the old context does not compile once the context is deleted, so none is
silently skipped. What the old context's `OnModelCreating` said about the aggregates moves to each aggregate's own
`Configure(EntityTypeBuilder<T>)`; a `SaveChangesAsync` override becomes an `ISaveChangesInterceptor` on
`app.Services`, which `RaskAppDbContext` picks up. `SqlServerContextMoveTests` (Rask.Providers.E2E.Tests) holds this on SQL
Server: the database the old context migrated has no pending migration under `RaskAppDbContext`, keeps
its rows, and gets only the next one.

### Migrations with plain `dotnet ef`

`rask db add Name` is `dotnet ef migrations add Name` with the project filled in, and nothing else: it hands EF no
provider and no connection string. So the EF Core tools work on their own too:

```bash
dotnet ef migrations add AddProducts
dotnet ef database update
```

How EF gets the context depends on whose it is:

- **`RaskAppDbContext`** — an app with no context of its own. EF runs Program.cs up to `Build()` and takes the
  context from the container. That is on purpose: its tables follow what Program.cs says
  (`c.Data.Off()`, the database provider), which only Program.cs can say. Nothing in it connects before `Run`, so this works on any machine.
- **A context of your own** — Rask generates an internal `IDesignTimeDbContextFactory<YourContext>` beside it, and EF
  uses that **without running Program.cs**. A host that cannot start on a developer's machine — a vault it reads, a
  database it migrates as it starts — still gets migrations.

The generated factory reads the configuration the app starts with, in the same order: appsettings.json,
appsettings.{Environment}.json, user secrets in Development, environment variables, and arguments after `--`.
`dotnet ef` runs as Development; `dotnet ef migrations add X -- --environment Production` reads Production's
settings instead. It opens the database through `UseRaskDatabase`, as the app's own registration does: the provider
`Rask:Database:Provider` names (SQLite when it names none), at `Rask:ConnectionStrings:App`, tuned by `Rask:Sqlite`,
`Rask:Postgres` or `Rask:SqlServer`. What goes wrong says what to set: an unknown provider, a missing connection
string, or `postgres` without the Rask.Postgres package each stop the command with the same sentence the app would
start with.

A host wired by hand chooses its provider in code — `AddRaskData<ShopContext>(o => o.UseSqlServer(connection))` — and
`dotnet ef` does not run that code. So there the factory requires the setting, and stops naming it rather than
writing SQLite migrations for a SQL Server database:

```csharp
// Before: a factory of the app's own, beside the context
public sealed class ShopContextAtDesignTime : IDesignTimeDbContextFactory<ShopContext>
{
    public ShopContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ShopContext>().UseSqlServer("Server=nobody;Database=nothing").Options);
}
```

```jsonc
// After: the class is deleted, and appsettings.json says what it said
{
  "Rask": {
    "Database": { "Provider": "sqlserver" },
    "ConnectionStrings": { "App": "Server=nobody;Database=nothing;Encrypt=false" }  // never opened by migrations add
  }
}
```

A factory you write yourself still wins: when the project declares an `IDesignTimeDbContextFactory<T>`, none is
generated for `T`. Keep one when design time needs more than configuration says — a SQL Server compatibility level,
an extension like NetTopologySuite, a `MigrationsAssembly` the callback sets.

## Choosing the database

An app picks its database in configuration, not in code. `Rask:Database:Provider` names it — `sqlite` (the
default), `postgres` or `sqlserver` — and `Rask:ConnectionStrings:App` says where it is:

```jsonc
{
  "Rask": {
    "Database": { "Provider": "postgres" },
    "ConnectionStrings": { "App": "Host=db;Database=shop;Username=shop;Password=…" }
  }
}
```

`RaskApp` reads it for you. SQLite and SQL Server come with `Rask.Server`; **PostgreSQL is a package you add**,
`dotnet add package Rask.Postgres` ([below](#postgresql)), so an app on SQLite or SQL Server never restores Npgsql.
`Rask.Server` finds it by name rather than depending on it. With the setting on `postgres` and the package missing, the app fails at start with one sentence: add the Rask.Postgres package. An app with a context of its own
registers it with `UseRaskDatabase(sp)`, which opens whichever provider the setting names:

```csharp
builder.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseRaskDatabase(sp)
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
```

Each provider still tunes itself from its own section — `Rask:Sqlite`, `Rask:Postgres`, `Rask:SqlServer` — so
`UseRaskDatabase` takes no options. Call `UseRaskPostgres(sp, o => …)` directly when a callback has to set something
configuration cannot.

What changes with the database, in a `RaskApp`:

| | SQLite | PostgreSQL or SQL Server |
| --- | --- | --- |
| No `Rask:ConnectionStrings:App` | falls back to `app.db` | fails, naming the key |
| The durable log | `logs.db`, a file of its own | the `log_entries` table in the app database |
| Snapshots | on by default | left out; configuring them refuses the start |
| Litestream | on when `Rask:Litestream:ReplicaUrl` is set | setting it refuses the start |

An app whose own context opens a different database than the setting names — a `Program.cs` still calling
`UseRaskSqlite(sp)` after the setting moved to `postgres` — fails at start, naming the call to use. Migrations are
provider-specific, so moving an existing app means generating its migrations against the new provider.

Moving an existing app is more than the setting:

- **Snapshots stop** on a server database — there is no SQLite file to copy — and the dashboard lists them as not
  configured; back the database up with its own tools. A `Rask:Litestream` replica URL refuses the start there, so
  delete it.
- **A context of your own** follows the setting through `UseRaskDatabase(sp)`, and on a server database it also maps
  the log table — `modelBuilder.AddRaskLogging()` — because that is where `RaskApp` keeps the log. A context that
  does not is told the line at start.
- **An app scaffolded by `rask new`** is a `RaskApp` on `RaskAppDbContext`, so the setting and a connection string
  are the whole switch — plus `dotnet add package Rask.Postgres` for PostgreSQL (`Rask.Server` carries SQL Server). Its `appsettings.json` has a
  `Rask:Snapshots` section, so delete that, as above, and regenerate the migrations against the new provider.
- **`rask deploy` does not know about providers yet.** It points `Rask:ConnectionStrings:App` at a SQLite file on its
  volume, so deploy a server-database app another way for now.

## PostgreSQL

SQLite is the default and, for most single-developer products, the right answer for a long time. When one box
is no longer enough — a managed database, several app instances — `Rask.Postgres` is the provider package:

```csharp
builder.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseRaskPostgres(sp)
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
```

The connection string is `Rask:ConnectionStrings:App` — in production usually the whole string, password
included, as `Rask__ConnectionStrings__App` in the environment — and a missing one is an error naming that key.

**Supported servers: PostgreSQL 18 and 19.** 18 is the floor: it is the first whose `LIKE` takes a nondeterministic
collation, which [the app's language](#app-wide-model-rules-one-iraskmodel) and `x.Loosely()` rely on,
so a migration that creates one on an older server stops at that statement and says so. The provider suite runs on the newest 19.x and on
the newest 18.x on every change that reaches the data stack.

> **A package of its own, at Rask's version.** `Rask.Postgres` ships stable, at the same version as every other Rask
> package, on Npgsql's stable EF Core 11 provider. It stays out of `Rask.Server`, which finds it by name, so only a
> Postgres app restores Npgsql. The provider asks for EF Core `[11.0.0, 12.0.0)`, the line the rest of Rask is on, so
> a Postgres app restores without a warning to silence.
>
> | Package an app references itself | Pin | Forced by Rask's dependency ranges? |
> | --- | --- | --- |
> | `Microsoft.EntityFrameworkCore`, `.Relational`, `.Sqlite`, `.SqlServer`, `.Design`, `.Tools` | `11.0.0` | Yes, as a floor: Rask asks for at least `11.0.0`. Lower fails with NU1605. |
> | `Microsoft.Extensions.*`, `Microsoft.AspNetCore.*`, `Microsoft.Data.Sqlite` | `11.0.0` | A floor too; most `Microsoft.Extensions.*` abstractions now ship in .NET 11 itself and need no reference. |
> | `Npgsql.EntityFrameworkCore.PostgreSQL` (Postgres apps, through `Rask.Postgres`) | `11.0.0` | A floor: `Rask.Postgres` asks for at least `11.0.0`, and that provider takes any EF Core `11.x`. |

`UseRaskPostgres` is a drop-in for `UseNpgsql` that gives every session production timeouts —
`StatementTimeout` (30s), `LockTimeout` (10s, and it must stay below the statement timeout so lock contention
is not reported as a slow query), `IdleInTransactionSessionTimeout` (1m) — and turns on Npgsql's
transient-failure retrying (`Retry`). Each is `Rask:Postgres` in `appsettings.json` (`"StatementTimeout":
"00:00:10"`, `"Retry": { "MaxCount": 3 }`); a callback — `UseRaskPostgres(sp, p => …)` — runs after the
section and wins. The timeouts travel as startup parameters in the connection string, so
they are the session's defaults: they survive the pool resetting a returned connection, add no round trip per
query, and reach code that opens the `DbConnection` itself. Behind PgBouncer in transaction mode, add `options`
to its `ignore_startup_parameters`, or set the timeouts to `TimeSpan.Zero` and configure them on the role.

Everything in this guide works unchanged: the interceptors, the ambient `Db`, bulk insert (which spells its
SQL through the provider), [multi-tenancy](multi-tenancy.md), and the jobs, mail, outbox and cache batteries,
whose leased claim is proven against a real server. [Full-text search](full-text-search.md#postgresql) works
too — the same `HasFullTextSearch` and `Search(text)`, on a stored generated `tsvector` column with a GIN index
that PostgreSQL keeps current itself, with no triggers. Three things change:

- **Retrying refuses a transaction you open yourself** outside the execution strategy. Wrap a hand-written
  `BeginTransaction` in `context.Database.CreateExecutionStrategy().ExecuteAsync(...)`, or set
  `Rask:Postgres:Retry:Enabled` to `false`.
- **The file-shaped batteries do not apply.** Litestream and snapshots replicate or copy a SQLite file, and
  there is no file — back up with your provider's snapshots or `pg_dump`.
- **`HasJsonIndex` is SQLite-only for now.** A context that declares one on PostgreSQL is refused at boot rather than
  left to scan silently.

## SQL Server

When SQL Server is already the house database, `Rask.SqlServer` is the provider package:

```csharp
builder.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseRaskSqlServer(sp)
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
```

The connection string is `Rask:ConnectionStrings:App` (`Rask__ConnectionStrings__App` in the environment), and a
missing one is an error naming that key.

`UseRaskSqlServer` is a drop-in for `UseSqlServer`. SQL Server has no server-side statement timeout, so the
ceiling on a runaway query is the client `CommandTimeout` (30s). On every connection EF opens it sends
`SET XACT_ABORT ON` — so a run-time error rolls the whole transaction back instead of leaving it open with its
locks — and `SET LOCK_TIMEOUT` (10s, below the command timeout, so lock contention is not reported as a slow
query). Those go as one batch per open: SQL Server takes no session settings in the connection string, and
SqlClient resets them on every pooled open. Retrying (`Retry`) is SQL Server's own strategy. `SplitQueries`
loads several included collections as one statement each rather than one join — for every context that reads
the section, the generated read faces among them; a single query still picks with `AsSplitQuery()`. Each is
`Rask:SqlServer` in `appsettings.json` (`"LockTimeout": "00:00:03"`, `"Retry": { "MaxCount": 3 }`); a callback —
`UseRaskSqlServer(sp, s => …)` — runs after the section and wins.

**The compatibility level is the server's.** EF Core writes its SQL for a compatibility level, and its own default
is a guess at the newest server — wrong for a database still at 150 on SQL Server 2019 or Azure SQL Edge, and behind
one at 170 on SQL Server 2025. `UseRaskSqlServer` asks the server instead, the first time it sees a connection string:
the database's own level (`sys.databases` for `DB_NAME()`), or, before the database exists, the level the server's
version gives a new one (2025 → 170, 2022 → 160, 2019 and Azure SQL Edge → 150). The answer is kept for the process,
so a context is never a round trip; two contexts starting together send one probe, on an unpooled connection with a
5-second connect timeout. A server it cannot reach — an offline `dotnet ef`, a host starting before its database —
leaves EF Core's default, is logged once as a warning, and is asked again 30 seconds later; a context built
meanwhile keeps the default, so `AddDbContextFactory`'s options, built once, keep it until the app restarts. Pin it
with `Rask:SqlServer:CompatibilityLevel` (`"CompatibilityLevel": 170`, or `s => s.CompatibilityLevel = 170`), which
asks nothing — the one choice for Azure SQL Database before its database exists, since it reports no version to map.
An app needs no `UseCompatibilityLevel` of its own. The level changes no column: a JSON column (a value collection, a
`ToJson()` type) stays `nvarchar(max)` at 170 too, where EF Core alone would switch it to the native `json` type.

**A list in a query is one parameter.** `ids.Contains(x.Id)` goes to SQL Server as one JSON parameter read by
`OPENJSON`, so lists of every length share one cached plan. EF Core's own default sends a parameter per value, padded
to buckets (exact up to 5, then by tens to 150, by fifties to 750, …) — still a plan per bucket per statement, which
on one production app held 2,870 plans and 1.3 GB of the plan cache. SQL Server guesses an `OPENJSON` list at a fixed
size rather than reading its values; where one query's plan needs them, write `EF.Constant(ids).Contains(x.Id)`.
The list's values carry the database's default collation: a text column of an adopted schema declared with another
collation, compared with a list of strings, is refused (error 468) — compare it through `EF.Constant(names)`.
Below compatibility level 130 (SQL Server 2014 and older) there is no `OPENJSON`, and lists keep EF Core's default. PostgreSQL
already sends a list as one array parameter (`= ANY(@ids)`); SQLite keeps EF Core's padded parameters.

Both providers' limits are made for an app's queries, not its schema: the migrations `MigrateOnStart` applies run
on one connection with them lifted (`statement_timeout` and `lock_timeout` 0 on PostgreSQL, `LOCK_TIMEOUT -1` on
SQL Server), so a migration that rewrites a table, or waits behind the old instance's queries, is not killed
partway. The pool puts the session back as it came once the migrations are done.

Everything in this guide works unchanged except full-text search and `HasJsonIndex`,
which a context on SQL Server cannot declare — it is refused at boot, naming the declaration. Three things to
know, as on PostgreSQL:

- **Retrying refuses a transaction you open yourself** outside the execution strategy — wrap it in
  `context.Database.CreateExecutionStrategy().ExecuteAsync(...)`, or set `Rask:SqlServer:Retry:Enabled` to `false`.
- **Litestream and snapshots do not apply.** Back up with `BACKUP DATABASE` or your provider's snapshots.
- **Open connections through EF** (`context.Database.OpenConnectionAsync()`) in hand-written ADO code, or the
  session settings are not sent.

### Guid keys sort by time on every database

`ORDER BY Id`, keyset paging (`Where(x => x.Id > last)` — a typed id over a number or a `Guid` has `<`, `>`, `<=`,
`>=` and `CompareTo`), `Min`/`Max`, a join and `Contains(ids)` answer the same on SQL Server, PostgreSQL and SQLite,
in the order .NET's `Guid.CompareTo` gives — so the version-7 key Rask gives a new row (`Uuid.Create()`, inside a typed id
or a plain `Guid`) sorts by the time it was made, ids of one millisecond by the order they were made, and a clustered key stays
append-only. PostgreSQL's `uuid` and SQLite's text already compare that way; PostgreSQL has no
`min(uuid)` or `max(uuid)`, so `UseRaskPostgres` writes `Min`/`Max` of one over its text compared byte by byte
(`min(x::text COLLATE "C")::uuid`), which is the same order. SQL Server compares
a `uniqueidentifier`'s bytes in another order (10–15, 8, 9, 6, 7, 4, 5, 0–3), so on SQL Server Rask stores every
`uniqueidentifier` column — every `Guid`, `Guid?` and typed id over a `Guid`, keys and foreign keys alike, Rask's own
tables included — with its bytes rearranged so SQL Server's order is the id's. The id the app reads, writes, prints
and serializes is unchanged; a column of text (`nvarchar`, or a Guid stored as text) and JSON are left as they are.
No default is added: Rask assigns every key in the app.

It applies where Rask's migrations do — every `UseRaskSqlServer` context, a `RaskApp`'s, and a plain `DbContext` that
holds a battery's tables (`modelBuilder.AddRaskJobs()`, `AddRaskLogging()`) alike; a plain `UseSqlServer` context keeps
SQL Server's own layout. The model carries a `Rask:GuidOrder`
annotation, and **the first migration you add after upgrading rewrites the rows an existing database holds**, once —
every `uniqueidentifier` column of every table the context's migrations own, with the foreign keys between them
switched off while it runs and checked again after. A database the first migration creates needs none. Until that
migration exists, `MigrateOnStart` refuses to start the app (a pending model change), so the new code never reads
rows in the old layout; [`rask deploy`](deployment.md#one-command-deploy--rask-deploy) stops the old version before
the new one applies it.

A context without migrations gets no rewrite: one that `EnsureCreated()` makes on an empty database is in the stored
form from its first row, but a database it made before the upgrade still holds SQL Server's layout, and its rows read
back as other ids. Make such a database again, or rewrite each `uniqueidentifier` column with the T-SQL below before
the new version reads it.

**Raw SQL sees the stored form** — `FromSql`, Dapper, SSMS. EF's own parameters, `BulkInsert` and Rask's own
statements convert for you. In T-SQL, the stored form of an id's text is

```sql
DECLARE @r binary(16) = CONVERT(binary(16), REPLACE(@id, '-', ''), 2);
SELECT CAST(SUBSTRING(@r, 13, 4) + SUBSTRING(@r, 11, 2) + SUBSTRING(@r, 9, 2) + SUBSTRING(@r, 7, 2)
          + SUBSTRING(@r, 1, 6) AS uniqueidentifier);
```

and a column `[c]` still in SQL Server's native layout is rewritten to it (what the generated migration does) with

```sql
-- @n = CAST([c] AS binary(16))
CAST(SUBSTRING(@n, 13, 4) + SUBSTRING(@n, 11, 2) + SUBSTRING(@n, 9, 2) + SUBSTRING(@n, 8, 1) + SUBSTRING(@n, 7, 1)
   + SUBSTRING(@n, 4, 1) + SUBSTRING(@n, 3, 1) + SUBSTRING(@n, 2, 1) + SUBSTRING(@n, 1, 1)
   + SUBSTRING(@n, 6, 1) + SUBSTRING(@n, 5, 1) AS uniqueidentifier)
```

A migration of your own that re-keys rows writes ids through EF (`UpdateData`, a data step) and gets the stored form
without either.

### Rask's own tables re-keyed from store numbers to Guids

A table of Rask's own whose key moves from a store-numbered integer (an `IDENTITY`, a PostgreSQL identity, SQLite's
rowid) to a Guid the app makes before the insert cannot be altered in place — SQL Server refuses to alter an identity,
PostgreSQL has no cast from `bigint` to `uuid`, and SQLite's table rebuild would copy `1`, `2`, `3` in as ids. The
battery marks such a table, and **the migration you add after upgrading rebuilds it** instead:

1. **The rows carried set aside.** A row still waiting (a job, an outbox message or a queued mail not yet processed —
   claimed, scheduled for later, recurring or a dead letter) is always carried over, **without its claim**
   (`ClaimToken`, `ClaimedUntil`): the migration is exclusive, so no instance of the old version holds it any more, and
   the new version runs it again at once instead of waiting the claim out — a claimed row may have been part-way
   through when the old version stopped, so a job or handler that can be cut must be safe to run twice, as it already
   must be for a crash. The processed rows are carried too where the table keeps its history. Each gets a
   deterministic version-7 id made from what it holds — the Unix millisecond of its own time, version 7, then the old
   number as the last fifteen hex digits (`xxxxxxxx-xxxx-7000-8iii-iiiiiiiiiiii`) — so the ids sort by that time, then
   by the old number, and every id made afterwards sorts after them. They wait in a `<table>_rask_rebuild` table
   beside it. A migration added on a Rask from before 2026-11-30 still refuses while a row waits (*"Rask cannot
   rebuild the key of …: rows with no ProcessedAt are still waiting"*): on a busy queue it never runs, so remove it
   and add it again (`rask db remove` + `rask db add`) — it has not applied anywhere it was refused.
2. **The guard**, only where no row can be carried (a table with no time to key one by): while a row waits the
   migration fails and changes nothing.
3. **The table dropped and created again** from the current model, with its indexes.
4. **The kept rows written back**, and the scratch table dropped.

| Table | Waiting rows | Processed rows | Why |
| --- | --- | --- | --- |
| `Job` | carried, ids from `CreatedAt`, claim released | kept, ids from `CreatedAt` | the dashboard's history and the bell's recently ended work |
| `QueuedMail` | carried, ids from `CreatedAt`, claim released | kept, ids from `CreatedAt` | the record of what was sent |
| `OutboxMessage` | carried, ids from `OccurredAt`, claim released | dropped | pure history — and no `DurableEvent.MessageId` a partner saw is handed out again |
| `RaskLog` | — | dropped | old log lines are history; read what you need first |

The SQLite **file** log store (`logs.db`) is not part of any migration, and it is keyed by a `Guid` too: a
`WITHOUT ROWID` table whose primary key is the version-7 `Guid` made before the insert, with a `Sequence` column beside
it that the full-text index addresses the row by. A `logs.db` from an earlier release is rebuilt into that shape when it
is opened, every entry kept under the id it was shown with before ([docs/logging.md](logging.md)).

The migration is **exclusive** (its SQL opens with `-- rask:exclusive`): `rask db pending` marks it, and
[`rask deploy`](deployment.md#one-command-deploy--rask-deploy) stops the old version before the new one applies it,
so nothing is enqueued under the old key while it runs. With plain `dotnet ef`, stop the old instances yourself first.
On SQL Server a database still in the native Guid layout gets both changes in one migration: the rebuilt rows come back
in the stored form.

One model detail is handled for you: a SQL Server index key holds 450 `nvarchar` characters, and `Rask.Cache`
configures its key at 512 for the other providers. `UseRaskSqlServer` caps that key — and only that key — at 450.
A longer cache key cannot be stored there; `ICache` rejects it with an error naming the limit, so hash long keys.

### Moving an app's int keys to Guid

An app whose own aggregates were numbered by the store — `Tenant : Aggregate<int>`, `User : Aggregate<int>` — moves
them to Guid keys **in place**, every row kept, with one migration and no SQL of its own:

```csharp
// Before
public sealed class Tenant : Aggregate<int>, ITenant { … }
public sealed partial class User : Aggregate<int>, IUser, IBelongsTo<Tenant> { public int? TenantId { get; private set; } … }
public sealed class DeliveryNote : Aggregate<int>, IBelongsTo<Tenant> { public int UserId { get; private set; } … }
public sealed class QueuedFile : Aggregate<Guid>, IBelongsTo<Tenant> { public int? UserId { get; private set; } … }   // no foreign key

// After: the keys are Guids, typed or not, and every column that holds one of their numbers says so
public sealed class Tenant : Aggregate<TenantId>, ITenant { … }
public sealed partial class User : Aggregate<UserId>, IUser, IBelongsTo<Tenant> { public TenantId? TenantId { get; private set; } … }
public sealed class DeliveryNote : Aggregate<int>, IBelongsTo<Tenant> { public BelongsTo<User> User { get; private set; } … }
public sealed class QueuedFile : Aggregate<Guid>, IBelongsTo<Tenant> { public BelongsTo<User>? User { get; private set; } … }   // a real reference now
```

```bash
rask db add GuidTenantAndUserKeys
```

The migration is what `rask db add` writes — EF Core's `AlterColumn` for each key and each column holding one of its
numbers, each marked `.Annotation("Rask:NumberToGuid", true)` — and nothing is edited by hand:

- **Each number `n` becomes `00000000-0000-0000-0000-{n:x12}`** — tenant 27 is `…-00000000001b`, user 27 the same
  Guid in its own table. It is the Guid Rask already writes for a numbered tenant or user in an outbox message, a job,
  a log line or a claim (`TenantNumber`), so a message written before the move — waiting or processed — names the
  same tenant and the same user after it, with nothing rewritten. It needs no lookup table, and "which number was
  this?" is answered by eye. The moved ids are not time-ordered; every new row gets a version-7 Guid.
- **Every column that holds one of the numbers moves with the key**: the key itself, every foreign key to it, the
  tenant's references Rask writes for `IBelongsTo<Tenant>`, Rask's own tables' tenant columns, and a column that held
  a number with no foreign key at all — typed now (`UserId?`), it becomes a real reference, its foreign key added once
  its values are Guids. A column you leave an `int` is left alone.
- **SQL Server and PostgreSQL** move each column through one of its own, in the migration's transaction: the keys,
  indexes and foreign keys over it dropped where the database has them, the new column added and filled
  (`UPDATE … SET … = <the Guid of the number>` — on SQL Server in Rask's
  [stored layout](#guid-keys-sort-by-time-on-every-database)), the old one dropped, the new one renamed and made
  `NOT NULL`, then every key, index and foreign key made again from the model. An identity column needs no special
  handling: it is dropped with its column. **SQLite** rebuilds each table as it always does and then writes the numbers
  as Guids, its foreign keys checked at the commit.
- **The migration is exclusive** ([`rask deploy`](deployment.md#one-command-deploy--rask-deploy) stops the old
  version first), and one-way: its `Down` cannot turn a Guid back into a number — going back means the database
  restored from before it (`rask deploy rollback --accept-rewritten-data`).
- **A row of no tenant stays referenceable**: a tenant's row naming the administrator's own account (a user whose
  `TenantId` is NULL) under the typed `UserId` saves, as it did under the number
  ([a row of no tenant may be named from any tenant](multi-tenancy.md#a-reference-names-a-row-of-the-same-tenant)).
- **An event's own fields are the app's contract.** An event record that carried `int TenantId` in its payload keeps
  reading the numbers it was written with until its type changes; the envelope already names the tenant and the user,
  so drop the fields (or keep a waiting message's type readable, [RASK210](diagnostics.md#rask210)).
- **Rehearse it on a copy of production** and compare: row counts per table, each reference joined to the row it names
  (by name, not by id) before and after, zero orphans, and the outbox envelopes joined to their tenants. A row with a
  number that names no row fails the foreign key the move adds, and the migration rolls back.

**A migration of your own that must run alone** — it moves a value to another column, renames a code in every row —
says so with `b.Exclusive("…")`, anywhere in `Up`. It adds a comment to the migration's SQL and changes nothing else;
`rask db pending` marks the migration, and `rask deploy` stops the old version before it applies:

```csharp
protected override void Up(MigrationBuilder b)
{
    b.Exclusive("prices move from Price to the Prices table");
    b.CreateTable(/* …what `rask db add` wrote… */);
    b.Data(async () => await Product.All.ForEach(p => p.MovePrice()));
}
```

## Notes

- **A real provider.** These interceptors run against a real EF Core provider (SQLite by default in Rask) —
  in a WebAssembly app too, over the browser's SQLite ([above](#wiring-when-rask-is-not-hosting)).
- **Trim/AOT-safe.** The model convention runs at startup (not the hot path) and uses no runtime handler
  reflection; domain-event dispatch goes through `Rask.Cqrs`' source-generated registry.
- **Durable delivery.** For at-least-once, crash-safe events, pair the entity with
  [`Rask.Outbox`](outbox.md), which persists events in the same transaction and drains them from a
  background worker (and disables the in-process dispatcher to avoid double delivery).
