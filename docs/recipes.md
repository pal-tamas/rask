# Recipes

Task-first answers to "how do I do X in an app I already have?" Each recipe is the shortest path —
the command, the one wiring line, and where to go deeper. The [Tutorial](tutorial/00-overview.md)
teaches these in order on one app; this page is the lookup. Keep the [Cheat sheet](cheatsheet.md)
open alongside.

| I want to… | Jump to |
|---|---|
| add a CRUD feature to a database I already have | [↓](#add-a-feature-to-an-existing-database) |
| relate two entities (one-to-many, many-to-many) | [↓](#add-a-related-entity) |
| keep deleted rows, or forbid deleting | [↓](#keep-deleted-rows-or-forbid-deleting) |
| add a search box over a table | [↓](#add-a-search-box) |
| know who is signed in, from anywhere | [↓](#know-who-is-signed-in) |
| keep each customer's data apart | [↓](#keep-each-customers-data-apart) |
| cache a query for the page, refreshed after writes | [↓](#cache-a-query-for-the-page) |
| require a login to reach a page | [↓](#require-login-on-a-page) |
| run work off the request thread | [↓](#run-work-off-the-request-thread) |
| send a transactional email | [↓](#send-a-transactional-email) |
| cache an expensive query | [↓](#cache-an-expensive-query) |
| keep a file a user uploads | [↓](#keep-an-uploaded-file) |
| publish a domain event durably | [↓](#publish-a-domain-event-through-the-outbox) |
| harden SQLite for production | [↓](#turn-on-production-sqlite) |
| deploy, and redeploy | [↓](#deploy-and-redeploy) |
| test a feature | [↓](#test-a-feature) |

---

## Add a feature to an existing database

Declare the aggregate under `Features/Orders/` and its page beside it. Nothing goes on the context — no
`DbSet`, no configuration class: `RaskDbContext` maps every aggregate you declare, and the build generates —
from the traits the class says — its typed id (`OrderId`), its read face (`OrderRead`, queried as `Order.Where(…)`),
`Order.Find(id)` + `order.Save()`, and, as it writes no factory and no edit, a generated `Order.Create(reference)` and
`Order.Update(id, version, reference)` — the entries `Form.For(Order.Create)` and `Form.For(Order.Update, id)` take
([a generated Create and Update](domain.md#a-generated-create-and-update)).

```csharp
public sealed partial record OrderReference(string Value) : Text(Value, MaxLength: 40);

public sealed class Order : Aggregate<OrderId>, IHasTimestamps, IVersioned, IUpdatable, IDeletable
{
    public OrderReference Reference { get; private set; }
}
```

```bash
rask db add AddOrder && rask db update
```

→ Reference: [Rask.Data](data.md) · Learn it: [Tutorial Ch 3](tutorial/03-orders-and-auth.md)

## Add a related entity

**Another aggregate** is referred to by its id, never held — a navigation from one aggregate to another is a
build error ([RASK087](diagnostics.md#rask087)). A `BelongsTo<T>` holds the id, and the read face navigates it:

```csharp
public BelongsTo<Customer> Customer { get; private set; }   // on Order: one CustomerId column

var mine = await Order.Where(o => o.Customer.Country == "HU");   // the read face's navigation
```

**A part of the aggregate** — an order's lines — is an `Entity<TId>` kept in a private list and changed only
through the root; loading the root by id loads it whole. Many-to-many between aggregates is a list of ids.

→ Reference: [`BelongsTo`](domain.md#another-aggregate-belongsto) · [children](domain.md#children) · [the read face](data.md#what-the-read-face-is) · Learn it: [Tutorial Ch 3](tutorial/03-orders-and-auth.md)

## Keep deleted rows, or forbid deleting

`IDeletable` on the class generates a delete that removes the row. Say another trait, or none, to say otherwise:

```csharp
public sealed class Order : Aggregate<OrderId>, IHasTimestamps, IVersioned, IUpdatable, ISoftDeletes { }  // Order.Delete stamps DeletedAt; reads hide the row
public sealed class Order : Aggregate<OrderId>, IHasTimestamps, IVersioned, IUpdatable { }            // no Order.Delete at all — cancel it instead
```

Then `rask db add OrderDeletes && rask db update`. `Order.IgnoreQueryFilters()` brings soft-deleted rows
back into a read.

→ Reference: [choosing what a table carries](domain.md#choosing-what-a-table-carries)

## Add a search box

Declare which text is searchable in the aggregate's `static Configure`, add a migration, and search the read
face — ranked, word-aware and accent-insensitive, on SQLite, in the browser and on PostgreSQL:

```csharp
public static void Configure(EntityTypeBuilder<Product> builder) =>
    builder.HasFullTextSearch(p => new { p.Name, p.Description });   // then: rask db add ProductSearch && rask db update

var hits = await Product.Search(query).Take(20);
await Product.Search(query).Skip(20).Take(20);                   // best match first, paged in SQL
```

→ Reference: [full-text search](full-text-search.md)

## Know who is signed in

`Current` answers from anywhere — a static factory, a command handler, an API endpoint, a job — with nothing
injected:

```csharp
private static Note Create(NoteText text) => new() { Id = NoteId.Create(), Text = text, OwnerId = Current.RequiredUserId };
```

`Current.UserId` is `null` when nobody is signed in, and `Current.RequiredUserId` throws. A component that
must re-render on sign-in injects `IUserProvider` instead.

→ Reference: [`Current`](data.md#the-current-user--current)

## Keep each customer's data apart

One trait partitions a table by tenant; every read filters to the signed-in user's tenant and every create
stamps it:

```csharp
public sealed class Invoice : Aggregate<InvoiceId>, IHasTimestamps, IVersioned, IUpdatable, IDeletable, IBelongsTo<Tenant> { }

using (Tenant.Use(tenantId)) { /* an admin working in one tenant */ }
```

→ Reference: [multi-tenancy](multi-tenancy.md)

## Cache a query for the page

`QueryClient.Query` caches a read for the session, deduplicates it and refetches it in the background. Keyed
by the aggregate, it refreshes itself after any write to that aggregate — no invalidation to write:

```csharp
var count = QueryClient.Query(QueryKey.For<Product>("count"), () => Product.Count());
```

→ Reference: [Rask.Query](query.md) · Learn it: [Tutorial Ch 2](tutorial/02-first-feature.md)

## Require login on a page

Two gates, use both: `[Authorize]` at the route (redirects anonymous deep-links to `/login`), and the
`Authorize` component to hide UI that anonymous users shouldn't see.

```csharp
[Authorize]                                    // route-level; from Microsoft.AspNetCore.Authorization
public sealed partial class ProductsPage : Component { … }

Authorize()[ NewProductButton ]              // rendered only for signed-in users
Authorize(Roles.Admin)[ DeleteProductButton.Id(product.Id) ]
Authorize(product, nameof(Product.Delete))[ DeleteProductButton.Id(product.Id) ]  // whoever the write itself admits
```

The login page itself is already there: `/login`, `/register` and `/logout` are built in, and you
replace any of them by declaring your own page at the same route.

→ Reference: [authentication](authentication.md) · Learn it: [Tutorial Ch 3](tutorial/03-orders-and-auth.md)

## Run work off the request thread

Write a job record and its handler, then enqueue. The enqueue returns as soon as the row is written, so the
request finishes immediately; a background worker runs it at-least-once. A `RaskApp` has jobs on already.

```csharp
public sealed record SendOrderReceipt(Guid OrderId) : IJob;

public sealed class SendOrderReceiptHandler : IJobHandler<SendOrderReceipt>
{
    public Task Handle(SendOrderReceipt job) => …;   // the work, looked up by job.OrderId
}
```
```csharp
await Jobs.Enqueue(new SendOrderReceipt(order.Id));                  // or: .In(24.Hours)
```

A hand-wired host adds `AddRaskCqrs()` + `AddRaskJobs<AppDbContext>()` and `modelBuilder.AddRaskJobs()`, then a
migration.

→ Reference: [background jobs](jobs.md) · Learn it: [Tutorial Ch 4](tutorial/04-background-jobs.md)

## Send a transactional email

Write an email whose body is a Rask component, then send it. Delivery happens off the request thread over SMTP
with backoff; the SMTP settings live in `Rask:Mail`.

```csharp
await Mail.Send(Mail.Message.To(order.Email).Subject("Your receipt").Body(Receipt.OrderId(order.Id)));
```

A hand-wired host adds `AddRaskMail<AppDbContext>(…)` and `modelBuilder.AddRaskMail()`, then a migration.

→ Reference: [transactional email](mail.md) · Learn it: [Tutorial Ch 5](tutorial/05-email.md)

## Cache an expensive query

Remember the read, and forget it on write. A `RaskApp` has the cache on already; a hand-wired host adds
`AddRaskCache<AppDbContext>()` and `modelBuilder.AddRaskCache()`, then a migration.

```csharp
var products = await Cache.Remember("products", LoadProducts).For(10.Minutes);
await Cache.Forget("products");                                      // when the catalog changes
```

→ Reference: [cache](cache.md) · Learn it: [Tutorial Ch 6](tutorial/06-cache.md)

## Keep an uploaded file

Save the `IRaskFile` from the picker's handler with `Files.Save`, keep the returned id on your entity, and link
to it. A `RaskApp` already has storage on; a hand-wired host adds the registration, the table and the routes.

```csharp
// hand-wired only: AddRaskStorage<AppDbContext>(), modelBuilder.AddRaskStorage(), app.MapRaskStorage()
var saved = await Files.Save(file.OpenReadStream, file.Name, file.Size).Public();
product.SetPhoto(saved.Id);
Img.Src(Files.Url(saved.Id)).Alt(product.Name)                       // no I/O — safe inside Render
```

Files on the default disk provider are archived by `rask db backup` beside the database, but not by Litestream
or snapshots; use S3 or Azure for uploads you can't afford to lose.

→ Reference: [file storage](file-storage.md) · The picker: [HTTP & files](http-and-files.md#uploading-files)

## Publish a domain event through the outbox

A handler that must not be lost is **durable**: its outbox row is written **in the same transaction** as your data,
and it runs after the commit (crash-safe, at-least-once). Raise the event from the aggregate, and let the handler
choose. A `RaskApp` has the outbox on already:

```csharp
[LocalOnly] public sealed record OrderPlaced(OrderId Id) : IEvent;   // Raise(new OrderPlaced(Id)) in the operation

public static class Warehouse
{
    static Task On(OrderPlaced e, IWarehouse warehouse) => …;        // via the outbox, retried
    [Immediate] static Task On(OrderPlaced e, ITotals totals) => …;   // in memory, at once
}
```

Every save also raises the generated `OrderCreated` / `OrderUpdated` / `OrderDeleted`, heard the same way
([domain events](domain.md#domain-events)).

→ Reference: [outbox](outbox.md) · Learn it: [Tutorial Ch 7](tutorial/07-outbox-events.md)

## Turn on production SQLite

`UseRaskSqlite` is a drop-in for `.UseSqlite` that installs the pragma interceptor (WAL, `foreign_keys`,
`busy_timeout` on every open). Add Litestream for continuous off-box backup.

```csharp
.UseRaskSqlite(sp)                         // in place of .UseSqlite(…); reads Rask:ConnectionStrings:App
builder.Services.AddRaskSqliteLitestream();   // reads Rask:Litestream — set ReplicaUrl to turn it on
```

→ Reference: [production SQLite](sqlite.md) · Learn it: [Tutorial Ch 8](tutorial/08-production-sqlite.md)

## Deploy and redeploy

`rask deploy` builds your Docker image on the server, runs it behind a shared Caddy proxy with
automatic HTTPS, and does a health-gated zero-downtime swap. The first run on a bare box also sets it
up (Docker, a non-root deploy user, firewall, SSH hardening).

```bash
rask deploy --host root@your-box.example.com --domain shop.example.com   # first time
rask deploy                                                             # after: host/domain remembered
rask deploy --github-actions                                            # write .github/workflows/deploy.yml
```

Needs a `Dockerfile` — `rask new` writes one.

→ Reference: [deployment](deployment.md) · Learn it: [Tutorial Ch 11](tutorial/11-deploy.md)

## Test a feature

`rask new` writes a `<Project>.Tests` project beside the app. Test the aggregate through its own entries, on a
SQLite database in memory made from the app's context — nothing mocked:

```csharp
[Fact]
public async Task A_discontinued_product_keeps_its_price()
{
    await using var database = await TestDatabase.Start();
    var product = await Product.Create(ProductName.Create("Desk"), UnitPrice.Create(249m), StockLevel.Create(3));
    await Product.Discontinue(product.Id, product.Version);

    var refusal = await Test.Refuses(
        () => Product.Update(product.Id, product.Version + 1, product.Name, UnitPrice.Create(5m), product.Stock));

    refusal.Only("Price");
}
```

`Test.FormShows` proves the form says the same rule where it is typed, and `Page.Visit` drives the app as a person
does.

→ Reference: [testing](testing.md)

---

Command reference → [the `rask` CLI](cli.md) · One-page reference → [Cheat sheet](cheatsheet.md) ·
Learn it in order → [Tutorial](tutorial/00-overview.md)
