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

Declare the aggregate under `Features/Orders/` and its pages beside it. Nothing goes on the context — no
`DbSet`, no configuration class: `RaskDbContext` maps every aggregate you declare, and the build generates —
from the traits the class says — its read face (`OrderRead`, queried as `Order.Where(…)`), `Order.Find(id)` + `order.Save()`, and, from the two one-liners that open them, `Order.Create(new() { Reference = "R-1" })` and `Order.Update(id, version, request)` — whose requests, `Order.CreateRequest` and `Order.UpdateRequest`, are what a form fills in ([Create and Update from a draft](domain.md#create-and-update-from-a-draft)).

```csharp
public sealed partial class Order : Aggregate<Guid>
{
    public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
    public void Update(UpdateRequest r) => base.Update(r);
    public new void Delete() => base.Delete();

    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }

    public OrderReference Reference { get; private set; } = null!;   // record OrderReference(string Value) : Text(Value, MaxLength: 40)
}
```

```bash
rask db add AddOrder && rask db update
```

→ Reference: [Rask.Data](data.md) · Learn it: [Tutorial Ch 3](tutorial/03-orders-and-auth.md)

## Add a related entity

**Another aggregate** is referred to by its id, never held — a navigation from one aggregate to another is a
build error ([RASK087](diagnostics.md#rask087)). The read face infers the join from the id's name:

```csharp
public Guid CustomerId { get; private set; }            // on Order

var mine = await Order.Where(o => o.Customer.Country == "HU");   // navigation, inferred
```

**A part of the aggregate** — an order's lines — is an `Entity<TId>` kept in a private list and changed only
through the root; loading the root by id loads it whole. Many-to-many between aggregates is a list of ids.

→ Reference: [children](domain.md#children) · [the read face](data.md#what-the-read-face-is) · Learn it: [Tutorial Ch 3](tutorial/03-orders-and-auth.md)

## Keep deleted rows, or forbid deleting

`public new void Delete() => base.Delete();` on the class opens a delete that removes the row. Declare an `ArchivedAt` and open `Archive()` / `Restore()` to keep the row instead, or leave the opener out to forbid it:

```csharp
public sealed class Order : Aggregate<Guid> { public new void Delete() => base.Delete(); } // Order.Delete removes the row
public sealed class Order : Aggregate<Guid>                 // Order.Archive / Restore keep the row, read-only; reads hide it
{
    public Moment? ArchivedAt { get; }
    public new void Archive() => base.Archive();
    public new void Restore() => base.Restore();
}
public sealed class Order : Aggregate<Guid> { } // no Delete opener, no Order.Delete at all — cancel it instead
```

Then `rask db add OrderDeletes && rask db update`. `Order.Where(…).WithArchived()` brings archived rows
back into a read, and a test sees every row with `Order.IgnoreQueryFilters()` from Rask.Testing.Data;
[archiving](domain.md#archiving-archivedat) has the rest.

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

`User.Current` and `Current` answer from anywhere — a static factory, a command handler, an API endpoint, a job — with nothing
injected:

```csharp
public static Note Create(string text) => new() { Text = text, OwnerId = User.Current!.Id };
```

`User.Current` is `null` when nobody is signed in, so `User.Current!.Id` throws. A component that
must re-render on sign-in injects `IUserProvider` instead.

→ Reference: [`Current`](data.md#the-current-user--current)

## Keep each customer's data apart

One trait partitions a table by tenant; every read filters to the signed-in user's tenant and every create
stamps it:

```csharp
public sealed class Invoice : Aggregate<Guid>, IBelongsTo<Tenant> { }

using (Tenant.Use(tenantId)) { /* an admin working in one tenant */ }
```

→ Reference: [multi-tenancy](multi-tenancy.md)

## Cache a query for the page

A `Query(…)` member caches a read for the component, keyed by the values it reads. It reads again after any save
of what it reads — no invalidation to write:

```csharp
private Query<int> Count => Query(() => Product.Count());
```

→ Reference: [Queries and commands](query.md) · Learn it: [Tutorial Ch 2](tutorial/02-first-feature.md)

## Require login on a page

Two gates, use both: `[Authorize]` at the route (redirects anonymous deep-links to `/login`), and the
`Authorize` component to hide UI that anonymous users shouldn't see.

```csharp
[Authorize]                                    // route-level; from Microsoft.AspNetCore.Authorization
public sealed partial class NewProductPage : Component { … }

Authorize()[ NewProductButton ]              // rendered only for signed-in users
Authorize(Roles.Admin)[ DeleteProductButton.Id(product.Id) ]
Authorize(product, nameof(Product.Delete))[ DeleteProductButton.Id(product.Id) ]  // whoever the write itself admits
```

The login page itself is already there: `/login`, `/register` and `/logout` are built in, and you
replace any of them by declaring your own page at the same route.

→ Reference: [authentication](authentication.md) · Learn it: [Tutorial Ch 3](tutorial/03-orders-and-auth.md)

## Run work off the request thread

Write a job record and handler, add one registration + its table, then enqueue. The enqueue returns as
soon as the row is written, so the request finishes immediately; a background processor runs it
at-least-once.

```csharp
public sealed record SendOrderReceipt(Guid OrderId) : IJob;

public sealed class SendOrderReceiptHandler : IJobHandler<SendOrderReceipt>
{
    public Task Handle(SendOrderReceipt job) => …;   // the work, looked up by job.OrderId
}
```
```csharp
builder.Services.AddRaskJobs<ProductsDbContext>(o => { /* … */ });   // needs AddRaskCqrs()
modelBuilder.AddRaskJobs();                                          // then: rask db add AddJobs && rask db update
await Jobs.Enqueue(new SendOrderReceipt(order.Id));                  // or: .In(24.Hours)
```

→ Reference: [background jobs](jobs.md) · Learn it: [Tutorial Ch 4](tutorial/04-background-jobs.md)

## Send a transactional email

Write an email whose body is a Rask component, add the mail queue, then send. Delivery happens off
the request thread over SMTP with backoff.

```csharp
builder.Services.AddRaskMail<ProductsDbContext>(o => { /* SMTP … */ });
modelBuilder.AddRaskMail();                                          // then: rask db add AddMail && rask db update
```

→ Reference: [transactional email](mail.md) · Learn it: [Tutorial Ch 5](tutorial/05-email.md)

## Cache an expensive query

One registration + one table, then remember the read and forget it on write.

```csharp
builder.Services.AddRaskCache<ProductsDbContext>();
modelBuilder.AddRaskCache();                                         // then: rask db add AddCache && rask db update

var products = await Cache.Remember("products", LoadProducts).For(10.Minutes);
await Cache.Forget("products");                                      // when the catalog changes
```

→ Reference: [cache](cache.md) · Learn it: [Tutorial Ch 6](tutorial/06-cache.md)

## Keep an uploaded file

Save the `IRaskFile` from the picker's handler with `Files.Save`, keep the returned id on your entity, and link
to it. A `RaskApp` already has storage on; a hand-wired host adds the registration, the table and the routes.

```csharp
builder.Services.AddRaskStorage<ProductsDbContext>();
modelBuilder.AddRaskStorage();                                       // then: rask db add AddStorage && rask db update
app.MapRaskStorage();                                                // after app.MapRask<App>()

var saved = await Files.Save(file.OpenReadStream, file.Name, file.Size).Public();
product.SetPhoto(saved.Id);
Img.Src(Files.Url(saved.Id)).Alt(product.Name)                       // no I/O — safe inside Render
```

The bytes go to the app's own database by default, so its backup holds them. Files on the disk provider
(`Rask__Storage__Provider=Disk`) are archived only by `rask db backup`, not by Litestream or snapshots.

→ Reference: [file storage](file-storage.md) · The picker: [HTTP & files](http-and-files.md#uploading-files)

## Publish a domain event through the outbox

A handler that must not be lost is **durable**: its outbox row is written **in the same transaction** as your data,
and it runs after the commit (crash-safe, at-least-once). Raise the event from the aggregate, and let the handler
choose. A `RaskApp` has the outbox on already:

```csharp
public sealed record OrderCreated(Guid Id) : IEvent;   // then Raise(new OrderCreated(Id)) in Create

public static class Warehouse
{
    static Task On(OrderCreated e, IWarehouse warehouse) => …;        // via the outbox, retried
    [Immediate] static Task On(OrderCreated e, ITotals totals) => …;   // in memory, at once
}
```

→ Reference: [outbox](outbox.md) · Learn it: [Tutorial Ch 7](tutorial/07-outbox-events.md)

## Turn on production SQLite

`UseRaskSqlite` is a drop-in for `.UseSqlite` that installs the pragma interceptor (WAL, `foreign_keys`,
`busy_timeout` on every open). Add Litestream for continuous off-box backup.

```csharp
.UseRaskSqlite(sp)                         // was .UseSqlite("Data Source=app.db"); reads Rask:ConnectionStrings:App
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

Add a sibling `<Project>.Tests` project and test the slice directly — the domain rules on the entity, and
a SQLite round-trip through the real `DbContext`:

```csharp
[Fact]
public void Create_sets_the_fields()
{
    var product = Product.Create("Desk", 249m, inStock: true);

    Assert.Equal("Desk", product.Name);
    Assert.NotEqual(Guid.Empty, product.Id);
}
```

→ Reference: [testing](testing.md)

---

Command reference → [the `rask` CLI](cli.md) · One-page reference → [Cheat sheet](cheatsheet.md) ·
Learn it in order → [Tutorial](tutorial/00-overview.md)
