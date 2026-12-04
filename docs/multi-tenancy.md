# Multi-tenancy — one database, each customer's rows kept apart

> **In practice:** [Rask.Data](data.md) · [authentication](authentication.md#accounts-and-tenants) · [cheat sheet](cheatsheet.md).

A product sold to companies usually keeps every company's data in one database and makes sure no company
ever sees another's rows. Each company is a **tenant**. Getting that right by hand means a `Where(x =>
x.TenantId == …)` on every query, a stamp on every insert and a tenant column at the front of every unique
index, and one forgotten predicate is a data leak. Rask does all three from one declaration on the table.

It is **opt-in**. A table that says nothing is one table for everybody, and an app with no tenant-scoped
table has nothing to configure.

## Declaring a tenant-scoped table

One trait on the class partitions a table by tenant — `IBelongsTo<Tenant>`, naming the app's tenant aggregate (the
one that [says `ITenant`](#your-tenant-row-currenttenant)), one of the family that
[chooses what a table carries](domain.md#choosing-what-a-table-carries):

```csharp
public sealed class Tenant : Aggregate<Guid>, ITenant { … }

public sealed class Invoice : Aggregate<Guid>, IHasTimestamps, IBelongsTo<Tenant>
{
    public string Reference { get; private set; } = "";
}
```

That gives the table a `TenantId` column and a query filter no read can compose away; its indexes are
[what you write](#an-index-is-what-you-write). A table that does not say it is shared. A child entity
takes its root's answer and needs no tenant column — see [A child belongs to its root's tenant](#a-child-belongs-to-its-roots-tenant).

The column is the framework's, so the entity does not mention it. One that wants to read its tenant declares
the property, and Rask maps the column to it:

```csharp
public sealed class Invoice : Aggregate<Guid>, IHasTimestamps, IBelongsTo<Tenant>
{
    public Guid? TenantId { get; private set; }
}
```

A read needs no declaration: the read face of a tenant-scoped ROOT carries `TenantId`, read-only and in the
column's own type (`Guid?`, or `int?`/`long?` for [numbered tenants](#tenants-that-are-numbered)), so a read
across tenants can say whose row each one is. A child's face has none — it belongs to its root's tenant.

```csharp
using (Tenant.Across())
{
    var account = await User.Where(u => u.Id == id).Select(u => new Account(u.IsAdmin, u.TenantId)).First();
}
```

**Why an interface the build reads.** Like the other traits, it is read at compile time rather than reflected over,
so a trimmed publish cannot lose it and quietly fall back to "shared". The column's type is not written at all: it
is the tenant aggregate's key, so the tables and the tenant cannot disagree.

### Tenants that are numbered

An app whose tenants are rows with an integer key — `Tenant : Aggregate<int>, ITenant` (or `long`) — keeps that type
in every table that belongs to it: it is the column's, the filter's and the stamp's. The column is a shadow `int?`
until the aggregate declares it, and a declared `TenantId` must have the same type:

```csharp
public sealed class Tenant : Aggregate<int>, ITenant { … }

public sealed class Destination : Aggregate<int>, IBelongsTo<Tenant>
{
    public int? TenantId { get; private set; }     // optional — to read it; long? for a long tenant

    public string Name { get; private set; } = "";
}

using (Tenant.Use(42))
{
    await Destination.Named("Budapest").Save();     // TenantId = 42
    var mine = await Destination.OrderBy(d => d.Name);   // WHERE TenantId = 42
}
```

`Guid?`, `int?` and `long?` are the three types a tenant is kept in — nullable, because a row has none until
it is saved — plus the tenant's own typed id over one of them, and any other is refused when the model is built.
A table of a `Guid` tenant (or a `string` one holding a `Guid`) that declares nothing keeps a shadow `Guid?`.

A tenant keyed by a typed id keeps it in its tables too — `TenantId? TenantId`, or no property at all — and the build
holds every table to it (RASK114 for a `Guid? TenantId` beside a typed tenant):

```csharp
public readonly partial record struct ShopId(int Value);

public sealed class Shop : Aggregate<ShopId>, ITenant { … }
public sealed class Stall : Aggregate<int>, IBelongsTo<Shop>
{
    public ShopId? TenantId { get; private set; }     // optional — to read it
}

using (Shop.Use(new ShopId(42)))                     // on the tenant type, in its own key
{
    ShopId shop = Current.RequiredTenantId;          // ShopId(42); WHERE TenantId = 42
}
```

The id travels as the value it holds, so a `ShopId` over an `int` is carried by the number rule below and a
`Guid` one as itself. A typed user reads the same way: `Current.UserId` is a `UserId?`, `Current.UseUser(userId)`
takes one. A child needs no column at all: it is [read through its root](#a-child-belongs-to-its-roots-tenant), so
it follows the root's number without saying anything.

Inside the framework the tenant is still a `Guid` — a job's row, a cache key — while `Current.Tenant.Id` is your
number again ([your tenant row](#your-tenant-row-currenttenant)); a number
travels inside it by a fixed rule: **the first eight bytes are zero and the last eight are the number,
big-endian**. Tenant 42 is `00000000-0000-0000-0000-00000000002a`, readable by eye on a job row or in a log, and
it is what lets a job enqueued in tenant 42 run in tenant 42. No generated `Guid` has those eight zero bytes,
so a real identifier is never taken for a number. Two consequences:

- A tenant that is **not** a number — a `Guid` from a claim — met by a table that keeps a number is refused
  with an exception, on a read as on a write, rather than compared with something. So is a number too large
  for an `int` column, which would otherwise truncate into another tenant's.
- Tenant `0` is `Guid.Empty`, which the batteries read as "no tenant". Number tenants from one.

### Tenants kept as text

A table made by another tool may keep its tenant — still a `Guid` — as TEXT, in a column of its own name. Declare
the `Guid?` and say how it is stored; Rask filters and stamps in the column's own text, on the entity and on its
read face alike:

```csharp
public sealed class Partner : Aggregate<string>, ITenant { … }     // its key the text of a Guid

public sealed class Company : Aggregate<string>, IBelongsTo<Partner>
{
    public Guid? TenantId { get; private set; }

    public static void Configure(EntityTypeBuilder<Company> builder)
    {
        builder.ToTable("Company");
        builder.Property(c => c.TenantId).HasColumnName("tenantId").HasMaxLength(1000).HasConversion<string>();
    }
}
```

The text is the `Guid`'s lower-case form (`0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11`). A column that already holds
upper-case text is found only where text compares without regard to case — SQL Server's default collation does;
on SQLite or PostgreSQL either make the column's collation say so or store the lower-case form. The filter binds
the text as a parameter, so an index on the column is used.

### A child belongs to its root's tenant

**Only the aggregate root carries the tenant.** Every entity under it — a child in the root's collection, a
grandchild in the child's — is part of that aggregate and belongs to the root's tenant, so it needs no tenant
column and you write nothing for it: no `TenantId`, no trait, no configuration, no filter. Its own read face
(`Chip.Where(…)`) is filtered **through the root**, along the path the aggregate's own collections already make —
an `EXISTS` on the parent's key and tenant, one per level for a grandchild.

```csharp
public sealed class Driver : Aggregate<string>, IBelongsTo<Partner>
{
    public Guid? TenantId { get; private set; }                   // tenantId, text
    public IReadOnlyList<Chip> Chips => _chips;                   // by driverId
}

public sealed class Vehicle : Aggregate<string>, IBelongsTo<Partner>
{
    public Guid? TenantId { get; private set; }
    public IReadOnlyList<Chip> Chips => _chips;                   // by vehicleId
}

public sealed class Chip : Entity<string>
{
    public string Code { get; private set; } = "";
    public string? DriverId { get; private set; }                 // one of the two is set,
    public string? VehicleId { get; private set; }                // the other is NULL
}

using (Partner.Use(acme))
{
    var chips = await Chip.Where(c => c.Code.StartsWith("A"));    // a driver's AND a vehicle's — Acme's only
}
```

```sql
WHERE EXISTS (SELECT 1 FROM Driver AS d
              WHERE d.TenantId IS NOT NULL AND d.TenantId = @tenant AND d.Id = c.DriverId)
   OR EXISTS (SELECT 1 FROM Vehicle AS v
              WHERE v.TenantId IS NOT NULL AND v.TenantId = @tenant AND v.Id = c.VehicleId)
```

**One type under two roots.** A table that serves two parents is ONE child type, held by both collections; its
filter has an `EXISTS` for each tenant-scoped parent, OR'd, so `Chip.Where(…)` returns both kinds and only the
current tenant's. Each key is optional — a chip holds one and NULL in the other — and the read face has a
navigation back to each (`chip.Driver`, `chip.Vehicle`), `null` on the side it does not belong to. A chip taken
out of its parent's collection is deleted at the save, rather than left a row no parent holds.

What follows from reading through the root:

- Every read of the child — `Where`, `Count`, a projection, an `Include` from the root — asks the parent with an
  `EXISTS` that seeks the parent's key, and `Tenant.Across()` drops the question, as it does for any table.
- "Through the root" means the parents' own filters: a child whose parent is soft-deleted is not read on its own
  either. A row whose parent keys are all NULL belongs to nobody, and only `Tenant.Across()` reads it.
- A child is written only under a parent of the tenant in flight. A parent the context holds answers from its
  own tenant; one it does not hold is looked up through the tenant filter, once per save. A child added to, moved
  to, changed or deleted under another tenant's parent is refused with an `InvalidOperationException`.
- A unique index on the child names no tenant, so — like [any index](#an-index-is-what-you-write) without
  `TenantId` — it holds across every tenant, and its declared rule is asked about every tenant's rows. Put the
  parent's key in the index (`(DriverId, Code)`) when unique within the parent is the rule you mean.
- The path is read from the model. A tenant-scoped child that a context maps with no relationship up to its
  aggregate is refused when the model is built, naming the entity — never read unfiltered.

**A child that already keeps a column.** An existing table may hold the tenant on its children too. Declare it
(`public Guid? TenantId { get; private set; }`, or `int?`/`long?`) and it is kept: stamped with the **root's**
tenant — inside `Tenant.Across()` as well — and refused at the save if it disagrees with the root's. It is NOT
filtered on: the child is still read through its root, so a legacy row whose column is NULL is its parent's, and
editing one is not refused for it. **A member's name never turns tenant filtering on** — public or internal,
declared or shadow, a `TenantId` on a child is data; only `IBelongsTo<Tenant>` on the aggregate root partitions. Before #1251 every child got a shadow `TenantId` column; one that relied on it and declares nothing now
reads through its root, and the next migration Rask makes drops that column. Read the migration, and declare
the property if the column should stay.

### An aggregate that belongs to another one's tenant: `IBelongsToTenantThrough<T>`

Some aggregates are not held in a collection and keep no tenant of their own, but belong to whoever owns the
aggregate they point at — a distribution of a supply, a pairing of a fueling. The class says which aggregate:

```csharp
public sealed class Distribution : Aggregate<DistributionId>, IVersioned, IBelongsToTenantThrough<Supply>
{
    public SupplyId Supply { get; private set; }     // the key the tenant is read through
}
```

It gets no `TenantId` column. Its filter is the child's: an `EXISTS` on the `Supply` its key names, through the
supply's own filters, and a save under another tenant's supply is refused — a `RaskValidationException` under the
key's field, as for [any reference](#a-reference-names-a-row-of-the-same-tenant). The relationship is the
strongly-typed id's, or a foreign key its `Configure` maps (`b.HasOne<Supply>().WithMany().HasForeignKey(…)`); a
model with neither is refused when it is built. A row whose key is NULL belongs to nobody.

### One read across tenants: `X.Across(reason)`

A rule sometimes has to see every tenant's rows — a sign-in name unique across all of them, a chip lent to another
partner. Say so on the one query, with the reason:

```csharp
if (await User.Across("a user name is unique across every partner").Any(u => u.Username == Username && u.Id != Id))
    yield return Problem.At(Username, Texts.UsernameTaken);
```

It lifts the tenant filter — and only that one — from every table the query reads: a child read through its
parent, and an `IBelongsToTenantThrough` aggregate, are read across too, while a soft-deleted row stays hidden. The reason
is required and never empty, so each crossing says what it is for where a reviewer reads it. It only reads: a row it
hands back is still saved in the tenant it belongs to. `Tenant.Across()` remains for a block of work — an admin
tool, a migration — that spans tenants as a whole.

## Where the tenant comes from

**The signed-in user's.** The tenant is an outcome of authentication rather than an input to routing: signing
in finds the user, and the user says which tenant they belong to. It travels on the `ClaimsPrincipal` as the
`rask:tenant` claim (`Tenant.ClaimType`), and the data layer reads it back — which is what lets a page do this
with nothing passed to it:

```csharp
var invoices = await Invoice.OrderByDescending(i => i.CreatedAt).Take(20);
```

A restored session carries the claim too, so a reconnect comes back in the same tenant. The same holds for
every HTTP request — a minimal API, a controller, a CQRS endpoint — because the host makes the request's
services ambient for the data layer after authentication has run.

Which tenant the work is for is answered in this order: an explicit `Tenant.Use` scope first, then the signed-in
user's claim — or, in an app that registered one, [its resolver](#from-the-request-a-resolver) in the claim's place
— and none inside `Tenant.Across()` or `Tenant.None()`. Your code reads it as [your own tenant
row](#your-tenant-row-currenttenant), `Current.Tenant`. See [`Current`](data.md#the-current-user--current) for the
user it answers alongside.

### Putting a user in a tenant

Rask.Auth records the tenant on the account row but does not decide it — your app does, usually when an
invitation is accepted or a company signs up. The `User` says `IBelongsTo<Tenant>` like any table of the tenant's,
declares the column in the tenant's key, and says what joining means; the registration lambda sets it in the same
insert:

```csharp
public sealed partial class User : Aggregate<UserId>, IUser, IBelongsTo<Tenant>
{
    public TenantId? TenantId { get; private set; }

    public void JoinTenant(TenantId tenant) => TenantId = tenant;
}

await auth.Register(model.Email, model.Password, (User user) => user.JoinTenant(invite.TenantId), ReturnUrl);
```

On an account the trait types the column, makes it a foreign key to the tenant and partitions nothing: an
administrator's row has no tenant, and sign-in finds an account before it knows its tenant, so the accounts are never
filtered or stamped. An account an administrator creates with `Accounts.Create` joins the tenant they act in.

A user with no tenant — an administrator — carries no claim, and is covered [below](#administrators).

### From the request: a resolver

An app that knows its tenant some other way — a host name per customer, a header, a route value, a request
service it already has — says so once, and that replaces the claim as the source:

```csharp
builder.Services.AddRaskTenant(sp => sp.GetRequiredService<ICurrentRequest>().TenantId);   // int?, long? or Guid?
```

The function is handed the services of the work in flight and returns its tenant, or `null` when it belongs to
none. A request asks it **once**, as it starts. A live session asks it **at every event** — as a connection
attaches (one that attaches while a handler runs, when that handler has finished: a handler works in one tenant
from start to end), before each handler, and as the page's address moves — so the tenant a page works in is the
one its user has *now*, as it would be if each update were a request. `Current.Tenant`, every filter and every stamp
then use the answer.

| | With a resolver registered |
|---|---|
| `Tenant.Use(id)` / `Tenant.Across()` | still win. A background job goes on running in the tenant its row recorded, and there the resolver is not even asked |
| a signed-in user with no tenant claim | works in the resolved tenant — an administrator on a customer's host, or anybody in an app that signs people in itself |
| a signed-in user whose claim names **another** tenant | refused: reading the tenant throws `ForbiddenException` |
| the resolver returns `null` | [no tenant](#when-the-resolver-names-no-tenant): reads are empty, writes are refused |

**What `sp` is.** Under a Rask host — `RaskApp`, or a host wired by hand with
[`AddRaskData<TContext>(o => …)` and `app.UseRaskData()`](data.md#a-second-context-beside-the-one-you-have):

| The work | `sp` | When it is asked |
|---|---|---|
| an HTTP request — an endpoint, a controller, the GET that renders a page | that request's `RequestServices` | as the request reaches `UseRaskData()`, after authentication |
| a live session — a page's handlers, its re-renders | the **session's** own scope, which lives as long as the page is open | on the session's first render, inside the request that opened the page; then again as each connection attaches, before each handler and as the address moves. A render the server starts itself works in the tenant the last of those named |

**Where a live page's resolver can read the tenant from.** At an event the request in flight is the page's
*connection* — the socket's upgrade, or a post of the HTTP fallback — not the page's own `GET`:

| The tenant lives in | Read it from | At an event |
|---|---|---|
| the signed-in user | `Current.Principal` | the session's principal as it is now: after a revalidator replaced it, after a reconnect brought a new token |
| the host name, or a cookie | `IHttpContextAccessor` | the connection's request carries both, as the page's did |
| the page's address — `/t/{tenant}/…` | `sp.GetRequiredService<RouteState>().Path` | the session's own route, which follows the page as it navigates in place. **Not** the request's path or its route values: the connection's request is `/rask/ws` |
| a header only the page's request carried, a route value of the `GET` | — | is not there. See below |

```csharp
builder.Services.AddRaskTenant(sp => TenantIn(sp.GetRequiredService<RouteState>().Path));      // /t/7/orders → 7
builder.Services.AddRaskTenant(_ => PartnerOf(Current.Principal));                              // the token's claim
```

**A resolver that stops answering is told so.** One that named a tenant when the page opened and names none at
an event — for the same user, on the same page — has not learned anything new: it read something only the
page's own request carried. Reading nothing then would look exactly like an empty table, so the first read of
the tenant **throws** a `MissingTenantException` that says so and names the two places above. A user who signed
out, or a page that navigated to an address with no tenant in it, is taken at the resolver's word: no tenant.

Three more things to know when writing one:

- **A live session's scope is not a request's.** A *scoped* object a middleware filled in for the request is a
  different, empty instance in the session's scope — read the request through `IHttpContextAccessor`, or
  resolve a singleton that does.
- **It also runs for background work that recorded no tenant** — a recurring job the host scheduled — where
  there is no request. Return `null` then; do not assume one.
- **It must not read the tenant it is being asked for.** Resolve it from the request, or from a table that is
  not tenant-scoped (the table of tenants itself); a resolver that reads `Current.Tenant` is told so.

What a session's [queries](query.md) read for the tenant before is dropped when the answer changes, and read
again for the new one.

`AddRaskTenant` is called once; a second registration is refused at startup.

#### When the resolver names no tenant

```csharp
await Invoice.Count();                    // 0
await Invoice.Find(id);                   // null
await Invoice.For("A-1").Save();          // MissingTenantException
```

A request on a host no customer owns is an ordinary thing in an app that resolves its tenant from the request,
so it is not an error to read there: a tenant-scoped table is **empty**. It is never every tenant's rows, and
never the rows that belong to no tenant either. Every write to one — create, update, delete — is refused with
a `MissingTenantException` (an `InvalidOperationException`), because a row saved for nobody is a row nobody
can read. This is the one place the rule [below](#a-read-with-no-tenant-throws) gives way, and only for an app
that registered a resolver.

## Your tenant row: `Current.Tenant`

Say which of your aggregates is the tenant, once, and `Current.Tenant` is that tenant's own row — as Rails'
`Current.tenant` and Laravel's `tenant()` are:

```csharp
public sealed class Tenant : Aggregate<int>, IDeletable, ITenant
{
    public string Name { get; private set; } = "";
    public string Currency { get; private set; } = "HUF";

    public void Rename(string name) => Name = name;
}
```

```csharp
var currency = Current.RequiredTenant.Currency;          // TenantRead — the tenant's read face
if (Current.Tenant is { } tenant) title = tenant.Name;   // null when the work belongs to no tenant
```

| Member | What it answers |
|---|---|
| `Current.Tenant` | the tenant's read face (`TenantRead?`), or `null` with no tenant, inside `Tenant.Across()` or `Tenant.None()` |
| `Current.RequiredTenant` | the same row, or an `InvalidOperationException` when there is no tenant |
| `Current.Tenant.Id` | your key, in its own type — `int` here; a `Guid`, a `long` or a `string` elsewhere |
| `Current.TenantId` | the same key without reading the row (`int?` here), or `null` with no tenant, inside `Tenant.Across()` or `Tenant.None()` |
| `Current.RequiredTenantId` | the same key, or an `InvalidOperationException` with no tenant or inside `Tenant.Across()` |
| `Tenant.Current` | `Current.Tenant`, read off the tenant type itself |

`Current.TenantId` is what to read instead of the tenant claim by hand:

```csharp
// before
var tenant = int.Parse(Current.Claim(Tenant.ClaimType)!);

// after
var tenant = Current.RequiredTenantId;
```

A numbered tenant's claim may hold the number written out (`"12"`) or the `Guid` that carries it; both name
tenant 12.

The build generates both from the `ITenant` declaration. Its key is a `Guid`, an `int`, a `long`, or a `string`
holding a `Guid` ([kept as text](#tenants-kept-as-text)), or a typed id over a `Guid`, an `int` or a `long`, and it is
the key the tables that say `IBelongsTo<Tenant>` keep in `TenantId` — a `TenantId` one declares in another type is
[RASK114](diagnostics.md#rask114). Two aggregates that say `ITenant` are [RASK113](diagnostics.md#rask113); a table
that belongs to an aggregate other than the one that says it is [RASK146](diagnostics.md#rask146); a project with
tables that belong to a tenant and no `ITenant` is warned with the line to add ([RASK115](diagnostics.md#rask115)).

**It is not a query.** The row is read once per tenant and held for the whole process — per database, so two apps
in one process (two tests side by side, each on its own `TestDatabase`, both with a tenant 2) never read each
other's row: the framework reads it as
each request, live event, job, mail and outbox message starts, so `Current.Tenant` in a render, a handler or a
factory is a lookup. Read inside your own `Tenant.Use(id)` before anything has, it is read there and then — one
synchronous query, counted on the `rask.data.current_row.queries` metric (meter `Rask.Data`) — and held after.

**It is always the tenant in flight.** The row is looked up by the tenant the work is for *now*, so a nested
`Tenant.Use(other)` reads `other`'s row and the outer one comes back when the scope ends. A tenant whose row is gone
— deleted, or never written — throws a `MissingTenantException` rather than reading as no tenant, and nothing is
held for it.

**It is read-only.** It is the read face, with nothing to save. To change the tenant, load the aggregate:

```csharp
var tenant = await Tenant.Find(Current.RequiredTenant.Id);
tenant!.Rename(name);
await tenant.Save();
```

The save drops what every process-local copy held, so the next `Current.Tenant` reads the new row. Another server
sees it within 60 seconds, which is how long a held row is trusted.

`Current.Tenant` used to be the tenant's `Guid`. The framework keeps that internally — a job's row, a cache key, a
stored file still record it — and your code reads the row's `Id` instead.

### Every table points at its tenant

A tenant that still has rows should not be deletable, and only the database can refuse that for every table at
once. There is nothing to say: a table that says `IBelongsTo<Partner>`, where `Partner` is the aggregate that says
`ITenant`, refers to the partner's key. Give the tenant the sentence a refused delete says:

```csharp
public static void Configure(EntityTypeBuilder<Partner> b) =>
    b.WhenReferenced("A partner that still has data is not removed.");   // what a refused delete says
```

Every such table that keeps a `TenantId` column gets a foreign key to the tenant's key — `NO ACTION` on
delete, named by your [`ConstraintNames`](data.md#app-wide-model-rules-one-iraskmodel) rule
(`ConstraintKind.ForeignKey`, so `{Table}_{column}_fkey` gives `Driver_tenantId_fkey`) or else
`FK_{table}_{tenant}_{column}`. The migrations make it on SQL Server and PostgreSQL, and a database made from the
model makes it on all three — so `TestDatabase.Start<T>()`'s SQLite refuses `Partner.Delete` just as production
does, and the refusal is the `WhenReferenced` sentence. A row written for a tenant that is not there is refused too,
so a test makes its tenant before its rows.

It is the database's key and **not a relationship of the model**: EF Core relates only properties of one type, and
a tenant kept as text is a `Guid` to its tables and a `string` to its own row. So a save does not order its
commands by it, nor delete a tenant's rows with it; it is carried in the model snapshot as an annotation
(`Rask:TenantReference`), and Rask's providers (`UseRaskSqlite`, `UseRaskSqlServer`, `UseRaskPostgres`) write it.
SQLite makes a foreign key only with its table, so there a migration that adds it to an existing table adds
nothing; a new table, or a database made from the model, has it.

**A database that already has these keys** — made by another tool, or by a hand-written migration — keeps them:
the first migration that sees them adds one `AddForeignKey` per table; with your naming rule giving
the names the database already has, delete those operations from its `Up` and `Down` (the snapshot keeps the
declaration) and the migrations agree with the database from then on.

## Saying which tenant explicitly

The scopes are on your tenant type — the aggregate that says `ITenant` — so they read as the tenant they open:

```csharp
using (Tenant.Use(acmeId))          // work as this tenant, by its own key (an int, a Guid, a TenantId…)
{
    await Invoice.Create(number, total);
}

using (acme.Use())                  // the same, from the tenant's row
{
    await Invoice.Create(number, total);
}

using (Tenant.Across())             // deliberately span tenants — an admin tool, a migration
{
    var total = await Invoice.Count();
}
```

`Tenant.Use(id)` takes the key the tenant is keyed by and nothing else — `Tenant.Use(42)` for an `int` tenant,
`Shop.Use(new ShopId(42))` for a typed one — and `Tenant.Across()`, `Tenant.None()`, `Tenant.IsAcrossTenants` and
`Tenant.ClaimType` are on it too. An explicit scope always beats the principal, which is what a background job relies on. `Tenant.None()` clears
the tenant for its scope — the signed-in user's and the resolver's too — for a test, or for code that has to find
a user before it can know their tenant. Inside it `Current.Tenant` is `null` and a tenant-scoped read throws.

## Administrators

An administrator belongs to no tenant, so they carry no tenant claim, and a tenant-scoped read throws until
they say which tenant they are acting in. That is intended: an admin should choose a tenant, not silently read
across all of them.

### Acting in a tenant

With [Rask.Auth](authentication.md#accounts-and-tenants), an administrator chooses once and every page works in it:

```csharp
Ui.Button.OnClick(() => auth.ActInTenant(partner.Id, returnUrl: "/orders"))["Work in this partner"]   // Guid or a number
Ui.Button.OnClick(() => auth.LeaveTenant(returnUrl: "/tenants"))["Back to all partners"]
```

The choice is kept on the **sign-in** — the `Session` row the cookie names (`Session.ActingInTenant`) — and comes
back as the `rask:tenant` claim each time the principal is rebuilt from it, so `Current.Tenant` answers it with
nothing else to configure:

| | The chosen tenant |
|---|---|
| the next request, the page's first `GET` | is `Current.Tenant` — the cookie resumes the session, and the session names it |
| a reconnect, a bearer token of the same sign-in | still is: both resume the same session |
| the user's other open live pages | work in it from their **next event**, and render again for it (below) |
| another device, a new sign-in | chooses for itself: the choice belongs to one session |
| signing out | ends the session, and the choice with it |

Who may choose is the role `AuthOptions.ActInTenantRole` — `admin` by default, `null` turns choosing off — and
only a user who **belongs to no tenant**: somebody signed in to one customer is refused rather than let into
another. Both are read from the user's row at every request, so taking the role away takes the chosen tenant
with it. On the Server host the click stores the choice and loads `returnUrl` as a fresh page; in WebAssembly
and from any other client it is `POST /api/auth/tenant` with `{ "tenant": "…" }` (`null` leaves), which
needs the `X-Rask-Auth` header and is refused (`403`) when the browser says another site sent it
(`Sec-Fetch-Site` other than `same-origin`).

**Only a tenant the app has.** With a tenant aggregate (the one that says `ITenant`), a choice of an id it has no row
for — deleted, or never written — is refused with `AuthError.NotAllowed` ("No tenant has that id."), `400` from the
endpoint, and the sign-in keeps acting where it was. The row is read the way `Current.Tenant` reads it, and only for
somebody who may choose, so nobody else learns which tenants exist. An app with no tenant aggregate has no rows to ask,
and any id is taken as before.

**Pages already open follow; they are not ended.** A live page of the same sign-in in another tab asks about its
session before each event, finds a principal in another tenant, and renders again in it — every read is made
afresh, as for [a resolver's answer that changed](#from-the-request-a-resolver). What a component holds in its
fields stays, and cannot leak into the new tenant: [a row belongs to the tenant it was loaded
in](#writes-stamp-it-and-it-never-moves), so saving one loaded before the switch is refused.

**With a [resolver](#from-the-request-a-resolver), the resolver still decides.** The chosen tenant is the
principal's claim, so a resolver that reads `Current.Principal` sees it; one that names a *different* tenant
refuses the request, as for any claim that disagrees with it.

### With your own sign-in

An app that signs its users in itself — a refresh-token cookie, a JWT — has no Rask session row to keep the
choice on. Rask keeps it in a cookie of its own, or hands it to you to write into your sign-in. Map the choice
before `MapRask`.

**Kept by Rask.** Say what names the sign-in — the session id, the refresh token's id — and write nothing:

```csharp
app.MapRaskTenantChoice(
    find: (Guid id, HttpContext http) => Partners.Find(http, id),          // null: no such tenant (400)
    configure: o => o.Cookie(signIn: user => user.FindFirst("sid")?.Value));
```

The choice goes into the `rask-tenant` cookie — protected by ASP.NET Data Protection, `HttpOnly`, `Secure`,
`SameSite=Lax`, ending with the browser session — holding the tenant and a hash of the sign-in. On every request
Rask's `IClaimsTransformation` reads it back as the `rask:tenant` claim (`Tenant.ClaimType`), so `Current.Tenant`
answers it with nothing else to configure, while all of these still hold:

| The cookie is read back only when | otherwise |
|---|---|
| it was written in the **same sign-in** (`o.Cookie`'s key) | a new sign-in, another device: no tenant chosen |
| the user still holds `o.Role` and does not `o.BelongsToTenant` | taking the role away takes the tenant with it |
| `find` still knows the tenant — asked once per request, only for somebody who may choose | a deleted tenant is no longer acted in |
| nobody altered it | an altered cookie is ignored |

Leaving deletes the cookie. `Current.MayChooseTenant` answers the same rules for the page that offers the choice —
show the picker only when it is `true`. Rask's transformation runs every other `IClaimsTransformation` registered
first; register yours **before** `AddRask`, or mapping with `o.Cookie` refuses to start. Mapping it in an app that
signs in through Rask.Auth refuses to start too: Rask.Auth keeps the choice on its session.

**Pages already open follow.** With `o.Cookie` — or `o.SignIn = user => …` beside an `onChosen` of your own — Rask
remembers what each sign-in chose last, and a live page of the same sign-in in another tab acts in it from its
**next event**: its `rask:tenant` claim is swapped and the page renders again, as with Rask.Auth. An
`ISessionRevalidator` of yours that builds the principal afresh need not know about the choice — the tenant is put
back on what it answers. The memory is the process's: on a server farm, another instance's open pages follow at
their next reload.

**Written by you.** An app that keeps the tenant in its own token passes `onChosen` instead:

```csharp
// A cookie tied to the sign-in (read back by your scheme or a resolver)
app.MapRaskTenantChoice(
    find: (Guid id, HttpContext http) => Partners.Find(http, id),          // null: no such tenant (400)
    onChosen: (http, partner) =>
    {
        PartnerCookie.Write(http, partner);                               // null partner: the admin left
        return Task.CompletedTask;
    });

// A numbered tenant in a reissued token
app.MapRaskTenantChoice(
    find: (long id, HttpContext http) => Partners.Find(http, (int)id),
    onChosen: async (http, partner) => TokenCookie.Write(http, await Tokens.Issue(http.User, partner)),
    configure: o => o.BelongsToTenant = user => user.HasClaim(c => c.Type == "ownTenant"));
```

Rask owns the endpoint — `POST /api/tenant` (`o.Path`) with `{ "tenant": "…" }`, the `X-Rask-Auth` header,
`403` when the browser says another site sent it — and who may choose, by the same rules as Rask.Auth: a signed-in
user who holds `o.Role` (`admin`; read with `IsInRole`) and does not `o.BelongsToTenant` (nobody, by default —
answer from the account, not the tenant chosen now). The id is a `Guid` or a number; `find` turns it into your
tenant, and `onChosen` runs only for an allowed choice. Leaving posts `null` and hands `onChosen` a `null` tenant.

A live page chooses exactly as with Rask.Auth — `Auth.ActInTenant(partner.Id, returnUrl: "/orders")`,
`Auth.LeaveTenant(returnUrl: "/tenants")` — and the choice is handed to `onChosen` on the browser's own request
(the sign-in relay's single-use ticket), which then loads `returnUrl` in the new tenant. From WebAssembly or any
other client, post to the path yourself.

### A scope of your own

An admin page that works in a tenant for one piece of work, rather than for the whole sign-in, opens a scope
around it:

```csharp
private Guid _tenant;   // chosen from a list of tenants

private async Task Load()
{
    using (Tenant.Use(_tenant))
    {
        _invoices = await Invoice.OrderByDescending(i => i.CreatedAt);
    }
}
```

A report over every tenant is `Tenant.Across()` — one greppable thing a reviewer can find.

### Writing in a partner's tenant

An administrator who acts in a tenant — chosen for the sign-in, named by the resolver, or opened with
`Tenant.Use(partner)` — writes in it exactly as one of its own users does, with nothing crossed:

- **Every write is that tenant's.** A generated entry (`await Note.Write(…)`, `Note.Change(id, version, …)`), a
  `Save()` and a `Form.For` submit stamp a new row with the tenant in flight, and every read — the operation's own
  load, a rule's `Where(…)` — sees that tenant's rows alone.
- **The references are checked against it.** A reference the save sets must name a row of that tenant
  ([below](#a-reference-names-a-row-of-the-same-tenant)) — or a row of **no** tenant, whose `TenantId` is NULL: the
  administrator's own account, seeded with none, is nobody's to keep apart, so a note that names its author saves.
  Another tenant's row is still refused.
- **A form works in the tenant of the request.** A `Form.For` asks its dry run as each field is left and runs the
  entry on submit, each in an event of its own, so the tenant it works in is the one each event resolves — the
  sign-in's choice or the resolver's answer. A `Tenant.Use` a page opened around its own read does not reach them:
  choose the tenant for the sign-in, or let the resolver name it.

```csharp
// Before: an administrator's note was saved across tenants, stamped by hand, so the author's reference passed.
public async Task SaveNew()
{
    TenantId = Current.TenantId;
    using (Tenant.Across())
    {
        await this.Save();
    }
}

// After: the tenant in flight is the partner's, and the author — of no tenant — is a reference any tenant may make.
await note.Save();
```

## A read with no tenant throws

```csharp
await Invoice.All;   // InvalidOperationException, when nothing says which tenant
```

Deliberately, and it is the decision most worth understanding. Returning *nothing* would be safe against
leaks and **indistinguishable from an empty database** — the failure that costs the most time to find.
Returning *everything* would be the leak itself. So it refuses, and says how to say which tenant.

An app that registered a [resolver](#from-the-request-a-resolver) has told Rask that "no tenant" is an answer
it gives on purpose, and there the read is empty instead — see
[When the resolver names no tenant](#when-the-resolver-names-no-tenant).

## `IgnoreQueryFilters()` does not cross tenants

```csharp
await Invoice.IgnoreQueryFilters();   // includes soft-deleted; SAME tenant
```

It means "include soft-deleted rows" and leaves the tenant filter exactly where it is, so an existing call
never quietly becomes a cross-tenant read the day an aggregate says `IBelongsTo<Tenant>`. Crossing tenants is
`Tenant.Across()`. This uses EF Core 10's named query filters.

## An index is what you write

Rask adds nothing to an index. A key that is unique **within a tenant** names `TenantId` in the index; a key that
is unique **across every tenant** — a sign-in name, an external reference — does not, and says so with
`.AcrossTenants("why")`:

```csharp
public static void Configure(EntityTypeBuilder<User> builder)
{
    builder.HasIndex(u => u.Username).IsUnique("Ez a felhasználónév foglalt.")
        .AcrossTenants("a sign-in name is unique across every partner");                    // every tenant's rows
    builder.HasIndex(u => new { u.TenantId, u.Badge }).IsUnique("This badge is handed out."); // one tenant's rows
}
```

On an aggregate that says `IBelongsTo<Tenant>`, a unique index, a `HasAlternateKey` or a `NoOverlap` rule whose
columns leave `TenantId` out is [RASK197](diagnostics.md#rask197) — a warning, an error under `<RaskStrict>` —
because the uniqueness then holds across all tenants: one partner's `"kovacs"` refuses another's. The quick-fix puts
`TenantId` first (`u => u.Username` becomes `u => new { u.TenantId, u.Username }`). On an
`IBelongsToTenantThrough<T>` aggregate the column it asks for is the key its tenant is read through. When the
crossing IS the rule, `.AcrossTenants("why")` says it on the index (or the key, or the rule) — the reason is required
and never empty, like [`X.Across(reason)`](#one-read-across-tenants-xacrossreason)'s, so it is read where a reviewer
reads the index. It is a declaration and nothing else: the index, the model and the migration are what they were.

Put `TenantId` first in an index that holds per tenant: the filtered query reads it from the front. A declared
`TenantId` is what the second line needs; for a shadow one, name it as a string —
`builder.HasIndex(Columns.TenantId, "Badge")`. An index is kept exactly as written, wherever it was declared —
`Configure`, an `[Index]` attribute, a context of your own — with its [message](data.md#what-a-unique-indexs-violation-says),
its `HasDatabaseName("…")` and its filter, so a violation is recognised by the name the database reports.

Its unique rule is asked the same way — by [a form over the aggregate's entry](domain.md#what-a-form-over-an-entry-asks-by-itself),
through its dry run ([what a form asks](data.md#the-database-decides-a-save-asks-nothing-first)) — over exactly the index's columns:
one that names `TenantId` about the row's tenant, one that does not about every tenant's rows, so a name another
tenant holds is refused at the field, and by the index at the save, with the index's message, and never tells the caller whose
it is. Only the tenant filter is lifted for that question; a soft-deleted row counts the way it does for any
other rule.

## Writes stamp it, and it never moves

A create records the tenant in flight — the signed-in user's, with no `Tenant.Use` needed. An update that
would move a row to another tenant is refused: copy the row into the other tenant instead. **A row belongs to
the tenant it was loaded in**: saving or deleting one while another tenant is in flight — or none — is refused
with an `InvalidOperationException`, and so is adding a row that already names another tenant, or a child to an
aggregate loaded in another — or [under another tenant's parent](#a-child-belongs-to-its-roots-tenant), for a child
read through its parent; `Tenant.Across()` is how to do any of them on purpose. The column is never
a parameter of a generated `Create` or `Update`, nor a field of a form over one, declared or not, so a post cannot set it. Inserting a tenant-scoped row inside `Tenant.Across()`
is refused too, unless the row's `TenantId` is already set, because "across" names no tenant to stamp.

## A reference names a row of the same tenant

The database's foreign key says only that the row exists — in **any** tenant. So a save checks it too: every
reference a tenant's row **sets** to another tenant-scoped table — an aggregate that belongs to the tenant, a child, an
[`IBelongsToTenantThrough`](#an-aggregate-that-belongs-to-another-ones-tenant-ibelongstotenantthrought) aggregate's own parent —
must name a row the tenant in flight reads. One of another tenant's, or none at all, refuses the save with a
`RaskValidationException` **under the reference's field** (`CompanyId`, or `Axles[1].DepotId` for a child's), so a
form shows it where the reader picked it and the method needs no guard of its own:

```csharp
public static void Configure(EntityTypeBuilder<Vehicle> b) =>
    b.HasOne<Company>().WithMany().HasForeignKey(v => v.CompanyId).OnDelete(DeleteBehavior.Restrict);

// Before: every method that sets the id asked first.
public async Task Change(int? companyId, …)
{
    Refuse.When(companyId is { } company && await Company.Choice(company) is null, () => CompanyId, NoSuchCompany);
    CompanyId = companyId;
}

// After: the save asks — for every reference it sets, at once.
public void Change(int? companyId, …) => CompanyId = companyId;
```

- **The sentence** is the relationship's `WhenMissing("…")`, else the referenced entity's — `b.WhenMissing("No such
  company.")` in `Company`'s `Configure` answers for every reference to a company — else "No such company.", named after
  the referenced aggregate ([what a missing reference says](data.md#what-a-missing-reference-says)). A row of another
  tenant's and no row at all are told the same — here and by the foreign key of a reference to a table no tenant
  partitions — so the answer never says that somebody else has it.
- **A function names the id**: `b.Reference(t => t.Company).WhenMissing(id => $"No such company: {id}.")`, or
  `b.WhenMissing(id => …)` on the referenced entity. `id` is the referenced aggregate's own key type (`CompanyId`),
  typed by the overload its read face generates. Nothing is read for it — the id is the one the person chose — so it
  is told alike for a row that is not there and another tenant's. A function answers before a string at the same
  level: the relationship's function, its string, the entity's function, its string, "No such company.".
- **Only what the save sets is asked**: every reference of an added row, a changed row's only when its value
  changed, never a NULL. A row added in the same save — the company and the vehicle saved together — is the
  tenant's by construction and asks nothing. A row written inside `Tenant.Across()` keeps a reference across
  tenants, and saving it again with that reference untouched is not refused.
- **One query per referenced table per save**, whatever the number of rows: `WHERE Id IN (…)` over every key the
  save sets to that table, through its own filters — the tenant's, a child's through its parent, the soft
  delete's (a soft-deleted row is not there to pick). A key of several columns is asked row by row.
- The references are the model's: a relationship its `Configure` maps, or one EF Core finds. An id with no
  relationship behind it is a plain column, and only the read face infers a join from it.
- **A row of no tenant may be named from any tenant.** A tenant-scoped row whose `TenantId` is NULL — an
  administrator's account, seeded with none — belongs to no customer, so a reference to it crosses no boundary:
  a note an administrator writes in a partner's tenant names its author and saves
  ([Writing in a partner's tenant](#writing-in-a-partners-tenant)). It is asked only for a key the tenant's own read
  missed, with the soft delete still standing.
- `Tenant.Across()` is the deliberate way round. `ExecuteUpdate` and `BulkInsert` with `SkipChangeTracking` do not
  pass through the save, so they are not checked.

## Rows every tenant shares: `ISharedBy<Tenant>`

Some rows belong to nobody and everybody: the products a fuel card can buy, the providers that sell them, the
countries a toll is paid in. One row per product is right, because two customers who buy diesel at the same provider
buy the same diesel. A customer's picker, though, should offer the products **it** buys, not the thousands every
customer ever has. A plain table (no trait) shows every row to every tenant, and an `IBelongsTo<Tenant>` table copies
the row into each one. `ISharedBy<Tenant>` is the third answer: one row, shared, and each tenant reads the rows it
uses.

```csharp
public sealed class Product : Aggregate<ProductId>, ISharedBy<Tenant>, IUpdatable, IDeletable
{
    public ProductName Name { get; private set; }
    public BelongsTo<Provider> Provider { get; private set; }
    public bool GasRefund { get; private set; }
}

public sealed class Transaction : Aggregate<TransactionId>, IBelongsTo<Tenant>
{
    public BelongsTo<Product> Product { get; private set; }
}
```

The trait is the counterpart of `IBelongsTo<Tenant>`. It goes on an aggregate root beside any other trait
(`IUpdatable`, `IDeletable`, `IVersioned`, …), and the table gets **no tenant column**. Rask keeps a second table beside it,
the **sharing**, with one row per tenant and shared row the tenant uses:
`product_sharings (tenant_id, product_id)`, named by the app's [table and column rule](data.md#names-rasks-own-in-postgresqls-style)
as every other table is (its entity type is `ProductSharing`, which a `TableNames` rule sees as `t.Class`). Its key is
both columns, the tenant's first, so it is the index of the tenant's uses; the product's column has an index of its own.
It has a foreign key to the product and one to the tenant's key (as [every tenant table has](#every-table-points-at-its-tenant)).
The one to the tenant never cascades; the one to the product does, so deleting the product deletes its uses
([below](#what-a-tenant-reads)). The table belongs to
the framework, so the app never maps, reads or writes it; the migration that adds the trait creates it. Its `TenantId`
holds the tenant key's value: a `Guid`, an `int`, a `long`, or the number a typed id holds. A tenant keyed by text keeps
a `Guid` there, with no foreign key to the text.

### A row is used by being named

A save that writes a tenant's row naming a shared row records that the tenant uses that row, **in the same
transaction**. The tenant's row can be an `IBelongsTo<Tenant>` aggregate, one of its children, or an
`IBelongsToTenantThrough<T>` aggregate, and the reference a `BelongsTo<Product>` or any foreign key to the product.
Nothing is recorded for a reference the save leaves as it was. The uses go in after the save's own commands and before
its commit, as one statement per sharing table: `INSERT … ON CONFLICT DO NOTHING` on SQLite and PostgreSQL,
`MERGE … WITH (HOLDLOCK)` on SQL Server. A use recorded already writes nothing. Two saves racing to record the same use
both commit. A save that rolls back takes its uses with it, and inside a retrying execution strategy a retried save
records them again. A shared row created while a tenant is in flight (an administrator
[acting in a tenant](#acting-in-a-tenant) adding a product) is that tenant's at once.

A reference to a shared row crosses no tenant boundary. So [the reference check](#a-reference-names-a-row-of-the-same-tenant),
a form's dry run and an operation's typed ids ask only that the row exists (with the soft delete still standing), never
that the tenant used it before. That is how a tenant comes to use a row at all.

### What a tenant reads

| The work | `Product.Where(…)`, `Find`, `Count`, `Choices(…)`, an `Include` or navigation to it, `db.Set<Product>()` |
|---|---|
| in a tenant: its own user, or an administrator acting in it | the rows the tenant uses |
| inside `Tenant.Across()`, or with no tenant at all | every row |
| with a [resolver](#from-the-request-a-resolver) that named no tenant | none, as for a tenant's table |

The filter is an `EXISTS` on the sharing table's key `(TenantId, ProductId)`, one index seek per row. It is the tenant
filter by name, so whatever lifts that filter lifts this one too (`Tenant.Across()`, `X.Across(reason)`), and
`IgnoreQueryFilters()` leaves it in place. Unlike a tenant's table, a shared one read with no tenant is not refused: its
rows are nobody's to keep apart. A transaction a tenant reads always finds its product, because the save that named the
product recorded the use.

**A use is never removed by itself.** A transaction deleted leaves its product used, so history stays readable.

**Deleting a shared row** — `await Product.Delete(id)` — deletes its uses with it, in the delete's own statement (the
sharing table's foreign key to the product cascades). A product an administrator just created is used at once by the
tenant they acted in, and that use alone no longer holds it. The delete is refused only while a **real row** names the
product — a tenant's transaction, another shared row — by that row's own foreign key, with the aggregate's
[`WhenReferenced("…")`](data.md#what-deleting-a-referenced-row-says) sentence; the refused delete rolls back, uses and
all, so every tenant still reads the product.

### A shared row naming a shared row

A product can name a provider that is shared too. Recording a tenant's use of the product also records its use of the
provider, in the same statement batch, and so on down the chain, up to eight references deep. So a tenant's
`Product.Include(p => p.Provider)` never loses a row to the provider's filter. The uses are written by the database
(`INSERT … SELECT DISTINCT @tenant, ProviderId FROM Product WHERE Id IN (…)`), so nothing is read back into the
process.

### Writing the shared rows

A shared row changes every tenant's row, so its writes ask the role **`admin`**, as an
`[Authorize(Roles = "admin")]` on the aggregate would ([who may write it](domain.md#who-may-write-it)) — an interface
cannot carry `[Authorize]`, so `ISharedBy<T>`'s default is Rask's own. That covers its `Create` (and a `Save()` that
inserts one), every operation, `Update`, `Delete`, a `Save()` after `Find`, and `ShareWith`/`StopSharingWith` (below).
`Authorize(product, nameof(Product.Rename))[…]` and `Current.IsAuthorized(…)` answer the same. The aggregate's own
`[Authorize]` says otherwise:

```csharp
[Authorize(Roles = Roles.Buyer)]                            // every write, sharing by hand included
public sealed class Product : Aggregate<ProductId>, ISharedBy<Tenant>
{
    [Authorize(Roles = Roles.Admin)]                        // but only an administrator adds a product
    private static Product Create(ProductName name) => …;
}
```

### Sharing by hand: `ShareWith` and `StopSharingWith`

An administrator can give a tenant a row before any of its rows names it, so the picker offers it on the first form.
The administrator can also take a row back:

```csharp
await product.ShareWith(tenant);         // writes nothing when the tenant uses it already
await product.StopSharingWith(tenant);   // refused while a row of the tenant still names the product
```

Both ask what every write of the aggregate asks: `admin`, unless the aggregate's own `[Authorize]` says otherwise — its
policy asked of the row. Anybody else is refused with a `ForbiddenException`. `StopSharingWith` asks each table of the tenant that refers to the product, through the tenant's
filter, and refuses with a `RaskValidationException` while any row still names it.

### Loading: `FindOrCreate`

A loader reads a provider's file and meets a product by its natural key, which another tenant's file may have brought
in first. [`Product.FindOrCreate`](data-writes.md) searches **every** row for a shared aggregate, not only the ones the
tenant uses (the soft delete still stands), and hands back the one it finds, or creates one:

```csharp
public static void Configure(EntityTypeBuilder<Product> b) =>
    b.HasIndex(p => new { p.Provider, p.Code }).IsUnique("A provider has one product of a code.");

var product = await Product.FindOrCreate(
    p => p.Provider == provider && p.Code == code,
    () => Product.New(provider, code, name));
```

Its create asks **no role**, because a loader runs as the tenant's own user or job; its rules, unique indexes and events
are asked as for any create. Two loaders creating the same product at once both get the one row: the unique index
refuses the second insert, and that caller is handed the row that won. A found row is not used by the tenant until a
row of the tenant names it. A created one is used at once by the tenant in flight.

### `BulkInsert` and existing rows

`BulkInsert` with `SkipChangeTracking` runs no interceptor, so the writer records the uses itself, in each batch's
transaction, for the tenant it stamps. Without `SkipChangeTracking`, the save records them.

**An aggregate turned shared.** Its sharing table starts empty, which would hide every row the tenants already name. So
the migration that creates the table also fills it, after its other operations, with one `INSERT … SELECT DISTINCT` per
table that refers to the aggregate. A tenant's root gives its own `TenantId`, and a child gives its parent's. A tenant
kept as text is left out; fill its sharing table by hand.

### Per-tenant values on a shared aggregate: `PerTenant`

One product, shared, has one name. But each tenant files it under a category of its own, and a category is the tenant's
own row. That reference is a `PerTenant`: one value **per tenant**, on a row every tenant shares.

```csharp
public sealed class Product : Aggregate<ProductId>, ISharedBy<Tenant>
{
    public ProductName Name { get; private set; }                            // shared by all tenants
    public PerTenant<ProductCategory>? Category { get; private set; }  // each tenant's own

    public void Classify(ProductCategoryId category) => Category = category;
}

public sealed class ProductCategory : Aggregate<ProductCategoryId>, IBelongsTo<Tenant>
{
    public CategoryName Name { get; private set; }
}
```

**Where it is kept.** On the product's sharing row, as a column of the category's key type:
`product_sharings (tenant_id, product_id, category_id)`. The column is nullable, has a foreign key to `ProductCategory` that
never cascades (a category a tenant still files a product under is not deleted), and an index. The product's own table
holds no category. The migration that adds the reference adds the column; for ETL and reports, read a tenant's value as
`SELECT p.*, s.category_id FROM products p JOIN product_sharings s ON s.product_id = p.id AND s.tenant_id = @tenant`.

**What each tenant reads.** Always the tenant in flight's value, and nobody else's:

| The read | In a tenant | No tenant, or `Tenant.Across()` |
|---|---|---|
| `product.Category` after `Product.Find(id)`, `Product.Update(id, …)`, an operation | the tenant's value; `null` if it set none | `null` |
| the read face: `p.CategoryId`, `p.Category` (navigation), `Product.Where(p => p.CategoryId == id)`, `OrderBy`, `GroupBy`, `Include(p => p.Category)` | the tenant's value, joined from its sharing row in SQL | `null` |
| a query of the aggregate: `db.Set<Product>().Where(p => p.Category == id)`, `p.Category != null` | compared with the tenant's value in SQL | compares with `null` |

The read face loads the tenant's sharing row with every row it reads (one `LEFT JOIN`, filtered to the tenant), so
`ProductRead.CategoryId` and `ProductRead.Category` are plain properties on a loaded row. A tenant that does not use the
product reads no product at all: the shared row's own filter keeps it out.

**How a save writes it.** The save writes the value for the tenant in flight, after the save's own commands and inside
its transaction: the sharing row is made if the tenant has none yet (as `ShareWith` makes it), then its `CategoryId` is
set. Only a value the save changed is written. A save that changes nothing but the tenant's value writes nothing on the
product's row, and still raises `ProductUpdated` with `Changed.Has(p => p.Category)` and asks the product's `Rules()`,
where `IsChanged(() => Category)` is true.

**The category must be the tenant's.** The value is asked like a tenant's own reference
([a reference names a row of the same tenant](#a-reference-names-a-row-of-the-same-tenant)): a category of another tenant's,
or none at all, refuses the save with a `RaskValidationException` under `Category`. A reference to a **shared** row (a
`PerTenant<Brand>` where `Brand : ISharedBy<Tenant>`) needs only that it exists, and makes the tenant use it, as any
reference does ([a row is used by being named](#a-row-is-used-by-being-named)).

**Writes need a tenant.** With no tenant in flight, or inside `Tenant.Across()`, there is no tenant to write the value
for, and the save is refused with an `InvalidOperationException`. To write a given tenant's value from a job or an
administrator's screen, choose the tenant:

```csharp
using (Tenant.Use(tenantId))
{
    await Product.Update(id, p => p.Classify(categoryId));
}
```

**Who may write it.** A shared row's writes ask `admin` ([writing the shared rows](#writing-the-shared-rows)), but a
tenant's own value changes nobody else's. So **a save that changes only the tenant's values is the tenant's own write**:
it asks the `[Authorize]` its step says itself (`[Authorize(Roles = Roles.Clerk)]` on `Classify`), and nothing when it
says none. A save that changes anything else of the product (its name, a child, its deletion) still asks the shared
row's rule, as before.

```csharp
[Authorize(Roles = Roles.Clerk)]                            // a clerk files products; renaming one stays admin's
public void Classify(ProductCategoryId category) => Category = category;

await Product.Classify(id, categoryId);                     // a clerk, in its tenant: writes its own category
await Product.Rename(id, name);                             // the same clerk: ForbiddenException
```

**Live pages.** A save that changes only a tenant's value tells the pages reading products, once it commits, as any save
does: the tenant's list shows the new category.

**What it does not do.**

- A product read by a query of your own on the write context (`db.Set<Product>().ToListAsync()`) is not filled: its
  `Category` reads `null`. Setting a value on it and saving writes that value, but clearing one it never read is not seen.
  Load what you change with `Product.Find`, `Product.Update` or an operation, and read lists from the read face.
- `ProductDeleted.Was` carries the product's own columns, not any tenant's values.
- The sharing table read as an entity (`db.Set<Dictionary<string, object>>("ProductSharing")`, which no app needs) reads
  only the tenant in flight's rows once the product holds a `PerTenant`: the filter that picks the tenant's values
  is on that table.

**Deleting.** Deleting the product deletes its sharing rows, and the tenants' values with them
([what a tenant reads](#what-a-tenant-reads)). Deleting a category a tenant still files a product under is refused by
the column's foreign key.

### What the build refuses

A row is one tenant's, or shared by every tenant that uses it. So `ISharedBy<T>` beside `IBelongsTo<T>` or
`IBelongsToTenantThrough<T>`, or on a child entity, is [RASK146](diagnostics.md#rask146), an error, as is any trait the
class cannot carry. A `PerTenant` on an aggregate that is not `ISharedBy<Tenant>`, or one that is not nullable, is
[RASK224](diagnostics.md#rask224), an error.

## The batteries

Rask's own tables carry a tenant without being partitioned by one. A partitioned table takes a query filter,
and each of these has a background runner that must see every tenant's rows — so the tenant is **data** on
the row, recorded when the work is created and honoured when it is used.

| Battery | What tenancy means there |
|---|---|
| [Jobs](jobs.md), [mail](mail.md), [outbox](outbox.md) | Each row records the tenant in flight when it is enqueued, and the runner re-enters it before handling, sending or publishing — so a handler that reads a tenant-scoped table works as it did on the page. A job records the user too, so `Current.UserId` answers in its handler. |
| [Cache](cache.md) | One cache, isolated by the key: with a tenant in flight the key is scoped to it, so each tenant gets its own value under the same name and cannot form another's key. With no tenant the key is untouched, which keeps anonymous requests — ASP.NET session and output caching — working. |
| [File storage](file-storage.md) | A file belongs to the tenant that saved it. Looking one up, opening it, handing out a temporary URL and deleting it are scoped to the tenant in flight, so a tenant holding another's file id still cannot reach it. The orphan sweep sees every tenant's files. |
| [Accounts](authentication.md#accounts-and-tenants) | An address is unique within a tenant, so one person can hold an account at two companies; sign-in refuses an address that two tenants hold rather than guessing. |

A row created by the host itself — a recurring job scheduled at startup — or inside `Tenant.Across()` belongs
to no tenant, which is an ordinary answer rather than an error.

## What it needs from the host

The context passes itself to the conventions, and says it can answer which tenant:

```csharp
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyRaskConventions(this);   // `this`, so the filter can read the tenant
    }
}
```

`rask new` writes that, and `RaskDbContext` implements `ITenantScoped`; a context over plain `DbContext`
declares `: DbContext, ITenantScoped` itself. The argument is not decoration: a query filter is compiled into
EF Core's **cached** model, so reading the tenant through a `static` is evaluated once and inlined into the SQL
as a literal — the first tenant to run a query would pin that value for every tenant after it. Reaching it
through the context makes EF lift it to a real parameter and re-bind it per query. The parameterless
`ApplyRaskConventions()` refuses a model with a tenant-scoped table rather than build a filter it cannot.

The auditing interceptors must be registered, as they already must be for `CreatedAt`. Without them nothing
stamps `TenantId`, every insert stores null, and the rows are invisible to every tenant — an empty result
rather than an error.

Outside a Rask app, the host also has to say who is signed in: register an `IPrincipalSource` (scoped) that
returns the session's or request's principal, and open `Db.UseScope(scope)` around each request's work so a
static read can reach it. See [Wiring, when Rask is not hosting](data.md#wiring-when-rask-is-not-hosting). The
same scope is where a [resolver](#from-the-request-a-resolver) is found and called: with no `Db.UseScope` open
there is nothing to ask, and a tenant-scoped read throws as it does in an app without one.

## What reads or writes without the filter

Worth knowing exactly, because each is a place a review should look:

| Path | What it does | Why |
|---|---|---|
| `Tenant.Across()` | reads every tenant's rows, and the rows that belong to none | the one deliberate way across; an insert inside it is refused unless the row already says its tenant |
| `IgnoreQueryFilters()` on EF Core's own `IQueryable` | lifts every filter, the tenant's included | EF Core's meaning of the call. `Invoice.IgnoreQueryFilters()` — Rask's — lifts soft delete only |
| raw SQL — `FromSql`, `ExecuteSql`, `SqlQuery` | whatever the SQL says | Rask does not rewrite SQL; a `FromSql` composed over an entity set still gets the filter |
| `BulkInsert` with `SkipChangeTracking` | stamps an unset tenant with the one in flight and refuses another tenant's row, as a save does — but asks no `Rules()` | it replaces the change tracker, and the interceptors with it; the writer stamps the tenant itself. A tenant table whose tenant is a shadow column is refused by the writer: declare `TenantId`, or use the default path |
| a row whose `TenantId` the entity set itself | is saved into that tenant — inside `Tenant.Across()`, or when it is the tenant in flight; refused otherwise | the stamp fills an unset tenant and leaves a set one alone; only the entity can set it, through its private setter |
| a context of your own that does not call `ApplyRaskConventions(this)` | no filter, no stamp | the conventions are what add them |
| a second mapping of the same table — a legacy `DbContext` beside Rask's | that context's own rules | Rask filters what goes through its contexts and nothing else |

Everything else — `Where`, `Find`, `Count`, `Update`, `Delete`, `Save`, `AsQueryable()`, a child's own read
face, an `Include`, `ExecuteUpdate`/`ExecuteDelete` over a set — goes through the filter.

## On each provider

| | SQLite | PostgreSQL | SQL Server |
|---|---|---|---|
| tenant filter | ✅ | ✅ | ✅ |
| account uniqueness per tenant | ✅ | ✅ | ✅ |

The accounts index is over a column that folds a null tenant to `Guid.Empty`, not over the nullable tenant
itself, because **NULL in a unique index is not portable**: SQLite and PostgreSQL treat two NULLs as
distinct — so any number of administrators could share one address — while SQL Server treats them as equal,
so only one could. Same schema, three behaviours, and the kind that passes every test on the default
provider. Folding the null away makes one ordinary index that behaves identically everywhere.
