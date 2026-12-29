# Building Rask apps with AI assistants

Rask ships first-class guidance for AI coding tools, so an assistant can scaffold and extend a
Rask app correctly without you re-explaining the conventions.

## What's included

- **`llms.txt`** (repo root) — the index AI tools read first. One dense entry per guide carries the rules
  that make Rask code compile (the chain not `new`, the children indexer, required steps versus optional
  setters, the root rendering into `<body>`, routing and lifecycle, scoped CSS/TypeScript, callbacks, forms,
  auth) and links the guide behind each. A generated project ships no `AGENTS.md` of its own — point your
  assistant at `llms.txt`.
- **`AGENTS.md`** (repo root) — for an assistant working **on Rask itself**: the gate, the repo's
  workflows, how a change lands. It is not app guidance.
- **The published set on rask.sh**, for an assistant that reads the web rather than a checkout:
  [`https://rask.sh/llms.txt`](https://rask.sh/llms.txt) indexes every guide with a one-line summary,
  [`https://rask.sh/llms-full.txt`](https://rask.sh/llms-full.txt) is every app-building guide in one
  file, and each guide's Markdown sits at its page's address plus `.md` — for example
  [`https://rask.sh/docs/guides/cqrs.md`](https://rask.sh/docs/guides/cqrs.md). They are generated from the
  same `docs/` at every site publish, with the links rewritten to resolve on the site.
- **The `docs/` set** — a task guide for each subsystem (getting-started, elements & the DSL, routing,
  lifecycle, composition (every element event as MDN's type, keyboard values as the generated `Keys`/`Codes`
  constants), subscriptions, forms, js-interop, browser APIs, authentication, data access, HTTP & files,
  PWA, CQRS, diagnostics, testing, accessibility — typed `Aria*` steps and `AriaRole` constants generated from
  the WAI-ARIA spec, so an assistant writes `.AriaExpanded(open)` rather than guessing at `.Aria("expanded", "true")`
  strings, … — the full curated list is in the on-site guides index) plus the
  Tailwind, compiled at build time (`docs/tailwind.md`: utilities scanned from your own C# source, zero-JS
  interactivity, typed utility classes). Each guide embeds its examples as live demos, so the source
  a user reads on GitHub and the running showcase stay in lockstep.

## The one way to write an app

An assistant writes every Rask app in one style ([domain modelling](domain.md)), never "the old way" beside it:

- **Every write is an aggregate's own method**, run through its generated entry (`Supply.Update(id, version, …)`),
  one aggregate per transaction. From a page's event the version-less entry (`Supply.Update(id, …)`) is checked against
  the version the page showed ([data.md](data.md#the-page-checks-what-it-showed)), so a page passes no version. No service layer, no application or domain service, no context injected into a page
  or a handler, no `SaveChanges` in app code.
- **No queries, commands or mediator.** `IQuery`, `ICommand`, their handlers, `Dispatcher.Query`/`Send`, pipeline
  behaviors and request validators are retired (RASK349): a read is a `Query(() => …)` at the call site or a read face,
  a write is the entry, and an outside caller uses a plain minimal API. `Dispatcher.Publish` stays, for events.
- **An aggregate opens each operation with a public one-liner** — the canonical shape, and the only way an entry
  exists (`IUpdatable` / `IDeletable` are gone, a `private static` factory is no entry): `public static Task<Product>
  Create(CreateRequest r) => Create<Product>(r);`, `public void Update(UpdateRequest r) => base.Update(r);`,
  `public new void Delete() => base.Delete();` — only the ones it should have. A hand-built create is
  `public static Task<X> Create(string note) => Create<X>(() => new X { Note = note });`. Call sites are
  `X.Create(new() { Name = "Tea", Price = 9.90m })`, `X.Update(id, version, new() { … })`, `X.Delete(id, version)`,
  the form over them `Ui.Form.Model(Model).OnSubmit(r => X.Create(r))[r => [ … ]]` (plain children in its brackets are RASK385) — never the members as parameters (RASK381)
  ([Create and Update from a draft](domain.md#create-and-update-from-a-draft)).
- **Every property is a value object or a typed id**: `public sealed partial record DriverName(string Value) : Text(Value, MaxLength: 200);`,
  a typed id Rask generates from the key that names it (`Vehicle : Aggregate<VehicleId>` with no `VehicleId` declared is
  `VehicleId(Guid Value)`; declare one only for an `int` key or to document it) — the rule is said once, in the type, made through
  `Create`, never `new`. Its length and precision too: the column, the rule and the form field all read `MaxLength`/`Precision`/`Scale`
  from it, so `Configure` holds no `HasMaxLength`/`HasPrecision` for it (RASK169 moves one in, RASK151: one type, two sizes). A key is a typed id over a `Guid` made in the factory (`VehicleId.Create()`, version 7) unless the
  database must number the table: a store-generated key is `0` until the insert, and an event raised with it is
  [RASK145](diagnostics.md#rask145).
- **Reference data that ships with the app is a `Code`, never a table**: `public sealed partial record FuelType : Code { [Display(Name = "Gázolaj")] public static readonly FuelType Diesel = new(1, "D"); [Retired] public static readonly FuelType Leaded = new(3, "L"); }`
  (or `: Code<string>` stored as its value). No seed, no `BelongsTo<FuelType>`, no FK: the property is `FuelType`, its
  column `fuel_type_id`. `All`/`Every`/`Create`/`Name` are generated; pickers bound to it need no options; never order
  or filter by `.Name` in a query (RASK316) — compare the code itself ([a fixed set in code](domain.md#a-fixed-set-in-code-code)).
- **A stored secret is a value object too**: `record PartnerKey(string Value) : Secret` (encrypted, `Reveal()` where it
  is sent), `record UserPassword(string Value) : Password(…)` (hashed, `Matches(typed)`), a lookup token a Rask.Auth
  `SecretToken`. A `Secret` is never compared in a query ([RASK168](diagnostics.md#rask168)) and never read from JSON;
  a plain-text column becomes one with a data step, `Secrets.Encrypt((Partner p) => p.ApiKey)` ([secrets](secrets.md#secrets-the-app-stores)).
- **A refusal is a type**: a sealed class deriving `Conflict` (or `NotFound`, `Forbidden`) with its `Sentence`,
  thrown by the step and asserted by type in a test; a value under a field is a rule (`Saving()`, a value object).
  One that says nothing but its sentence is one line, no class: `Conflict.When(cond, Texts.Closed);`, or
  `UnprocessableContent.When(cond, () => lastDay, Texts.EndsBeforeStart);` under a field ([RASK373](diagnostics.md#rask373)).
- **One word per idea**: a job ends failed for good with `Jobs.Fail(…)` (a refusal is only a domain rule saying no, never retried), work is
  queued with `Enqueue` (the static `Jobs.Enqueue(job)` and an injected `IJobs` alike) and shown to its enqueuer with
  `.Shown(title)`; **Local** is a clock reading in the app's zone, `Clock.Zone`, never the server's
  (`FuelingMoment.FromLocal(local, zone)`, `moment.LocalIn(zone)`); a package's namespace is its name (`Rask.Jobs`,
  `Rask.Xlsx`, `Rask.Outbox`); a value object is a `record`, never a class.
- **One declaration, `"Rask": { "Cultures": [ "hu", "en" ] }`, drives everything**: display (text, formats,
  `<html lang>`) follows the visitor's language; data defaults follow the app's home region, `RaskCulture.HomeRegion`
  (the first entry's country, `hu` → HU) — its zone is `Clock.Zone` with no `"TimeZone"` written (named only for a
  country of several zones, `en` → US), never the machine's. No `timeZone:` in code, no `GetCultureInfo("hu-HU")`.
- **In code a culture is a `Culture`, never its tag**: `AddRask(culture: Culture.Hu)`, `c.Cultures.Add(Culture.EnGB)`
  (`Rask.Values`, generated from CLDR; `culture: "hu"` is RASK377). Naming one embeds its CLDR data into the app; a
  culture supported only at run time with no data fails the start. A component's `Culture` and `UICulture` are both
  `Culture`s, and a `Culture` is an `IFormatProvider`: `total.ToString("C", Culture)`, no `.Info`.
- **Reads answer the read face, writes the aggregate**: `X.Where(…)` gives `XRead` rows to show, `X.Find(id)` the `X` to change.
- **A rule a query asks is a getter, written once**: `public bool Counts => MergedParentId == null && State == FuelingState.Normal;`
  on the aggregate, then `Fueling.Where(f => f.Counts)`, `OrderBy(f => f.Quantity)`, `HasIndex(…).Where(f => f.Counts)` —
  Rask writes the body into the SQL (a sum over children a correlated `SUM`, an `Any` an `EXISTS`). Never repeat the
  condition in each query or in a helper; a body calling an app method is RASK297 where the query reads it.
- **The one row that names this one is a `HasOne<X>`** (`public HasOne<Content> Content { get; }`), or a
  `BelongsToThrough<X, Via>` through a link (`public BelongsToThrough<Tank, TankPistol> Tank { get; }`) — never a hand-written
  `TankPistol.Where(l => l.Pistol == id).Select(l => l.Tank)`: the read face reads `pistol.Tank?.Name`, a query
  `f.Pistol.Tank` ([the one row that belongs here](data.md#the-one-row-that-belongs-here-hasone-and-belongstothrough)).
- **Never ask whether a referenced row exists first.** A reference to no row — or to another tenant's — is refused by
  the save under the reference ("No such vehicle."), and an id an entry is handed is asked by the entry, one query per
  aggregate ([what a missing reference says](data.md#what-a-missing-reference-says));
  there is no other wording to write.
- **Name a member once, with `[Display(Name = "…")]`** on the aggregate property or the entry's parameter (a reference
  too: `[Display(Name = "Jármű")] public BelongsTo<Vehicle>? Vehicle`). The form field's label, the read face's
  column header and "Nincs ilyen jármű." all read it — write no `.Label(…)` that repeats it,
  and never `[DisplayName]` (read nowhere, RASK131).
- **A form is over the entry's request**: `Ui.Form.Model(Query(() => Supply.UpdateRequest.Of(Id))).OnSubmit(r => Supply.Update(Id, r))`
  (a create over `new Supply.CreateRequest()`), with no rule repeated on the form; it is a page of its own over its list,
  `[Route("/supplies/{Id}/update"), Over<SuppliesPage>]`. `Form.For(…)` and `X.Editor(…)` are gone ([RASK337](diagnostics.md#rask337))
- **The layout is Flux's sidebar layout, written out** ([an app's layout](ui-kit.md#an-apps-layout)): `Ui.Sidebar`
  with its brand, `Ui.SidebarNav` and a `Ui.Dropdown` profile menu, `Ui.Header` for a phone, `Ui.Main[Outlet]`, and
  `Ui.Toast`, `Ui.ConfirmLeave`, `Ui.Confirm` placed once. Breadcrumbs are each page's own `Ui.Breadcrumbs`. Signing out
  is a menu item running `User.SignOut()` — one press, no question, no sign-out page and no GET endpoint. There is no
  `Ui.AppFrame` ([RASK362](diagnostics.md#rask362)).
- **A component never takes a `DbContext`** (RASK331, an Error on every host) and reads only in a `Query(…)` — a
  service's own state too, with `.On<E>()` (RASK260). The rest of what keeps a page from moving to the browser —
  `<RaskRender>wasm|auto</RaskRender>` — is RASK332–RASK336, an Info while the app is `server`; `rask doctor
  --render auto` lists it ([render modes](render-modes.md#getting-an-app-ready)).
- **Another aggregate changes from a domain event** (`Raise` + a one-line handler calling that aggregate's entry);
  two in one `Db.Transaction(…, manyAggregates: "why")` is [going](domain.md#the-transaction-boundary) — one save is one
  aggregate; write no new one.
- **The border is the build's**: `HasMany` only of the aggregate's own parts, one parent per entity, no
  `OnDelete(Cascade)` between aggregates, one aggregate per save — RASK319–321 and a `ManyAggregatesException` in tests
  ([aggregate boundaries](domain.md#aggregate-boundaries)). Every reference, nullable too, refuses its target's delete
  naming who uses it; a nullable one that should let go says `b.Reference(f => f.Vehicle).ClearsOnDelete()` (each
  referencing aggregate raises its `XUpdated`; on a non-null reference RASK363).
- **No SQL and no provider API** — a bare `OrderBy` (in the app's language on every database), `Db.Lock`, `.Covering(…)`, a value object's `Scale`
  ([code written for one database](data.md#code-written-for-one-database)). A migration that must run alone says
  `b.Exclusive("why")`; an app's `int` keys move to Guid with the migration `rask db add` writes, nothing edited
  ([moving an app's int keys to Guid](data.md#moving-an-apps-int-keys-to-guid)).
- **An app class a page or component asks for needs no registration**: `OpsPage(OpsStats stats) : Component` — the build
  registers `OpsStats` scoped, and what it asks for in turn; never write `app.Services.AddScoped<OpsStats>()`. Only an
  interface or abstract class is registered in `Program.cs` ([RASK367](diagnostics.md#rask367);
  [app services](getting-started.md#app-services)). A host wired by hand calls `builder.AddRask(…)`, never
  `builder.Services.AddRask(…)` ([RASK372](diagnostics.md#rask372)).
- **Tests run on SQLite in memory**: `TestDatabase.Start<AppDbContext>()`, `Test.Refuses(…).At("Field")`,
  `Test.Concurrently`; test data through the app's own entries ([testing the domain](testing.md#testing-the-domain)).
  The tenant is said once, `TestDatabase.Start<AppDbContext>(tenant: acme)` / `database.InTenant(globex)` — no
  `Tenant.Use` per step — and what the table holds is `Company.IgnoreQueryFilters()` (Rask.Testing.Data, test-only: every tenant, deleted rows too),
  never `Set<T>().IgnoreQueryFilters()`.
- **Markup is written in a component, a test or a mail** — never in a static helper or a job handler
  ([RASK043](diagnostics.md#rask043), [RASK118](diagnostics.md#rask118)). A test that renders is
  `public sealed partial class HomePageTests : ComponentTest` with `var page = Render(HomePage);` or
  `Visit("/orders")` (each a `Rendered`; a page listener hears an event in a test through `await page.Publish(e)`,
  one batch and one render per call); an email is `public sealed partial class OrderReceiptMail(Order order) : Mail`
  (`Subject`, `Body()`), sent with `await Mail.To(customer.Email).Send(new OrderReceiptMail(order))`
  ([mail](mail.md)). There is no generated `<Root>.Markup` class to import.
- **Browser tests are journeys** on `Rask.Testing.Playwright`: a `…JourneyTests` class of one `[Fact]`,
  `site.Journey(name, user)` and named `journey.Step`s, the kit driven with `page.Fill`/`Submit`, `Listbox.Choose`,
  `RowMenu.Choose`, `Controls.*`, `page.Settled()` — never a helper copied into the app; data arranged in the site's
  `Arrange` through the app's entries on `Database<TContext>()` ([journeys](testing.md#journeys-one-flow-named-steps)).

## The current tenant and user

An assistant that reaches for "the current tenant" or "the current user" should read the app's own rows,
`Tenant.Current` and `User.Current` (on the app's own tenant and user types), not query them by id. The tenant scopes are on the app's own tenant type — `Tenant.Use(id)` in its key, `tenant.Use()`, `Tenant.Across()`, `Tenant.None()` (an insert inside it is a row of no tenant — an administrator — when `TenantId` is nullable); Rask has no static `Tenant` of its own. They exist once the tenant aggregate says `ITenant` and
the user aggregate says `IUser` (`rask new`'s `User` already does), are typed as the aggregate's read face
(`TenantRead`, `UserRead`), are read-only, and cost no query — the framework reads them ahead of each request, live
event and job. The tenant is no longer a `Guid`: compare `Tenant.Current?.Id`, and to change the tenant load
the aggregate (`await Tenant.Find(Tenant.Current!.Id)`) and save it. See
[your tenant row](multi-tenancy.md#your-tenant-row-tenantcurrent). For the ids, read `User.Current?.Id` and
`Tenant.Current?.Id` — typed as the aggregate's key, so an app whose users are `int`s gets an `int?` — never
`int.Parse` a claim by hand ([numbered users](data.md#an-app-whose-users-are-numbered)).

An administrator (a user of no tenant) who switches partner calls `await User.ActInTenant(id, returnUrl)` —
never a hand-written "chosen partner" cookie or `GET /partner/{id}` endpoint. The choice lives on the sign-in's
session, so `Tenant.Current` answers it on every later request, reconnect and live event, and sign-out drops it
([acting in a tenant](multi-tenancy.md#acting-in-a-tenant)). To sign everybody out at a time of day it sets
`"Rask": { "Auth": { "ExpireDailyAt": "00:00" } }` (wall clock of `Clock.Zone`) — never a midnight job that deletes
session rows ([everybody signed out at a time of day](authentication.md#everybody-signed-out-at-a-time-of-day)). An app with its own sign-in maps
`app.MapRaskTenantChoice(find, o => o.Cookie(user => user.FindFirst("sid")?.Value))` and Rask keeps the choice in its
own cookie (open tabs of the sign-in follow; `Current.MayChooseTenant` gates the picker), or
`app.MapRaskTenantChoice(find, onChosen)` to write it into its own cookie or token; the
page then chooses with `Auth.ActInTenant(id, returnUrl)`, which reaches it ([with your own sign-in](multi-tenancy.md#with-your-own-sign-in)).

Background work needs no tenant scope of its own. A domain event's handlers run in the tenant of the row that raised
it — never `using var t = Tenant.Use(e.TenantId)` inside `On(E e)` — and a job every tenant gets says `[EachTenant]`
on its handler instead of looping `foreach (var t in tenants) using (Tenant.Use(t))`
([background work runs in its tenant](multi-tenancy.md#background-work-runs-in-its-tenant)). Pages that need a tenant
are one line, `builder.Services.RequireTenant(chooseAt: Routes.TenantsPage())`, with `[WithoutTenant]` on the pages that
open with none (`administration: <key>` when the administrator works in a built-in tenant) — never a `Tenant.Current is null` callout per page or a menu list of its own
([pages that need a tenant](multi-tenancy.md#pages-that-need-a-tenant-requiretenant)).

To show a button only to whoever may press it, an assistant should ask the write itself, never restate its roles:
`Authorize(product, nameof(Product.Mark))[markButton]` reads the aggregate's own `[Authorize]` (a resource policy
asked about `product`), `Authorize<Supplier>(nameof(Supplier.Create))[…]` the same with no instance, and
`Authorize(Roles.Admin)[…]` / `Authorize()[…]` gate by role or sign-in. Its slots are `.NotSignedIn[…]`,
`.Forbidden[…]` and `.Checking[…]`; the same question in code is `await user.IsAuthorized(…)`
([declarative gating](authentication.md#declarative-gating)).

## HTTP endpoints

An endpoint someone outside calls is a plain ASP.NET Core minimal API (`MapGet`/`MapPost`/`MapGroup`, through
`app.MapEndpoints(…)` on `RaskApp`) or an MVC controller (`AddControllers()` + `MapControllers()`). Rask has no API
class, no generated client and no gate on an app's route. Inside the handler write what a page writes — `Order.Where(…)`,
`Order.Create(…)`, `Save()` — in the signed-in user's tenant, and throw a refusal rather than building a status by hand
([HTTP endpoints](http-endpoints.md)).

## Errors an app means the user to read

An assistant should never print `ex.Message` to a visitor, nor write a `catch` on every page to show one. When the
app refuses something on purpose — a closed invoice, a full trailer — it throws
a case of its own deriving `Conflict` (409), `NotFound` (404), `Forbidden` (403) or `UnprocessableContent` (422),
and Rask says its `Sentence` where the person is reading: the handler's toast, the form's messages, the error page,
or the `detail` of the problem on an endpoint. Every other exception stays
hidden, and a request that is not a page answers an RFC 9457 problem by default, with a reference in place of the
message. What is not there needs no code either: `await Order.Find(id)` / `First()` throw `NotFound`, which a
page answers with the app's not-found page and a 404, an endpoint with a 404 problem, a handler with nothing (the row is gone);
`FindOrDefault(id)` / `FirstOrDefault()` for "maybe". Never write `?? throw new …NotFound…`. See
[a refusal is shown](lifecycle.md#a-refusal-is-shown-conflict). A test asserts a refusal by its type
(`Assert.ThrowsAsync<NotPaidYet>(…)`, [refusing an operation](domain.md#refusing-an-operation-a-conflict-of-its-own));
a value refused under one field of a form is a rule (`Problem.At(() => Parts[i].Quantity, "…")`), asserted with
`Test.Refuses(…).At("Parts[2].Quantity")`. Success says nothing — no "Saved" toast unless the page writes one.

## Rules live on the aggregate

An assistant should not re-check a rule in a page or a handler before saving. A value object's rule, the aggregate's
`Saving()`, `Creating()`, `Updating(changed)` and `Deleting()` (and a bare column's length, digits and NOT NULL) are asked
by **every** save — an operation's entry, `X.Create(rows)`, `Save()`, `Delete` — and a refusal reaches the form as an
`UnprocessableContent` with each message under its field (`Deleting()`: an `InUse`). A stored row is asked only about the properties the
save changes, so old data that a rule tightened since still saves for its other fields. See
[what every save asks](domain.md#what-every-save-asks).

Children edited from a form are the framework's too: the `Update` opener's `base.Update(draft)` adds, writes
and lets go of them by `Id` from its rows — the one write of a whole list (a hand-written one is RASK309) — a child's own `Saving()`, `Creating()`, `Updating(changed)` and `Deleting()` say what may
not happen to a stored one, and a unique index on a child holds among the rows of one save — told under the later row.
No hand add/change/remove loop, no `_touched` list, no duplicate check over the posted rows
([children](domain.md#children)).

## How to use it

1. Scaffold: `rask new MyApp`.
2. Point your assistant at Rask's `llms.txt` — the repo-root file, or `https://rask.sh/llms.txt` if it reads the web.
3. Ask for features in plain language — the assistant follows the conventions and links to
   `docs/diagnostics.md` when it hits a `RASKxxx` compile diagnostic.
4. Ship it: `rask deploy --host user@box --domain app.example.com` builds and runs it on a single
   host over SSH with automatic HTTPS.

## Keeping it accurate

The repo-root `llms.txt` and this guide are part of the public API surface: when a user-facing
behavior changes, they're updated in the same commit (see `docs/development-workflow.md`). GitHub is
the single source of truth — these files are committed, not local-only.
