# Cheat sheet

The one page to keep open. Every command, flag, and wiring line you reach for while building — dense
and scannable. For the prose reference see [the `rask` CLI](cli.md); to learn it in order, follow the
[Tutorial](tutorial/00-overview.md). Looking for "how do I do X?" — that's the [Recipes](recipes.md).

## The CLI in a screenful

```bash
# scaffold & run
rask new Shop                        # new app: the whole stack, accounts included
rask dev                              # dotnet watch run — hot reload, opens https://<name>.test
rask info                             # what rask sees: project, packages, versions

# database (wraps dotnet-ef; installs it on first use)
rask db add InitialCreate             # generate a migration from the current model
rask db update                        # apply it now — also `rask db migrate`; the app also does this when it starts
rask db list                          # which migrations exist, and which are applied
rask db remove                        # undo the last migration
rask db drop --yes                  # delete the database, no prompt
rask db backup                        # copy it to ./<app>-<timestamp>.db
rask db restore backups/shop.db       # put a copy back (--remote for the deployed one)

# ship it
rask deploy --host root@box --domain shop.example.com   # bare box → live HTTPS
rask deploy                           # redeploy (host/domain remembered), zero-downtime
rask deploy --github-actions          # write .github/workflows/deploy.yml
rask deploy status                    # what's running, and what a rollback restores
rask deploy logs -f                  # tail the deployed app (--follow)
rask deploy rollback                  # put the previous image back
rask host clean                       # free the box's disk now (old images, build cache), under its lock

# tab completion
rask completion zsh > "${fpath[1]}/_rask"   # also: bash, fish
```

Every command's own option list is in `rask <command> --help`, and a wrong one tells you what you
probably meant.

> **Code inside the project is code you write.** `rask` scaffolds the project; pages, components, CRUD
> slices, jobs, emails and caches are shown as copyable code in the [tutorial](tutorial/00-overview.md)
> and the guides.

## A CRUD slice, in one place

A vertical slice under `Features/<Plural>/` is one aggregate and the components over it:

| File | What it is |
|---|---|
| `Product.cs` | the aggregate — `partial … : Aggregate<Guid>` with `CreatedAt` / `UpdatedAt` declared, `private set` properties, validation attributes, no constructor, and three public one-liners that open the operations: `public static Task<Product> Create(CreateRequest r) => Create<Product>(r);`, `public void Update(UpdateRequest r) => base.Update(r);`, `public new void Delete() => base.Delete();` — the mapping is generated from what it stores |
| `NewProductPage.cs` | `[Route("/products/new")]` — `Form.For(Product.Create)` — its fields are `Create`'s parameters, its layout the page's markup, and its submit `await Product.Create(…)` |
| `EditProductPage.cs` | `[Route("/products/{id}/edit")]` — `Form.For(Product.Update, Id)` — filled from the stored product at its version, saved through `Product.Update(id, version, …)` |
| `DeleteProductButton.cs` | a button per row — `Product.Delete(id, version)` behind a command |
| `ProductsPage.cs` | `[Route("/products")]` — a `Ui.Table` with a `Ui.Pagination` under it, one page of `Product.OrderBy(…).Skip(…).Take(…)` at a time |

Nothing else is written: the build generates the mapping behind the openers, the entries `Product.Create(…)` / `Product.Update(…)` and their forms, the queries off the type (`Product.Where(…)`,
rows of `ProductRead`), `Product.Find(id)` + `product.Save()`, and the writes, `RaskDbContext` maps the aggregate, and a save reads every open query that
reads `Product` again by itself. Then `rask db add AddProducts` — the app applies it when it starts.
[Chapter 2](tutorial/02-first-feature.md) writes all of it out.

## Wiring

`rask new` writes one line — `RaskApp.Create(args).Run<App>();` — and `RaskApp` wires every battery below,
maps them onto `RaskAppDbContext` and applies pending migrations when it starts. Settings live in
`appsettings.json` under `Rask`; every server battery is always on, and code only sets what has to be code:

```csharp
var app = RaskApp.Create(args);
app.Configure(c => c.Jobs.Configure(o => o.Prune["QueuedFile"].Keep = 60.Days)); // or Rask:Jobs:Prune:QueuedFile:Keep
app.Configure(c => c.Mail.Configure(o => o.From = "hi@shop.example"));   // wins over Rask:Mail
app.Run<App>();
```

### A hand-wired host

Without `RaskApp` — `AddRask()`/`MapRask<App>()` on a plain `WebApplication` — a data-backed app needs
these in `Program.cs`:

```csharp
builder.Services.AddRaskCqrs();                        // the mediator (IDispatcher)
builder.Services.AddRaskData<ProductsDbContext>();     // interceptors + names the context models use
builder.Services.AddDbContextFactory<ProductsDbContext>((sp, o) => o
    .UseSqlite("Data Source=app.db")
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));   // audit/events/outbox

var app = builder.Build();
Db.Configure(app.Services);                            // Product.Where(…) now knows which database
```

The type argument and `Db.Configure` are a pair: the bare `AddRaskData()` registers only the
interceptors, and without both, the first `Product.Where(…)` throws `The model database has not been
configured`. Your context should derive from `RaskDbContext`, which is what maps the models you declare.

The other pillars are **one registration + one `modelBuilder` line + a migration** you add by hand:

```csharp
builder.Services.AddRaskJobs<ProductsDbContext>(o => { /* … */ });   modelBuilder.AddRaskJobs();
builder.Services.AddRaskMail<ProductsDbContext>(o => { /* … */ });   modelBuilder.AddRaskMail();
builder.Services.AddRaskCache<ProductsDbContext>();                  modelBuilder.AddRaskCache();
builder.Services.AddRaskStorage<ProductsDbContext>();                modelBuilder.AddRaskStorage();
builder.Services.AddRaskOutbox<ProductsDbContext>(o => { /* … */ }); modelBuilder.AddRaskOutbox();
// the outbox claims domain-event delivery on its own — AddRaskData stays bare, in any order
app.MapRaskStorage();   // file storage's public/temporary link routes — after app.MapRask<App>()

// production SQLite — a drop-in for .UseSqlite that installs the pragma interceptor:
.UseRaskSqlite(sp)                            // in AddDbContextFactory((sp, o) => o…); reads Rask:ConnectionStrings:App
builder.Services.AddRaskSqliteLitestream();   // off-box backup; reads Rask:Litestream
```

After any `modelBuilder.AddRask…` line: `rask db add <Name>`.

## Code idioms

```csharp
// Read at the call site, write through the aggregate's entry — no dispatcher, no handler:
Query<IReadOnlyList<Product>> Products => Query(() => Product.All());
private Command Save => Command(() => Product.Create(form));

// Type-safe URL for a routed page — never a string path:
NavLink.Href(Routes.ProductsPage())["Catalog"];       // a routed page ends in Page: ProductsPage, NewProductPage
Routes.EditProductPage(Id: id).Go();                   // EditProductPage; a verb alone (EditProduct) names a command

// Gate on auth — route-level attribute, or a component that renders only when signed in:
[Authorize]                                            // redirects anonymous deep-links to /login
Authorize()[ NewProductButton ]                      // shown only to signed-in users
Authorize(Roles.Admin)[ DeleteProductButton.Id(id) ]  // a roles string; any one admits
Authorize(product, nameof(Product.Mark))[ MarkButton ] // exactly when the write's own [Authorize] admits
await user.IsAuthorized(product, nameof(Product.Mark)) // the same question in code

// Declare an aggregate: private setters, no constructor, a static factory (or the public `Create` one-liner over the generated mapping); value objects need no marker (Rask.Data):
public sealed class Product : Aggregate<Guid> { public string Name { get; private set; } = ""; }

// What a table carries — traits the class says, in any order, each opt-in; stamps are declared properties, Version is automatic (Rask.Data):
public sealed partial class Product : Aggregate<Guid> { // what rask new scaffolds; Version is on every aggregate
    public Moment CreatedAt { get; }
    public Moment UpdatedAt { get; }
    public static Task<Product> Create(CreateRequest r) => Create<Product>(r);   // opens Product.Create(…)
    public void Update(UpdateRequest r) => base.Update(r);                       // opens Product.Update(id, version, …)
    public new void Delete() => base.Delete();                                  // opens Product.Delete(id, version)
}
public sealed class Order : Aggregate<Guid>         // keep the row, read-only, out of lists:
{                                                                                // Order.Archive / Order.Restore
    public Moment? ArchivedAt { get; }
    public new void Archive() => base.Archive();
    public new void Restore() => base.Restore();
}
public sealed class Invoice : Aggregate<Guid> { } // no openers: methods only, never deleted
public sealed class Ticket : Aggregate<Guid>, IBelongsTo<Tenant> { }                // a TenantId on the root, a filter — docs/multi-tenancy.md
public sealed class Product : Aggregate<ProductId> { }                          // no IBelongsTo: one row, every tenant reads it
public sealed class OrderLine : Entity<Guid> { }               // a child declares only its stamps (and may declare an ArchivedAt)

// Who is signed in, from a static factory or anything with no constructor to inject into:
OwnerId = User.Current!.Id,                         // User.Current is null when nobody is
using (Tenant.Use(tenantId)) { /* … */ }           // work as one tenant; Tenant.Across() spans them
using (Tenant.Use(42)) { /* … */ }                 // a numbered tenant: `Tenant : Aggregate<int>, ITenant`, its tables `IBelongsTo<Tenant>`
builder.Services.AddRaskTenant(sp => …);            // the tenant from the request instead of the claim (Guid?, int?, long?)
public DriverName Name { get; private set; }   // DriverName says Unique<Tenant>: unique per tenant; a collision fails as an UnprocessableContent (422), not a DbUpdateException
public ReferencesMany<Card> Cards { get; } = [];      // a set of another aggregate's ids: Cards.Add(cardId), Contains(cardId), Set(ids); its own table
b.ReferencesMany(r => r.Cards).ToTable("ReportCards", ownerColumn: "ReportId"); b.Seed(1, r => r.Cards, new CardId(26));
b.HasMany<Note>().WithOne().HasForeignKey(n => n.TrailerId)
 .OnDelete(DeleteBehavior.Restrict, "Still on a note.");   // deleting a row that relationship references: an InUse (409)
// no line for the rest: a delete refused by any other table says "This is still in use, so it cannot be deleted. Delete or change what refers to it first."

// Which validation: one field → attribute on the aggregate; the store → Unique/OnDelete;
// several fields → Form .Validate(…); needs a service → async rule in Saving() (docs/validation.md#which-one-do-i-write)

// One row by id to SHOW it (a ProductRead), or the aggregate to CHANGE it — the read skips archived rows:
var one = await Product.SingleOrDefault(id);   // ProductRead?, no token: cancelled with the work it runs in — Single(id) throws NotFound on none
var agg = await Product.Find(id);   // Product — whole, untracked; NotFound (→ not-found page, 404) when none; FindOrDefault → null
agg.Rename("Anvil");
await agg.Save();                     // only what changed; stale Version throws Stale (409)

// A reusable query (a "scope") — a static on the aggregate returning what Product.Where(…) returns:
public static ModelQuery<ProductRead> InStock => Product.Where(p => p.Stock > 0);   // await Product.InStock.OrderBy(p => p.Name)

// Ranked full-text search — builder.HasFullTextSearch(p => new { p.Name, p.Description }) in static Configure, then:
var hits = await Product.Search(query).Take(20);

// The domain — a value object is one line, a write is the aggregate's own method (docs/domain.md):
public sealed partial record ProductName(string Value) : Text(Value, MaxLength: 200);
public void Reprice(UnitPrice price) { if (Discontinued) throw new KeepsItsPrice(); Price = price; }
public sealed class KeepsItsPrice : Conflict { public override string Sentence => "Discontinued."; }   // a refusal is a type: 409, asserted by type

// Read and write it — no context injected, no service, one aggregate per transaction:
var products = await Product.Where(p => p.Price > 0).OrderBy(p => p.Name);
Product product = await Product.Create(name, price);      // the public Create opener, saved and handed back
await Product.Reprice(id, version, price);                // Find(id, version) → Reprice → Save()
Form.For(Product.Reprice, id)[f => [Ui.Field.Bind(() => f.Price), Ui.Button.Primary.Submit["Save"]]]
await Product.Delete(id, version);                        // its Deleting() asked
var page     = await Product.OrderBy(p => p.Name).Skip(20).Take(20);  // a table's page, in SQL

// A component's read, as a member — read again by itself after any Product save:
private Query<int> Count => Query(() => Product.Count());
Count.IsLoading ? Ui.Text.Role("status")["Loading…"] : Text[$"{Count.Data} products"]
private Command<Guid> Delete => Command((Guid id) => Product.Delete(id));  // Delete.IsPendingFor(id) disables the row's button

// Cache an expensive read; invalidate on write:
var products = await Cache.Remember("products", Load).For(10.Minutes);
await Cache.Forget("products");

// Keep an upload, then link to it — Url does no I/O, so it is safe inside Render:
var saved = await Files.Save(file.OpenReadStream, file.Name, file.Size).Public();
Img.Src(Files.Url(saved.Id)).Alt(product.Name)

// Enqueue work off the request thread — returns as soon as the row is written:
await Jobs.Enqueue(new SendOrderReceipt(order.Id));

// Send mail — queued, retried, and the same line inside a job or a durable handler. The mail is a class:
// public sealed partial class ReceiptMail(Order order) : Mail
// { protected override string Subject => "Your receipt"; protected override Component Body() => Receipt.OrderId(order.Id); }
await Mail.To(order.Email).Send(new ReceiptMail(order));

// Say something happened — from a page, a handler, a job or a hosted service:
await Dispatcher.Publish(new OrderShipped(order.Id));

// In a test, each battery has a fake that records, and runs what it recorded when asked:
using var jobs = Jobs.Fake();   using var mail = Mail.Fake();
await jobs.Run();               mail.Sent().To("ann@example.com").Once();
```

---

Full reference → [the `rask` CLI](cli.md) · Learn it in order → [Tutorial](tutorial/00-overview.md) ·
How do I…? → [Recipes](recipes.md)
