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
one that [says `ITenant`](#your-tenant-row-tenantcurrent)), one of the family that
[chooses what a table carries](domain.md#choosing-what-a-table-carries):

```csharp
public sealed class Tenant : Aggregate<Guid>, ITenant { … }

public sealed class Invoice : Aggregate<Guid>, IBelongsTo<Tenant>
{
    public string Reference { get; private set; } = "";
}
```

That gives the table a `TenantId` column, a query filter no read can compose away and
[an index over `TenantId`](#every-tenant-table-is-indexed-by-its-tenant) unless one of its own starts with it; every
other index is [what you write](#an-index-is-what-you-write). A table that does not say it is shared. A child entity
takes its root's answer: Rask keeps a copy of the root's tenant on it and you write nothing — see [A child belongs to its root's tenant](#a-child-belongs-to-its-roots-tenant).

The column is the framework's, so the entity does not mention it. One that wants to read its tenant declares
the property, and Rask maps the column to it:

```csharp
public sealed class Invoice : Aggregate<Guid>, IBelongsTo<Tenant>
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
    ShopId shop = Shop.Current!.Id;                  // ShopId(42); WHERE TenantId = 42
}
```

The id travels as the value it holds, so a `ShopId` over an `int` is carried by the number rule below and a
`Guid` one as itself. A typed user reads the same way: `User.Current?.Id` is a `UserId?`, `Current.UseUser(userId)`
takes one. A child says nothing either: it is [read through its root](#a-child-belongs-to-its-roots-tenant), and the
copy of the tenant Rask keeps on it is the root's number, in the root's column type.

Inside the framework the tenant is still a `Guid` — a job's row, a cache key — while `Tenant.Current?.Id` is your
number again ([your tenant row](#your-tenant-row-tenantcurrent)); a number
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

**Only the aggregate root says the tenant.** Every entity under it — a child in the root's collection, a
grandchild in the child's — is part of that aggregate and belongs to the root's tenant, and you write nothing for
it: no `TenantId`, no trait, no configuration, no filter. Its own read face (`Chip.Where(…)`) is filtered **through
the root**, along the path the aggregate's own collections already make — an `EXISTS` on the parent's key and
tenant, one per level for a grandchild. Rask also keeps the root's tenant on every child row, in a `TenantId`
column of its own ([below](#the-childs-copy-of-the-tenant)), which a later release reads instead of the parents.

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
- "Through the root" means the parents' own filters: a child whose parent is archived is not read on its own
  either, unless the query asks for archived rows. A row whose parent keys are all NULL belongs to nobody, and only `Tenant.Across()` reads it.
- A child is written only under a parent of the tenant in flight. A parent the context holds answers from its
  own tenant; one it does not hold is looked up through the tenant filter, once per save. A child added to, moved
  to, changed or deleted under another tenant's parent is refused with an `InvalidOperationException`.
- A value object saying `Unique` (no tenant) on the child — like [any index](#an-index-is-what-you-write) without
  `TenantId` — holds across every tenant, and its rule is asked about every tenant's rows. Name the parent in the
  type (`record Code(string Value) : Text(Value), Unique<Driver>;`) when unique within the parent is the rule you mean.
- The path is read from the model. A tenant-scoped child that a context maps with no relationship up to its
  aggregate is refused when the model is built, naming the entity — never read unfiltered.

### The child's copy of the tenant

Every child keeps its root's tenant in a `TenantId` column of its own, so reading a child alone can ask one column
instead of an `EXISTS` per level — the work a child table of hundreds of thousands of rows pays on every read. You
write nothing for it:

- **The column is Rask's.** A child that declares no `TenantId` gets a shadow one, mapped as its root's is mapped:
  the same type (`Guid?`, `int?`, `long?` or the tenant's typed id), the same conversion, length and store type, and
  the root's column name when the root names its own (`HasColumnName("tenantId")`). A child that declares one
  (`public Guid? TenantId { get; private set; }`, internal too) keeps its own mapping.
- **Stamped on every write.** A child added to its aggregate, or moved to another parent of it, takes the **root's**
  tenant — inside `Tenant.Across()` as well. A row with none (one an older release wrote) is stamped the next time
  its aggregate saves it. A child whose tenant would differ from its root's is refused at the save, so moving one to
  another tenant's parent inside `Tenant.Across()` is refused too. A child is written only through its aggregate,
  and the set-based writes (`UpdateWhere`, `DeleteWhere`, `BulkInsert`) take aggregates only, so no write leaves one
  out.
- **The migration fills it.** The first migration after an app moves to this Rask (`rask db add`) adds the column to
  each child table, nullable, and fills it from the parent's — a parent's table before its children's, a row with
  no parent left NULL. It is not exclusive: the release still running beside it during a deploy goes on inserting
  its children (with no tenant), and reads through the parents as before.
- **Still read through the root — for now.** The filter stays the `EXISTS` up the parents in this release, so a row
  the release before wrote during the deploy is read all the same. The next step makes the column required (the
  migration fills what is left first), puts it in each of the child's indexes, and filters by it alone:
  `d.TenantId = @tenant`.

**A member's name never turns tenant filtering on** — public or internal, declared or shadow, a `TenantId` on a
child is the root's copy; only `IBelongsTo<Tenant>` on the aggregate root partitions.

### A tenant key is said with `IBelongsTo`

Because a name never partitions, an aggregate root that keeps a tenant key without saying whose it is would be one
table for everybody while its rows claim to be one tenant's. The build refuses that shape:
[RASK375](diagnostics.md#rask375), an error, on an aggregate root — the app's user included — that says no
`IBelongsTo<…>` and declares a `TenantId`, or names the tenant aggregate by a `BelongsTo<Tenant>`, its typed id or a
`{Tenant}Id`. The quick-fix adds `IBelongsTo<Tenant>`.

```csharp
// Before: the users signed in to their tenant, and every tenant's page read every other tenant's accounts.
public sealed partial class User : Aggregate<string>, IUser
{
    public Guid? TenantId { get; private set; }                       // ⛔ RASK375
}

// After: the accounts are filtered by the tenant in flight, on the write side and the read face.
public sealed class Partner : Aggregate<Guid>, ITenant;
public sealed partial class User : Aggregate<string>, IUser, IBelongsTo<Partner>
{
    public Guid? TenantId { get; private set; }
}
```

Rask.Auth holds the account to it at run time as well, so a suppressed diagnostic cannot reopen it: an account type that
declares `TenantId` without `IBelongsTo<Tenant>` stops the model from being built, and an account type that says no
`IBelongsTo<Tenant>` never carries a tenant claim and never joins the tenant an administrator acts in — whatever its
column holds. Rask's own tables (`IInfrastructure`: jobs, mail, the outbox, stored files) keep a tenant as data and are
not asked.

### An aggregate that names a tenant's row belongs to the tenant

An aggregate that is not held in a collection but points at a tenant's row — a distribution of a supply, a pairing
of a fueling — is that tenant's too, and says so like any other: `IBelongsTo<Tenant>`, with a `TenantId` of its own.

```csharp
public sealed class Distribution : Aggregate<DistributionId>, IBelongsTo<Tenant>
{
    public BelongsTo<Supply> Supply { get; private set; }
}
```

An aggregate that names a tenant-owned aggregate — by its typed id or a `BelongsTo<T>` — and does not say
`IBelongsTo<Tenant>` itself is [RASK238](diagnostics.md#rask238), an error: unmarked, it would be shared by every
tenant while pointing at one tenant's row. The save checks the reference as [any other](#a-reference-names-a-row-of-the-same-tenant).

### One read across tenants: `X.Across(reason)`

A rule sometimes has to see every tenant's rows — a sign-in name unique across all of them, a chip lent to another
partner. Say so on the one query, with the reason:

```csharp
if (await User.Across("a user name is unique across every partner").Any(u => u.Username == Username && u.Id != Id))
    yield return Problem.At(Username, Texts.UsernameTaken);
```

It lifts the tenant filter — and only that one — from every table the query reads: a child read through its
parent is read across too, while an archived row stays hidden. The reason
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
row](#your-tenant-row-tenantcurrent), `Tenant.Current`. See [`Current`](data.md#the-current-user--current) for the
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

On an account the trait types the column and makes it a foreign key to the tenant. It is required for an account
that keeps a tenant at all: one that declares `TenantId` without it is [RASK375](#a-tenant-key-is-said-with-ibelongsto),
and refused when the model is built. The account is never stamped from
the tenant in flight — an administrator's row has none — but it is filtered by it like any table of the tenant, on the
write side and the read face alike: `User.Where(…)` inside a partner reads that partner's users, `User.Find(id)`,
`User.FindOrDefault(id)` and an edit form find another partner's user no more than any other row of theirs (`NotFound`,
null), `Tenant.Across()` reads everyone, and `Tenant.None()` the users of no tenant (no refusal), with
`UserRead.TenantId` when `User` declares it. The [read guard](#fails-closed) watches the accounts table too. An account
an administrator creates with `User.Create` joins the tenant they act in.

Sign-in finds an account before it knows its tenant, so Rask.Auth — and only Rask.Auth, never generated code — reads
accounts across tenants through an explicit `Tenant.Across()`, for exactly these reasons: sign-in by name or passkey, a
session resumed by its id, a reset or confirmation link (its mailed token proves the holder), a reset asked for by
address, and the signed-in user's own account (an administrator of no tenant acting in one, or the user a job recorded).
Renaming, setting a password and removing an account read through the filter.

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
one its user has *now*, as it would be if each update were a request. `Tenant.Current`, every filter and every stamp
then use the answer.

| | With a resolver registered |
|---|---|
| `Tenant.Use(id)` / `Tenant.Across()` | still win. A background job goes on running in the tenant its row recorded, and there the resolver is not even asked |
| a signed-in user with no tenant claim | works in the resolved tenant — an administrator on a customer's host, or anybody in an app that signs people in itself |
| a signed-in user whose claim names **another** tenant | refused: reading the tenant throws `Forbidden` |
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
  not tenant-scoped (the table of tenants itself); a resolver that reads `Tenant.Current` is told so.

What a session's [queries](query.md) read for the tenant before is dropped when the answer changes, and read
again for the new one.

`AddRaskTenant` is called once; a second registration is refused at startup.

#### When the resolver names no tenant

```csharp
await Invoice.Count();                    // 0
await Invoice.FindOrDefault(id);          // null
await Invoice.For("A-1").Save();          // MissingTenantException
```

A request on a host no customer owns is an ordinary thing in an app that resolves its tenant from the request,
so it is not an error to read there: a tenant-scoped table is **empty**. It is never every tenant's rows, and
never the rows that belong to no tenant either. Every write to one — create, update, delete — is refused with
a `MissingTenantException` (an `InvalidOperationException`), because a row saved for nobody is a row nobody
can read. This is the one place the rule [below](#a-read-with-no-tenant-throws) gives way, and only for an app
that registered a resolver.

## Your tenant row: `Tenant.Current`

Say which of your aggregates is the tenant, once, and `Tenant.Current` is that tenant's own row — as Rails'
`Current.tenant` and Laravel's `tenant()` are:

```csharp
public sealed partial class Tenant : Aggregate<int>, ITenant
{
    public static Task<Tenant> Create(CreateRequest r) => Create<Tenant>(r);
    public new void Delete() => base.Delete();

    public string Name { get; private set; } = "";
    public string Currency { get; private set; } = "HUF";

    public void Rename(string name) => Name = name;
}
```

```csharp
var currency = Tenant.Current!.Currency;                 // TenantRead — the tenant's read face
if (Tenant.Current is { } tenant) title = tenant.Name;   // null when the work belongs to no tenant
```

| Member | What it answers |
|---|---|
| `Tenant.Current` | the tenant's read face (`TenantRead?`), or `null` with no tenant, inside `Tenant.Across()` or `Tenant.None()` |
| `Tenant.Current?.Id` | your key, in its own type — `int` here; a `Guid`, a `long` or a `string` elsewhere |

`Tenant.Current?.Id` is what to read instead of the tenant claim by hand:

```csharp
// before
var tenant = int.Parse(Current.Claim(Tenant.ClaimType)!);

// after
var tenant = Tenant.Current!.Id;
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
each request, live event, job, mail and outbox message starts, so `Tenant.Current` in a render, a handler or a
factory is a lookup. Read inside your own `Tenant.Use(id)` before anything has, it is read there and then — one
synchronous query, counted on the `rask.data.current_row.queries` metric (meter `Rask.Data`) — and held after.

**It is always the tenant in flight.** The row is looked up by the tenant the work is for *now*, so a nested
`Tenant.Use(other)` reads `other`'s row and the outer one comes back when the scope ends. A tenant whose row is gone
— deleted, or never written — throws a `MissingTenantException` rather than reading as no tenant, and nothing is
held for it.

**It is read-only.** It is the read face, with nothing to save. To change the tenant, load the aggregate:

```csharp
var tenant = await Tenant.Find(Tenant.Current!.Id);
tenant!.Rename(name);
await tenant.Save();
```

The save drops what every process-local copy held, so the next `Tenant.Current` reads the new row. Another server
sees it within 60 seconds, which is how long a held row is trusted.

The tenant used to be read as its `Guid`. The framework keeps that internally — a job's row, a cache key, a
stored file still record it — and your code reads the row's `Id` instead.

### An archived tenant

A tenant that declares an `ArchivedAt` can be [archived](domain.md#archiving-archivedat) — closed, not
deleted:

```csharp
public sealed class Tenant : Aggregate<int>, ITenant
{
    public Moment? ArchivedAt { get; }
    public new void Archive() => base.Archive();
    public new void Restore() => base.Restore();
    /* … */
}

await Tenant.Archive(id, version);    // an administrator only
await Tenant.Restore(id, version);
```

While it is archived:

- **Its users cannot sign in** (`AuthError.AccountArchived`, "A fiók archiválva."), and a session of theirs that is live is
  signed out at its next request.
- **Every write in it is refused with `Archived`** — a page's operation, a loader, a job, an outbox handler, a data
  step. Rask's tenant guard asks it of every write, so nothing is copied onto the rows: each keeps its own
  `ArchivedAt`, and restoring the tenant brings back exactly what was there.
- **An administrator can still enter it**, read-only: [`Ui.Main`](ui-kit.md) shows the banner "Archivált fiók — csak
  olvasható" over every page.
- **A job every tenant gets passes it by**: [`[EachTenant]`](#work-for-every-tenant-eachtenant) hands out no run to
  it until it is restored.
- **Shared rows are unaffected**: an aggregate with no `IBelongsTo<Tenant>` is no tenant's to close, and a prune
  (housekeeping) still runs.

### Every table points at its tenant

A tenant that still has rows should not be deletable, and only the database can refuse that for every table at
once. There is nothing to say: a table that says `IBelongsTo<Partner>`, where `Partner` is the aggregate that says
`ITenant`, refers to the partner's key. A refused delete says Rask's own sentence — the two types' names ("The partner cannot be deleted: a driver refers to it. Delete or change that driver first."), read off the foreign key that refused. There is nothing to write.

Every such table that keeps a `TenantId` column gets a foreign key to the tenant's key — `NO ACTION` on
delete, named by your [`ConstraintNames`](data.md#app-wide-model-rules-one-iraskmodel) rule
(`ConstraintKind.ForeignKey`, so `{Table}_{column}_fkey` gives `Driver_tenantId_fkey`) or else
`FK_{table}_{tenant}_{column}`. The migrations make it on SQL Server and PostgreSQL, and a database made from the
model makes it on all three — so `TestDatabase.Start<T>()`'s SQLite refuses `Partner.Delete` just as production
does, and the refusal is that same sentence. A row written for a tenant that is not there is refused too,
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
the tenant for its scope — the signed-in user's and the resolver's too — for work that belongs to no tenant: a row of
no tenant, a test, or code that has to find a user before it can know their tenant. Inside it `Tenant.Current` is
`null` and a tenant-scoped read throws.

### A row of no tenant: `Tenant.None()`

A tenant-scoped row inserted inside `Tenant.None()` keeps no tenant: its `TenantId` stays `NULL`. That is how an
administrator is made when a users table the app keeps itself belongs to the tenant, with a nullable `TenantId`:

```csharp
public sealed class User : Aggregate<string>, IBelongsTo<Tenant>
{
    public Guid? TenantId { get; private set; }   // null for an administrator
    …
}

using (Tenant.None())
{
    await User.Create(new() { Name = "admin", Password = password });   // TenantId = null; the factory's [Authorize] and the rules still apply
}
```

Every tenant's read leaves the row out — the filter asks `TenantId = @tenant` — and `Tenant.Across()` reads it.
A read inside `Tenant.None()` still throws: the scope says the work is for no tenant, not for every one.

A table whose `TenantId` is required — `IsRequired()` in its `Configure`, or a `TenantId` held without `?` — cannot hold such a row, so the
insert is refused with an `InvalidOperationException` that says so; where the build sees the write inside the
`using` it is [RASK267](diagnostics.md#rask267). `Tenant.Across()` keeps refusing an insert with no `TenantId`: "across"
names no tenant, and its refusal points at `Tenant.None()` for a row that belongs to none.

Rask.Auth's own accounts (`User : IUser`) are never stamped, so an account an administrator creates inside
`Tenant.None()` — `Accounts.Create(name, password)` — has no tenant either and signs in with no tenant claim.

## Administrators

An administrator belongs to no tenant, so they carry no tenant claim, and a tenant-scoped read throws until
they say which tenant they are acting in. That is intended: an admin should choose a tenant, not silently read
across all of them.

### Acting in a tenant

With [Rask.Auth](authentication.md#accounts-and-tenants), an administrator chooses once and every page works in it:

```csharp
Ui.Button.OnClick(() => User.ActInTenant(partner.Id, returnUrl: "/orders"))["Work in this partner"]   // Guid or a number
Ui.Button.OnClick(() => User.LeaveTenant(returnUrl: "/tenants"))["Back to all partners"]
```

The choice is kept on the **sign-in** — the `Session` row the cookie names (`Session.ActingInTenant`) — and comes
back as the `rask:tenant` claim each time the principal is rebuilt from it, so `Tenant.Current` answers it with
nothing else to configure:

| | The chosen tenant |
|---|---|
| the next request, the page's first `GET` | is `Tenant.Current` — the cookie resumes the session, and the session names it |
| a reconnect of the same sign-in | still is: it resumes the same session |
| the user's other open live pages | work in it from their **next event**, and render again for it (below) |
| another device, a new sign-in | chooses for itself: the choice belongs to one session |
| signing out | ends the session, and the choice with it |

Who may choose is the role `AuthOptions.ActInTenantRole` — `Role.Admin` by default, `null` turns choosing off — and
only a user who **belongs to no tenant**: somebody signed in to one customer is refused rather than let into
another. Both are read from the user's row at every request, so taking the role away takes the chosen tenant
with it. On the Server host the click stores the choice and loads `returnUrl` as a fresh page; in WebAssembly
and from any other client it is `POST /api/auth/tenant` with `{ "tenant": "…" }` (`null` leaves), which
needs the `X-Rask-Auth` header and is refused (`403`) when the browser says another site sent it
(`Sec-Fetch-Site` other than `same-origin`).

**Only a tenant the app has.** With a tenant aggregate (the one that says `ITenant`), a choice of an id it has no row
for — deleted, or never written — is refused with `AuthError.NotAllowed` ("No tenant has that id."), `400` from the
endpoint, and the sign-in keeps acting where it was. The row is read the way `Tenant.Current` reads it, and only for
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

### Pages that need a tenant: `RequireTenant`

An administrator who has not chosen a partner has nothing to see on a partner's page. Say it once, and name the page a
tenant is chosen at:

```csharp
builder.Services.RequireTenant(chooseAt: Routes.TenantsPage());
```

```csharp
// Before: every page asked, the layout redirected, and the menu kept its own list of pages that need a partner.
protected override Component? Render() => Tenant.Current is null
    ? Ui.Callout.Heading(Layout.NoTenant)
    : Ui.Table…;
new MenuLink("Beszállítók", …, Routes.SuppliersPage(), NeedsTenant: false);

// After: the page draws its tenant's rows; one that opens with none says so.
protected override Component? Render() => Ui.Table…;

[WithoutTenant]
[Route("/suppliers")]
public sealed partial class SuppliersPage : Component { … }
```

- **Asked where `[Authorize]` is**, once the page admits its reader: a signed-in reader with no tenant in flight is sent to
  the chooser — a `302` on the first request, a navigation that replaces the address in an open session — before the page
  is built. The chooser itself, and every page under a `[WithoutTenant]` page or layout, opens with none.
- **A reader not signed in is not asked**: the sign-in page opens, and a page's own `[Authorize]` challenges as before.
  A user of a tenant always has one, so in practice the guard is the administrator's.
- **The links follow the same rule**: a `Ui.SidebarItem`, `Ui.NavlistItem`, `Ui.NavbarItem`, `Ui.NavmenuItem` or
  `Ui.MenuItem` whose `Href` is a page that would send its reader to the chooser is not drawn while no tenant is in
  flight, and appears once one is chosen. A `Ui.SidebarGroup` or `Ui.NavlistGroup` whose every item is left out is left
  out too, heading and all.
- **A built-in administration tenant counts as none.** An app whose administrator works inside a tenant of their own
  until they choose a partner names it, by its key as the app keeps it:
  `builder.Services.RequireTenant(chooseAt: Routes.TenantsPage(), administration: 1);` — there the pages send them to the
  chooser and their links are not drawn, exactly as with no tenant at all.

Rails: a `before_action` that redirects without `ActsAsTenant.current_tenant` · Laravel: the tenancy route middleware.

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
Rask's `IClaimsTransformation` reads it back as the `rask:tenant` claim (`Tenant.ClaimType`), so `Tenant.Current`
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
user who holds `o.Role` (`Role.Admin`; read with `IsInRole`) and does not `o.BelongsToTenant` (nobody, by default —
answer from the account, not the tenant chosen now). The id is a `Guid` or a number; `find` turns it into your
tenant, and `onChosen` runs only for an allowed choice. Leaving posts `null` and hands `onChosen` a `null` tenant.

A live page chooses as with Rask.Auth, on `Auth` where an app with accounts calls `User` — `Auth.ActInTenant(partner.Id, returnUrl: "/orders")`,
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
    TenantId = Tenant.Current?.Id;
    using (Tenant.Across())
    {
        await this.Save();
    }
}

// After: the tenant in flight is the partner's, and the author — of no tenant — is a reference any tenant may make.
await note.Save();
```

## Fails closed

The filter is the first line. Behind it, every Rask context carries a read guard (`TenantReadGuard`). If the filter
ever fails to hold, the read **throws** instead of showing a row of another tenant. A bug of that class becomes a
loud failure, never a leak.

```csharp
await Invoice.All;   // TenantLeakBlocked, when a row of another tenant reached the read
```

It checks each read twice, both cheaply:

- **The query, before it runs.** A LINQ query that reads a tenant table must name the tenant in flight in its SQL,
  either as the parameter the filter bound or as a literal a provider inlined. A query bound to another tenant, or to
  none, is stopped before it reaches the database. This check covers projections too
  (`Select(i => new { i.Total })`), which materialize no entity and so have no `TenantId` to compare.
- **Each row, as it is materialized.** A row of a tenant-filtered table (tracked or untracked, the entity a projection
  carries, an `Include`d child) must carry the tenant in flight in its `TenantId`. This costs one comparison per row
  and no allocation. The tenant is read once per command, not per row.

The guard watches the app's user of a tenant (`User : IUser, IBelongsTo<Tenant>`) as it watches a table of the tenant:
by what it is, not only by the filter it carries. An account row of another tenant read outside `Tenant.Across()` throws;
an administrator's row, of no tenant, is nobody's to keep apart.

`TenantLeakBlocked` carries the `Table`, the `Expected` tenant and the `Found` one. It is logged at `Critical` under
`Rask.Data.TenantReadGuard` with the table, both tenant ids and the call site, and never a value of the row. It is a
bug to report, never one to catch.

The guard stands aside where crossing is deliberate:

- inside `Tenant.Across()` and `Tenant.None()`;
- in `Invoice.Across("why")`;
- in a query that says `IgnoreQueryFilters()` (a test's, or a framework check's), which is tagged
  `-- rask:tenant-unfiltered` as it is compiled, so the guard skips exactly that query.

`IgnoreQueryFilters([…])` of another named filter alone (one the app declares) is still guarded.

**What it cannot see.** The guard compares with the tenant in flight. A tenant in flight that is itself wrong, such as
a job's `Tenant.Use(other)` carried into a user's page, passes it. That is the second defence: every live session's
render, event and query fetch runs as the session (its own principal and the scope it began in), whatever flow asked
for it, and **RASK374** refuses a scope that can outlive its work. Two more gaps are known. A tenant kept as a *number*
is matched against every number the command carries, so a query that lost its filter can still pass when another
parameter holds the same number. A raw `ExecuteSql` or `SqlQuery` of scalars is your own SQL and is not checked.

**Before you upgrade.** A child stamped with a tenant other than its root's (a row an older bug wrote) used to be read
through its root. It now throws as it is read. Find such rows first:

```sql
SELECT c.id FROM invoice_lines c JOIN invoices p ON p.id = c.invoice_id WHERE c.tenant_id <> p.tenant_id;
```

## A scope ends with its work (RASK374)

A tenant scope rides the flow, so everything started inside it inherits it. Open it as the resource of a `using`, a
block or a declaration, and await what you start inside it:

```csharp
using (Tenant.Across()) { await Report.Build(); }        // ✓
using var scope = Tenant.Use(partner);                   // ✓
var scope = Tenant.Across();                             // ⛔ RASK374: stored
public IDisposable In() => Tenant.Use(id);               // ⛔ RASK374: returned
using (Tenant.Across()) { _ = Mail.SendAll(); }          // ⛔ RASK374: started and not awaited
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

## `IgnoreQueryFilters()` is test-only

An app's read has no `IgnoreQueryFilters()`: crossing tenants is `Tenant.Across()` or `Invoice.Across("why")`, said
where a reviewer reads it, and archived rows come back with `Invoice.Where(…).WithArchived()`. A test — a project that
references `Rask.Testing.Data` — has `Invoice.IgnoreQueryFilters()` and `Invoice.Where(…).IgnoreQueryFilters()`, which
lift every filter (the tenant's, the app's own) and bring the archived rows in, to assert on what the table holds
([testing](testing.md)). This uses EF Core 10's named query filters.

## Every tenant table is indexed by its tenant

Every read of a tenant-scoped table asks for the tenant in flight, so an aggregate that says `IBelongsTo<Tenant>`
gets an index over `TenantId` with no line of yours — unless one of its indexes or keys already **starts** with
`TenantId`: one you declared (`HasIndex(x => new { x.TenantId, x.Name })`, an `[Index]`), a
[`Unique<Tenant>`](data.md#unique-values) value, a composite key, or one of Rask's own. Then it gets
nothing more, and an app that has such an index owes no migration for it. A **filtered** index (`HasFilter(…)`) does not count: it serves a part of the rows only, so the table still gets the full one. The index is named by your
[`ConstraintNames`](data.md#names-rasks-own-in-postgresqls-style) rule like one you wrote (`ix_supplies_tenant_id` by
Rask's), and a migration that adds it to a table the database has adds it only if the database lacks it
([keys and indexes the database has already](data.md#keys-and-indexes-the-database-has-already)).

```csharp
// Before — every tenant aggregate's Configure said it by hand:
public static void Configure(EntityTypeBuilder<Vehicle> builder)
{
    builder.HasIndex(vehicle => vehicle.TenantId);
    builder.HasIndex(vehicle => new { vehicle.Brand, vehicle.Model });
}

// After — the line goes; the model, the index and its name are the same:
public static void Configure(EntityTypeBuilder<Vehicle> builder) =>
    builder.HasIndex(vehicle => new { vehicle.Brand, vehicle.Model });
```

A `HasIndex(x => x.TenantId)` left alone on its line is [RASK192](diagnostics.md#rask192) — a suggestion, faded
as unneeded, whose quick-fix deletes it. It is not reported where another index of the same `Configure` starts with
`TenantId`: Rask counts that one and adds nothing, so the line is the only index over the tenant alone. Only the
root of an aggregate is indexed — a child is [read through its root](#a-child-belongs-to-its-roots-tenant).

## An index is what you write

Rask adds nothing to an index you write, and no index beyond the [tenant's own](#every-tenant-table-is-indexed-by-its-tenant).
A value that is unique is not an index you write: its type says it ([`Unique<…>`](data.md#unique-values) on the
value object, for every property that holds it), and the tenant is a type argument —
`Tenant`, the type the aggregate's `IBelongsTo<Tenant>` names. A value that is unique
**within a tenant** names it; a value that is unique **across every tenant** — a sign-in name, an external reference —
leaves it out. Neither needs a reason string or raises a warning, because the type states what it means:

```csharp
public sealed class User : Aggregate<UserId>, IBelongsTo<Tenant>
{
    public UserName UserName { get; private set; }     // every tenant's rows: a sign-in name
    public BadgeNumber Badge { get; private set; }     // one tenant's rows
}

public sealed partial record UserName(string Value) : Text(Value, MaxLength: 60), Unique;
public sealed partial record BadgeNumber(string Value) : Text(Value, MaxLength: 20), Unique<Tenant>;
public sealed partial record Plate(string Value) : Text(Value, MaxLength: 20), Unique<Tenant>;
```

`Unique<Tenant>` on `BadgeNumber` is one index over `(Badge, TenantId)`; `Unique` on `UserName` is one over `UserName` alone,
so one partner's `"kovacs"` refuses another's — and the refusal never tells the second partner whose it is. Because
the crossing is in the type, a reviewer reads it where the property is declared.

A unique index or a `HasAlternateKey` written through the builder on an aggregate that says `IBelongsTo<Tenant>` and
leaves `TenantId` out holds across all tenants too. A unique index through the builder is
[RASK325](diagnostics.md#rask325): say `Unique<Tenant>` on the value object.

A range says its tenant the same way, as a type argument of `Exclusive`: `Exclusive<Room, Tenant>` holds per tenant,
and on a child the tenant is [the copy of the root's tenant](#the-childs-copy-of-the-tenant) every child row keeps
(`record ChipPeriod(DateTime From, DateTime? To) : Range(From, To), Exclusive<ChipCode, Tenant>`,
[data.md](data.md#non-overlapping-ranges)). With no tenant argument the range holds across tenants, on purpose — nothing
is warned, because the type says it where it is declared.

Put `TenantId` first in an index of your own that holds per tenant: the filtered query reads it from the front. A declared
`TenantId` is what `new { u.TenantId, u.Badge }` needs; for a shadow one, name it as a string —
`builder.HasIndex(Columns.TenantId, "Badge")`. An index is kept exactly as written, wherever it was declared —
`Configure`, an `[Index]` attribute, a context of your own — with its `HasDatabaseName("…")` and its filter, so a
violation is recognised by the name the database reports.

A unique value's rule is asked the same way — by [a form over the aggregate's entry](domain.md#what-a-form-over-an-entry-asks-by-itself),
through its dry run ([what a form asks](data.md#the-database-decides-a-save-asks-nothing-first)) — over exactly the index's columns:
a `Unique<Tenant>` value about the row's tenant, a `Unique` one about every tenant's rows, so a name another
tenant holds is refused at the field, and by the index at the save, with the strings catalog's sentence, and never tells the caller whose
it is. Only the tenant filter is lifted for that question; an archived row counts the way it does for any
other rule.

## Writes stamp it, and it never moves

A create records the tenant in flight — the signed-in user's, with no `Tenant.Use` needed. An update that
would move a row to another tenant is refused: copy the row into the other tenant instead. **A row belongs to
the tenant it was loaded in**: saving or deleting one while another tenant is in flight — or none — is refused
with an `InvalidOperationException`, and so is adding a row that already names another tenant, or a child to an
aggregate loaded in another — or [under another tenant's parent](#a-child-belongs-to-its-roots-tenant), for a child
read through its parent; `Tenant.Across()` is how to do any of them on purpose. The column is never
a parameter of a generated `Create` or `Update`, nor a field of a form over one, declared or not, so a post cannot set it. Inserting a tenant-scoped row inside `Tenant.Across()`
is refused too, unless the row's `TenantId` is already set, because "across" names no tenant to stamp; inside
`Tenant.None()` it [belongs to no tenant](#a-row-of-no-tenant-tenantnone).

## A reference names a row of the same tenant

The database's foreign key says only that the row exists — in **any** tenant. So a save checks it too: every
reference a tenant's row **sets** to another tenant-scoped table — an aggregate that belongs to the tenant or a child —
must name a row the tenant in flight reads. One of another tenant's, or none at all, refuses the save with a
`UnprocessableContent` **under the reference's field** (`CompanyId`, or `Axles[1].DepotId` for a child's), so a
form shows it where the reader picked it and the method needs no guard of its own:

```csharp
public static void Configure(EntityTypeBuilder<Vehicle> b) =>
    b.HasOne<Company>().WithMany().HasForeignKey(v => v.CompanyId).OnDelete(DeleteBehavior.Restrict);

// Before: every method that sets the id asked first.
public async Task Change(int? companyId, …)
{
    if (companyId is { } company && await Company.Choice(company) is null) throw new NoSuchCompany();
    CompanyId = companyId;
}

// After: the save asks — for every reference it sets, at once.
public void Change(int? companyId, …) => CompanyId = companyId;
```

- **The sentence** is Rask's own "No such company.", named after
  the referenced aggregate ([what a missing reference says](data.md#what-a-missing-reference-says)). A row of another
  tenant's and no row at all are told the same — here and by the foreign key of a reference to a table no tenant
  partitions — so the answer never says that somebody else has it.
- **Only what the save sets is asked**: every reference of an added row, a changed row's only when its value
  changed, never a NULL. A row added in the same save — the company and the vehicle saved together — is the
  tenant's by construction and asks nothing. A row written inside `Tenant.Across()` keeps a reference across
  tenants, and saving it again with that reference untouched is not refused.
- **One query per referenced table per save**, whatever the number of rows: `WHERE Id IN (…)` over every key the
  save sets to that table, through its own filters — the tenant's, a child's through its parent, an archived
  row (not there to pick). A key of several columns is asked row by row.
- The references are the model's: a relationship its `Configure` maps, or one EF Core finds. An id with no
  relationship behind it is a plain column, and only the read face infers a join from it.
- **The app's user of a tenant is asked like a table of the tenant.** A note's author, an order's clerk — a reference
  to `User : IUser, IBelongsTo<Tenant>` — must name one of the tenant's users (or an administrator of none, below);
  another tenant's user is refused under the field. The account itself is asked the same about the references it sets.
- **Every write asks it, not only `Save()`**: a step, the generated `Create`/`Update`, a form's write, `ForEach` — each
  is a save. `X.UpdateWhere` passes no save, so it asks the same of what it wrote: when its setters write a reference's
  column, the rows it changed are read back inside its transaction and refused under the same field with the same
  sentence, the statement rolled back with them (`s.SetProperty(t => t.CompanyId, otherTenantsCompany)` writes
  nothing). A setter that leaves the references alone asks nothing.
- **A row of no tenant may be named from any tenant.** A tenant-scoped row whose `TenantId` is NULL — an
  administrator's account, seeded with none — belongs to no customer, so a reference to it crosses no boundary:
  a note an administrator writes in a partner's tenant names its author and saves
  ([Writing in a partner's tenant](#writing-in-a-partners-tenant)). It is asked only for a key the tenant's own read
  missed, with archived rows still hidden.
- `Tenant.Across()` is the deliberate way round. A raw `ExecuteUpdate` and `BulkInsert` with `SkipChangeTracking` do
  not pass through the save, so they are not checked.

## Rows every tenant shares

A row is one tenant's or everybody's — there is no third state. The products a fuel card can buy, the providers that
sell them, the countries a toll is paid in: a table whose aggregate says no `IBelongsTo<Tenant>` is one table, read by
every tenant, with no tenant column and no filter. A tenant's row may name a shared one freely; a reference the other
way — a shared aggregate naming a tenant's row — would hand one tenant's row to everybody, and is
[RASK238](diagnostics.md#rask238).

### What the build refuses

`IBelongsTo<T>` on a child entity is [RASK146](diagnostics.md#rask146), an error — a child belongs to its root's
tenant — as is any trait the class cannot carry. An aggregate that names a tenant-owned aggregate without saying
`IBelongsTo<Tenant>` itself is [RASK238](diagnostics.md#rask238); one that keeps a tenant key — a `TenantId`, a
reference to the tenant aggregate — without it is [RASK375](diagnostics.md#rask375).

## The batteries

Rask's own tables carry a tenant without being partitioned by one. A partitioned table takes a query filter,
and each of these has a background runner that must see every tenant's rows — so the tenant is **data** on
the row, recorded when the work is created and honoured when it is used.

| Battery | What tenancy means there |
|---|---|
| [Jobs](jobs.md), [mail](mail.md), [outbox](outbox.md) | Each row records the tenant in flight when it is enqueued — for an event, the tenant of the row that raised it — and the runner re-enters it before handling, sending or publishing — so a handler that reads a tenant-scoped table works as it did on the page. A job records the user too, so `User.Current` answers in its handler. |
| [Cache](cache.md) | One cache, isolated by the key: with a tenant in flight the key is scoped to it, so each tenant gets its own value under the same name and cannot form another's key. With no tenant the key is untouched, which keeps anonymous requests — ASP.NET session and output caching — working. |
| [File storage](file-storage.md) | A file belongs to the tenant that saved it. Looking one up, opening it, handing out a temporary URL and deleting it are scoped to the tenant in flight, so a tenant holding another's file id still cannot reach it. The orphan sweep sees every tenant's files. |
| [Accounts](authentication.md#accounts-and-tenants) | An address is unique within a tenant, so one person can hold an account at two companies; sign-in refuses an address that two tenants hold rather than guessing. |

A row created by the host itself — a recurring job scheduled at startup — or inside `Tenant.Across()` belongs
to no tenant, which is an ordinary answer rather than an error.

## Background work runs in its tenant

Nothing in a handler says which tenant it works in: Rask carries the tenant from where the work began to where it
runs, as Rails' `acts_as_tenant` + its Sidekiq middleware and Laravel's `QueueTenancyBootstrapper` do.

### An event is handled in the tenant it was raised in

A domain event's handlers — `[Immediate]` in memory after the commit, durable from the [outbox](outbox.md), a
[`[Job(…)]`](jobs.md#an-event-handler-as-a-job) as a job — run in the tenant of the **row that raised it**, read off
the row as the save commits. Under `Tenant.Across()` (an administrator fixing a partner's row) that is still the
partner's tenant; an event raised by a row of a table that is not partitioned runs in the tenant in flight, as before.

```csharp
// Before: the handler re-entered the tenant it was handed on the event.
static async Task On(FileQueued e, LoaderUpload upload)
{
    using var tenant = Tenant.Use(e.TenantId);
    await Load(upload, e.Id);
}

// After: it runs in the tenant the QueuedFile row belongs to.
static Task On(FileQueued e, LoaderUpload upload) => Load(upload, e.Id);
```

Rails: `ActsAsTenant.with_tenant(job.tenant) { … }` by the Sidekiq middleware · Laravel: `QueueTenancyBootstrapper`.

### Work for every tenant: `[EachTenant]`

A job that is every tenant's — a nightly rematch, a digest, a sweep of each tenant's rows — says so on its handler,
and its code is one tenant's:

```csharp
// Before: the handler walked the tenants itself, and one tenant's failure stopped the rest.
public sealed class Rematch : IJobHandler<RematchAll>
{
    public async Task Handle(RematchAll job)
    {
        foreach (var partner in await Partners())
        {
            using (Tenant.Use(partner))
            {
                await FuelingMatcher.Rematch();
            }
        }
    }
}

// After: one tenant's work; Rask runs it in each.
[EachTenant]
public sealed class Rematch : IJobHandler<RematchAll>
{
    public Task Handle(RematchAll job) => FuelingMatcher.Rematch();
}

o.Run<RematchAll>().Daily.At(2, 0);   // a recurring job is enqueued by nobody: it runs in every tenant
```

- **Enqueued with no tenant** — by a schedule, at startup, or under `Tenant.Across()` — the job does not run its
  handler: it enqueues itself once for every row of the app's `ITenant` aggregate (an archived tenant is none), each
  in that tenant and in the same lane, and is done (`Handed to 3 tenant(s).` on its row and in the log). **Enqueued in a
  tenant** it runs there alone, as any job does.
- **Each tenant's run is a job of its own**: retried, dead-lettered and shown on the dashboard on its own, and its
  failure is logged with its tenant (`Job … of tenant … failed (attempt 1).`) while every other tenant's runs. A hand-out
  that runs again after a crash adds nothing twice: each copy is enqueued `UnlessWaiting()`.
- `[EachTenant]` may sit on the job instead of its handler; the two mean the same. An app with no `ITenant` aggregate has
  no tenants to list, and the hand-out fails saying so.
- `Jobs.Fake()` hands out the same way: `await jobs.Run()` enqueues the copies and runs each in its tenant.

Rails: `Account.find_each { |a| ActsAsTenant.with_tenant(a) { Job.perform_later } }` · Laravel:
`tenancy()->runForMultiple(null, fn () => …)`.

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
| `Tenant.None()` | inserts a row with no `TenantId` as a row of no tenant (refused when the column is required); reads throw | an administrator, or any row that belongs to no tenant, said out loud |
| `IgnoreQueryFilters()` on EF Core's own `IQueryable` | lifts every filter, the tenant's included | EF Core's meaning of the call. A model query has none in an app; a test's `Invoice.IgnoreQueryFilters()` (Rask.Testing.Data) lifts every filter too |
| raw SQL — `FromSql`, `ExecuteSql`, `SqlQuery` | whatever the SQL says | Rask does not rewrite SQL; a `FromSql` composed over an entity set still gets the filter |
| `BulkInsert` with `SkipChangeTracking` | stamps an unset tenant with the one in flight and refuses another tenant's row, as a save does — but asks no `Saving()` | it replaces the change tracker, and the interceptors with it; the writer stamps the tenant itself. A tenant table whose tenant is a shadow column is refused by the writer: declare `TenantId`, or use the default path |
| a row whose `TenantId` the entity set itself | is saved into that tenant — inside `Tenant.Across()`, or when it is the tenant in flight; refused otherwise | the stamp fills an unset tenant and leaves a set one alone; only the entity can set it, through its private setter |
| a context of your own that does not call `ApplyRaskConventions(this)` | no filter, no stamp | the conventions are what add them |
| a second mapping of the same table — a legacy `DbContext` beside Rask's | that context's own rules | Rask filters what goes through its contexts and nothing else |

Every path above that reads entities through a Rask context is still guarded ([Fails closed](#fails-closed)), except
inside `Tenant.Across()`, `Tenant.None()`, `Invoice.Across("why")` and `IgnoreQueryFilters()`.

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
