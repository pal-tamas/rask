# Rask.Data

A data layer for **Entity Framework Core** apps with one goal: **you declare aggregates, and that is all**.
No `DbContext` class, no `DbSet` property, no `IEntityTypeConfiguration`, no registration, and no
`IDbContextFactory` injected to read a row or save a form. Underneath it is ordinary EF Core, and anything
richer than a create, an update or a delete is EF Core exactly as you know it.

- **`Aggregate<TId>` and `Entity<TId>`**: domain-driven design's building blocks as base classes. An entity carries
  `Id`; an aggregate adds domain events. Everything else is a **trait** the class says, an interface beside the base read like a sentence, in any order —
  `Aggregate<Guid>` plus three public one-liners (`Create`, `Update`, `Delete`) is the CRUD shape `rask new` scaffolds; it
  says `IBelongsTo<Tenant>` when it is a tenant's. The stamps are declared, not said (`public Moment CreatedAt { get; }`,
  `UpdatedAt`, get-only), and every aggregate has a `Version`. A bare `Aggregate<Guid>` has no stamps and no `Delete`. A row
  that may be archived declares when it was — `public Moment? ArchivedAt { get; }` — and opens
  `public new void Archive() => base.Archive();` / `Restore()`. A source generator finds every one and
  builds the model, so nothing is scanned or reflected and a trimmed publish cannot quietly drop a table.
- **Value objects that compare by value**: a record, a record struct, or a class on `ValueObject` an entity holds maps as an
  EF **complex type**, columns on the owner's row. **Strongly-typed ids** get a generated value converter with
  nothing declared; mapping rules live in a plain `public static void Configure(EntityTypeBuilder<T>)` on the type.
- **Queries off the type, rows from a generated read face**: `Product.Where(...)`, `Product.Count()`,
  `Product.Search(text)`, `Product.AsQueryable()` return `ProductRead` rows — its columns and value objects, as the
  aggregate holds them, plus the joins its ids imply. C# 14 static extension members, so an aggregate that compiles today has them.
  **Every read is untracked and opens and disposes its own context**, which is what makes them safe on a
  page that lives as long as a browser's socket. `AsQueryable()` is a standard `IQueryable<T>` that opens a
  context per execution: hand it to a data grid and it sorts and pages in the database.
- **`Create`, `Update` and `Delete` opened by one-liners**: `public static Task<Product> Create(CreateRequest r) => Create<Product>(r);`, `public void Update(UpdateRequest r) => base.Update(r);` and `public new void Delete() => base.Delete();` give `Product.Create(new() { … })` (and `Product.Create(rows)`, one of each in one save),
  one member per stored property, `Product.Update(id, version, new() { … })` and `Product.Delete(id, version)`; the mapping is generated at compile time, and an aggregate without an opener has no such entry.
  A form is over the entry's request — `Form.Model(new Product.CreateRequest()).OnSubmit(r => Product.Create(r))`, and
  over `Query(() => Product.UpdateRequest.Of(id))` for an edit, filled from the stored aggregate — every rule the
  aggregate's, asked as a field is left.
- **Writes off the type**: `Product.Create(…)`, `Product.Update(id, version, …)`, `Product.Update(id, p => …)`, each
  operation's entry by its name, and `Product.Delete(id, version)`, which removes
  the row once the aggregate opens `Delete`; without the opener there is no delete at all (an `ArchivedAt` with an opened `Archive()` / `Restore()` gives `Product.Archive(id, version)` / `Restore` instead, for an administrator, and an archived row is read-only). The
  id is never a form's field; a stale `Version` is refused (each entry also has an unchecked overload without one, for jobs and event handlers). Each takes an optional `DbContext` to join a
  caller's transaction.
- **Find, change, Save**: `var order = await Order.Find(id);` loads the aggregate whole (a filtered query by key,
  so an archived row is still found, but not by `Where`: `NotFound` (404), or `null` from `FindOrDefault(id)`), `order.Ship(…)` runs its rule, `await order.Save()` writes only what changed,
  syncs its children by id and refuses a stale `Version`. `Save()` on a new aggregate inserts it.
- **State stays inside**: a public setter or mutable field on an aggregate, entity or value object is a build
  error with a lightbulb fix (RASK084), and an entity exposing a mutable collection of entities is a warning
  (RASK085).
- **`TestDatabase.Start<AppDbContext>`**: a real database for a test in one line, through the app's own context, so
  behaviour on an aggregate is tested against the database, model and `SaveChangesAsync` it ships on rather than
  a mocked `DbContext`. With nothing to configure (and `Rask.SQLite.EntityFrameworkCore` referenced) it is a SQLite
  database in memory of the test's own, shared by every context it hands out, and tests run side by side. A save
  runs the app's whole interceptor chain — domain events reach their handlers after the commit, the outbox stores
  a durable handler's event — as it does in production.
  `TestDatabase.FromEnvironment<AppDbContext>("APP_TEST_DB", (o, cs) => o.UseSqlServer(cs))` takes the real database
  server from an environment variable — a database per test, or a shared standing one taken in turns — and skips the
  test where the variable is unset.
- **Two `ISaveChangesInterceptor`s**: auditing timestamps and versions (and refusing a write to an archived row), and **after-commit domain-event publication**
  through Rask's events (`Events.Publish`, in the `Rask` package).
- **`Current` and multi-tenancy**: `Current.Principal`, `Current.Claim(type)` and `Current.IsInRole(role)` answer from a static factory or anywhere
  else with no constructor to inject into, and `Tenant.Current` / `User.Current` are your own tenant and user rows
  once those aggregates say `ITenant` / `IUser` — read ahead, held, never a query. `IBelongsTo<Tenant>` on the class gives a table a `TenantId` and a query filter no read can compose away, and an entity under
  it is read through its root; the tenant comes from the signed-in user.
- **`BulkInsert`**: the bulk insert EF Core leaves out (`ExecuteUpdate`/`ExecuteDelete` exist; inserts
  are out of its scope). Batched, with the change tracker cleared as it goes so memory stays flat.

## Use

```csharp
public sealed partial class Product : Aggregate<Guid>
{
    public static Task<Product> Create(CreateRequest r) => Create<Product>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    [Required, MaxLength(200)]
    public string Name { get; private set; } = "";
    public Money Price { get; private set; } = new(0m, "EUR");
}   // no factory, no Update: both generated from what it stores

public sealed record Money(decimal Amount, string Currency);

// read: no context in scope, nothing left open, nothing tracked
var products = await Product.OrderBy(p => p.Name);

// a list page: the filter only when typed, the order the address names, one page and the total, a total under it
var page = await Product.When(search, (q, s) => q.Where(p => p.Name.Contains(s)))
    .OrderBy(p => p.Name, Dir).Paginate(number, 15);  // Dir: the page's [QueryParam] SortDirection; RowPage: Rows, Total, Number, Size
var stock = await Product.Sum(p => p.Stock);

// write: off the type too — a page's form submits the same request
var product = await Product.Create(new() { Name = "Anvil", Price = new Money(9.90m, "EUR") });
await Product.Update(id, version, new() { Name = "Anvil", Price = new Money(8m, "EUR") });   // at the version read: only changed columns; a stale one throws
await Product.Delete(id, version);                                   // removes the row

// a domain method: load the aggregate, run it, save it
var order = await Order.Find(orderId);
order!.Cancel(DateTime.UtcNow);
await order.Save();                            // only changed columns, children synced, stale Version throws

// anything richer: plain EF Core, one context, one transaction (the writes above join it with db: db)
await using var db = await contexts.CreateDbContextAsync(ct);
var order = await db.Set<Order>().FirstAsync(o => o.Id == orderId, ct);
order.Cancel(DateTime.UtcNow);
await db.SaveChangesAsync(ct);
```

In a Rask app that is the whole of it — the host builds the model and points the model surface at it.
Elsewhere, name the context once and hand it over after the container is built:

```csharp
builder.Services.AddRaskEvents();
builder.Services.AddRaskData<AppDbContext>();
builder.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseSqlite("Data Source=app.db")
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

var app = builder.Build();
Db.Configure(app.Services);
```

In a WebAssembly app `AddRaskData<AppDbContext>()` is the whole of it: the package's browser build points the model
surface at the context itself, and a save reads the page's queries about what it wrote again, as it does in a Rask
server session.

A class that does **not** derive from `Entity<TId>` stays an ordinary EF Core entity: write your own context
and configurations and use them exactly as before. Registering an `IDbContextFactory<YourContext>` is
the whole of opting out at the app level.

A delete, `db.Remove(product)`, removes the row (an aggregate that declares `Moment? ArchivedAt` is archived, not deleted, and
`Where(…).WithArchived()` brings archived rows back into a read); a save of an aggregate against a stale `Version` throws
`DbUpdateConcurrencyException`; and any `IEvent` raised on the aggregate is published after the change
commits.

To load many rows at once — seeding, an import, a migration — `await db.BulkInsert(products)` (or
`db.Products.BulkInsert(...)`) saves them in batches, clearing the change tracker between each so memory
stays flat. The interceptors above still run for every row. Each batch commits on its own so a long import
does not hold SQLite's only write lock end to end; `o.SingleTransaction = true` makes it all-or-nothing.

For the fastest load, `o.SkipChangeTracking = true` writes the rows with one prepared `INSERT` and no entity
entries at all. It is opt-in because it runs **no** `ISaveChangesInterceptor` — the writer stamps the audit
columns itself, but entities carrying domain events are rejected rather than silently losing them, and
anything it cannot map faithfully throws and names the reason.

## Unique values

A value no two rows may share says so in its type, and the type makes the unique index. A value object unique wherever
it is held says `Unique<…>` of itself:

```csharp
public sealed partial record LicensePlate(string Value) : Text(Value, MaxLength: 20), Unique<Tenant>;   // every holder: per tenant
public sealed partial record UserName(string Value) : Text(Value, MaxLength: 60), Unique;               // every holder: across tenants
```

A condition lives on the value object, `UniqueWhen<QueuedFile>` with a static `When` (`p => p.State == Waiting`), and
becomes the index's filter; held by another entity it is RASK327. A duplicate is refused under the field, in a sentence
of the `[Display]` names, and `CreateOrUpdate` / `FindOrCreate` find by the value.

## Non-overlapping ranges

A chip held by a driver, a room booked by the hour: two rows with the same key must not cover the same moment.
A `UNIQUE` index only stops *identical* rows, so say it on the range's value object instead:

```csharp
public sealed partial record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode, Tenant>;
public sealed partial record Booking(DateTime From, DateTime? To) : Range(From, To), Exclusive<Room>;
```

The type arguments (the tenant, an aggregate the row references, a value type it holds once) name what two rows must
share to conflict; none for the tenant means across tenants. `ExclusiveWhen<Chip>` limits the rows it holds.

Ranges are half-open (`[from, to)`), a null end is open, a null key part and an empty range conflict with nothing.
PostgreSQL holds it as an exclusion constraint, SQL Server and SQLite as triggers — all written by the migrations of
`UseRaskPostgres`, `UseRaskSqlServer` and `UseRaskSqlite` — and a violating save is refused with the catalog's "This period overlaps another one."
under the range's field, as a unique value's duplicate is. On a provider that writes no such DDL the rule would be
silently ignored, so `AddRaskData<TContext>()` refuses to boot instead.

## Full-text search

Declare which text is searchable, and search it from LINQ — ranked, word-aware, diacritic-insensitive:

```csharp
modelBuilder.Entity<Post>().HasFullTextSearch(p => new { p.Title, p.Body });

var hits = await Post.Search(query).Where(p => p.Published).Take(20);
var marked = await Post.Search(query).Select(p => FullText.Snippet(p.Body));
```

`Search(text)` works on a read face, on a `ModelQuery` and on any EF Core `IQueryable`; it returns best
matches first and keeps composing. Typed text is always words, never query syntax. The index arrives through
a migration and the database keeps it current:

- **SQLite** — `UseRaskSqlite(...)` from `Rask.SQLite.EntityFrameworkCore`, or a plain `UseSqlite` plus
  `UseRaskFullTextSearch()`: an FTS5 index kept current by triggers; adding it to an existing table fills it.
- **In the browser** — a plain `UseSqlite` plus the same `UseRaskFullTextSearch()`: the same FTS5 index in the
  WebAssembly app's in-memory database.
- **PostgreSQL** — `UseRaskPostgres(...)` from `Rask.Postgres`: a stored generated `tsvector` column with a GIN
  index, no triggers.

On SQL Server, or a plain `UseSqlite` without `UseRaskFullTextSearch()`, `AddRaskData<TContext>()` refuses to
boot a context that declares an index.

A value inside a JSON column gets its own index the same way: `HasJsonIndex(o => o.Meta.Status)` adds an
expression index spelled exactly as EF Core writes the filter, so the filter is an index search. SQLite only
for now, and refused at boot elsewhere. See the
[full-text search guide](https://github.com/pal-tamas/rask/blob/main/docs/full-text-search.md).

Part of the [Rask](https://github.com/pal-tamas/rask) framework. MIT licensed.
