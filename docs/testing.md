# Testing Rask components

Rask components are plain C# classes that render to HTML, so most behaviour is reachable from fast
in-process unit tests — no browser, no server. This guide covers the test stack, rendering and
asserting on output, driving event handlers, testing forms and validation, the build/test commands,
and when to reach for end-to-end (E2E) tests instead.

> Unit-test first. Add an E2E test only when a unit test genuinely can't reach the path (E2E is
> heavy — see the last section).

---

## 0. The `Rask.Testing` package (start here)

**A new app already has a test.** `rask new Shop` (the `server` and `wasm` templates) writes `Shop.Tests/`
beside the app, listed in `Shop.slnx`, so `dotnet test` is green before you have written anything:

```csharp
namespace Shop.Tests.Features.Home;

public sealed partial class HomePageTests : ComponentTest
{
    [Fact]
    public void Home_page_greets_the_visitor()
    {
        var page = Render(HomePage);

        Assert.Contains("Hello, Rask!", page.Html);
    }
}
```

**Markup is written in a component, a test or a mail.** A test that renders markup derives from
**`ComponentTest`** (namespace `Rask.Testing`) and is declared `partial`, as a component is: Rask writes the
app's chain entries into it — the framework's tags, the project's own components and every referenced component
library's — so the app's pages are reachable by name, `HomePage`, the same way they are in markup. `ComponentTest`
also gives the test the calls that render: `Render`, `RenderDocument` and `Visit`, each returning a **`Rendered`**.
Add a file beside it per feature. `rask new --no-tests` leaves the project out.

Reference **`Rask.Testing`** from your test project and you can render a component, invoke its handlers,
and assert on the re-rendered HTML through a small public API — no browser, server, or WebSocket:

```csharp
public sealed partial class Counter : Component
{
    private int _count;
    protected override Component? Render() =>
        Button.Type(ButtonType.Button).OnClick(() => _count++)[$"Count: {_count}"];
}

public sealed partial class CounterTests : ComponentTest
{
    [Fact]
    public async Task Clicking_increments()
    {
        var page = Render(Counter);   // renders + wires event handlers
        Assert.Contains("Count: 0", page.Html);

        await page.On("button").Click();   // dispatch the button's click handler, then re-render
        Assert.Contains("Count: 1", page.Html);
    }
}
```

Inside the test `Counter` is the component's chain entry — a member of the test, which wins over the type of the
same name — so a component is built through its chain, never with `new` (RASK014). The snippets below are the
bodies of tests in such a class.

- **`Render(component, services?)`** → a `Rendered<T>`. Pass an `IServiceProvider` when the
  component constructor-injects framework services or your own registrations.
- **`Render(factory, services?)`** → a `Rendered`: renders the component the factory returns, re-running the
  factory on **every** render so the tree is rebuilt from your current state. Reach for this whenever a
  re-render should see changed props; the `component` overload renders one fixed instance, so a tree you
  build at the call site keeps the values it was built with:

  ```csharp
  var model = new OrderForm();   // a hand-written model
  var page = Render(() => Form.Model(model)[Input.Bind(() => model.Name)]);

  await page.On("input").Change("Ada");  // the next render rebuilds the form from `model`
  ```

  Returning `null` renders nothing, and drives the component it stops returning through its unmount path.
- **`RenderDocument(app, services?)`** — renders the component the way a host does, with the
  whole document composed around it, so you can assert on the **page**: the doctype, `<html lang>`, the
  `<head>` every mounted component contributed to, `<body class>`. Reach for it only when the page is
  what you're asserting about — `Render` adds no markup of its own, which is what keeps an assertion
  about a component from quietly becoming an assertion about a page.

  ```csharp
  var page = RenderDocument(App, services);
  Assert.StartsWith("<!DOCTYPE html>", page.Html);
  Assert.Contains("<html lang=\"en\">", page.Html);
  Assert.Contains(">My app</title>", page.Html);   // head tags carry a dedupe key attribute
  ```
- **`.Html`** — the current markup. **`.Render()`** re-renders after you mutate external state it reads.
- **`.Shows(text)`** / **`.Shows(html => …)`** — re-renders until the page shows the text (or the markup
  satisfies the condition), waiting up to **`.Patience`** (5 seconds by default); throws a `PageException`
  carrying what the page does show. It is synchronous — no `await`. This is how you test a component that
  **loads asynchronously**: the component is mounted by `Render`, but `OnMount` completes on a
  continuation, so what it loads is not in the markup yet when `Render` returns.

  ```csharp
  var page = Render(OrdersPage, services);
  page.Shows("2 orders");                     // rather than a fixed delay

  page.Patience = TimeSpan.FromSeconds(10);   // a slower load
  page.Shows(html => html.Contains("data-state=\"done\""));
  ```

  Both overloads of `Render` fire `OnMount` and, once it has rendered, `OnFirstRender` and `OnRendered` — the component
  renders through the handle, so state it sets after an await reaches the markup on the next render.
- **`await page.Settled(timeout?)`** — waits until the page has **settled**: every `OnMount`/`OnUpdated` still running
  and every query read still out has come back, and the page has rendered what it brought — including the work of
  what that data mounted. The in-process twin of the browser journeys' [`page.Settled()`](#journeys-one-flow-named-steps), and the
  same waves a server's first response takes: no polling and no sleep, it waits on the work itself. A page that starts
  no work is settled at once. Reach for it when the test changes something **after the page has loaded** — a click, a
  `Publish`, a save — so that change does not race the page's own reads:

  ```csharp
  var page = Render(OrdersPage, services);
  await page.Settled();                       // its reads are in

  await page.Publish(new OrderShipped(id));
  await page.Settled();                       // and what the event read again
  Assert.Contains("Shipped", page.Html);
  ```

  It waits `timeout` in all, `page.Patience` (5 s) when null, then throws a `PageException` naming the work still out —
  `The page did not settle within 5s: still waiting for RefundReport (OnMount or OnUpdated), RefundRows (a Query read).`
  A page still asking for a render when the time runs out is said to be out of time, and one that asked again after
  each of several renders in a row to ask for another render every time it renders.
  A later `Settled` waits for that work first. Not waited for: what an `OnRendered`/`OnFirstRender` awaits (a server
  render does not wait for it either), the app's own timers, and a task the page starts and never hands to Rask.
- **`.On(selector)`** — the events of the **one** element the selector matches (tag, `#id`, `.class`,
  `[attr]`, `[attr="v"]`, descendant/child combinators, `:has-text("…")`; none or several throws):
  `.Click()`, `.Input("Ada")`, `.Change("42")`, `.Submit(form?)`, `.Files(...)`, and `.Raise(domEvent, json?)`
  for event data the verbs don't carry (`.Raise("keydown", "{\"key\":\"Enter\"}")`). Each dispatches, then
  re-renders and returns the new `Html`.

  ```csharp
  await page.On("#name").Input("Ada");
  await page.On("button[type=\"submit\"]").Click();
  ```
- **`.Invoke(handlerId, json?)`** — dispatch a specific handler by id.
- **`.TryInvoke(handlerId, json?)`** — dispatch only if the id is still live; returns `false` instead of
  throwing. Use it to assert a handler is **gone** (a removed element, a disposed subtree).
- **`.Instance`** — the component object you passed to `Render(component)`, so you can assert its own state
  rather than parsing it back out of the markup. It stays the same object for the handle's lifetime.
- **`.HandlerId(domEvent)`** / **`.Attr(name)`** — read a handler id / attribute off the current `Html`.
  A handler id belongs to the component that rendered it and survives a re-render, but not that element
  leaving the tree or its component rendering a different set of handlers — so read one from the current
  `Html` right before invoking rather than reusing a captured id.
- **`.HandlerIds(domEvent)`** / **`.Attrs(name)`** — every match, in document order. This is how you target
  one of several same-event elements — a grid's sort headers, a list's row buttons:

  ```csharp
  var table = Render(() => Ui.Table[
      Ui.TableColumns[
          Ui.TableColumn.Sortable().OnSort(() => sortBy = "name")["Name"],
          Ui.TableColumn.Sortable().OnSort(() => sortBy = "total")["Total"]
      ]
  ]);

  await table.Invoke(table.HandlerIds("click")[1]);   // click the second sortable header
  ```

  Re-read the list after every render, for the same reason a single id can't be cached.

### Components that call JavaScript

`TestJSRuntime` is an `IJSRuntime` that records every call and returns what you configure — register it and
assert on the identifier and arguments your component shipped:

```csharp
var js = new TestJSRuntime();
js.SetResponse("raskApi.clipboard.read", "hello");
var services = new ServiceCollection().AddSingleton<IJSRuntime>(js).BuildServiceProvider();

var page = Render(Copier, services);
await page.On("button").Click();

Assert.Equal(["hello"], js.ArgsFor("raskApi.clipboard.write"));
```

`.Calls` lists every call in order; `.ArgsFor(id)` is the single-call shorthand, `.CallCount(id)` counts, and
`.SetException(id, ex)` faults one. An unconfigured call returns `default` — the same as a real absent value.

### Components that call web APIs

A component that calls the browser through [`Rask.Web`](web-apis.md) is tested by faking the web object it calls:
the fake answers every chain that starts at it, for the test's own flow, and nothing reaches a browser.

```csharp
using var storage = LocalStorage.Fake();
storage.Returns(s => s.GetItem("theme"), "dark");

var page = Render(ThemeToggle, services);
await page.On("button").Click();

Assert.Equal(["getItem", "setItem"], storage.Calls.Select(c => c.Member));
```

Any web object fakes the same way — `Navigator.Clipboard.Fake()`, `Window.MatchMedia(q).Fake()` — and `Raise("change",
new MediaQueryListEvent { Matches = true })` fires an event at the handlers subscribed to it.

### Components that take file uploads

A file input's handler receives `IRaskFile`s the host reads back from the browser, so a test has to supply
that host half. `TestFileBackend` is it — stage the bytes, register it, pick the files:

```csharp
var files = new TestFileBackend();
var picked = files.Add("notes.txt", "hello world", "text/plain");

var page = Render(UploadPage, TestServiceProvider.With<IBrowserFileBackend>(files));
await page.On("#picker").Files(picked);

Assert.Equal("notes.txt", page.TextOf("[data-testid=name]"));
```

The handler gets real files: `OpenReadStream()` returns the staged bytes, `Size` is their length, and the
`maxAllowedSize` limit is enforced exactly as the real backends enforce it — so a component that forgot to
raise the limit for a large upload fails here rather than on a real file.

> **Register the backend, or the test proves nothing.** Without one, `FileListReader` hands the handler an
> **empty list** — the handler still fires, and a test that asserts "no crash" passes while exercising the
> empty branch. That silence is why `Rask.Core` now reports it through `RaskDiagnostics`.

`Files` takes either specific files or the whole backend (`Files(files)`) when there is one input.
For a file inside a submitted form, use `FormPayload`, which shapes the payload the way `FormData.Files`
reads it:

```csharp
await page.On("#form").Submit(files.FormPayload("attachment", files.Add("cv.pdf", "…")));
```

`.Staged` lists everything added; `.Released` records what the framework handed back after the handler
returned — the browser hosts drop their client-side references at that point and the server frees its upload
slot, so a component holding a `IRaskFile` past the handler is holding something already gone.

### Handing a component its services

`Render` takes any `IServiceProvider`, and `Rask.Testing` depends on no DI container. `TestServiceProvider`
is the one-liner for the common case of one or two services:

```csharp
var services = new TestServiceProvider()
    .Add<IBrowserFileBackend>(files)
    .Add<IDownloadSink>(downloads);
```

Registrations are by exact type with no lifetimes or scopes — whatever you put in is what comes out. When a
test needs more than that, build a real container and pass its provider instead.

### A component that hears an event: `page.Publish`

A component with an instance `On(E e)` is a [page listener](lifecycle.md#a-page-that-handles-an-event). A test hands it
the event through the page, and reads the page once it has rendered:

```csharp
var bell = Render(() => LoadNotices, services);        // built with its constructor services; Visit("/x") works too

await bell.Publish(new LoadMoved(batch, tenant, user));

bell.Shows("Betöltés kész");
```

A handler that sets off work — a child it mounts loading in `OnMount`, a query that reads again — is still out when
`Publish` returns; `await bell.Publish(e); await bell.Settled();` waits for it.

`Publish` takes the path a published event takes to an open page: every handler on the page in turn, each with its own
failure, then **one render** — so `await page.Publish(first, second)` is one batch and one render, as two events that
reach a busy page together are. A component an earlier handler of the batch takes off the page hears nothing more, a
query that reads again on the event (`.On<E>()`) reads once, and a handler that throws shows the handler-fault toast
rather than failing the call. Inside `Db.Transaction` the page hears the events once the transaction commits — the
transaction's `await` returns after the render — and never after a rollback. It returns the new `Html`, as a click does.

Only that page hears them: the event's handlers in memory and in the outbox do not run, no other page under test hears
it, and a plain `Events.Publish(e)` reaches no page under test — so tests side by side never hear each other's events.
To assert what the code under test published, use [`Events.Fake()`](#asserting-what-was-published-eventsfake).

### Forms: asserting validation state

Validation state (messages, `IsModified`, `IsValidating`) never reaches the markup, so reach the form's
`EditContext` with a probe placed **inside** the form's children:

```csharp
EditContext? ctx = null;
var page = Render(() => Form.Model(model)[
    Input.Bind(() => model.Name),
    Test.EditContextProbe(c => ctx = c)
]);

await page.On("input").Change("Ada");
Assert.True(ctx!.IsModified(new FieldIdentifier(model, nameof(model.Name))));
```

The probe renders no markup of its own. Outside a form it captures nothing — the context is ambient only
within the form's subtree.

`Rask` (the core package) comes transitively from the app under test (via its `Rask.Server` / `Rask.Wasm` reference),
so a test project only references `Rask.Testing` and the app.

The rest of this guide covers `Rask`'s own in-repo test helpers (`Rask.TestSupport`) and deeper patterns
(forms, validation, DI). For app authors, the `Rask.Testing` API above is the supported surface.

---

## Testing the domain

An aggregate's rules are tested where they live, on a database of the test's own: SQLite in memory, made from the
app's own context, so a save runs exactly what it runs in production — the value objects' rules, `Saving()`, the
interceptors, the version check, the domain events. Nothing is mocked: not the context, not a read face, not
`X.Find`, which would step around the provider's translation and the tenant's filter and an archived row's refusal.

```csharp
[Fact]
public async Task An_unpaid_order_does_not_ship()
{
    await using var database = await TestDatabase.Start<AppDbContext>();
    var order = (await Order.Find(await Order.Place(OrderReference.Create("PO-1"))))!;

    Test.Refuses(() => order.Ship(TrackingNumber.Create("1Z999"))).Whole();
}
```

```csharp
[Fact]
public async Task A_company_that_still_has_contacts_is_not_removed()
{
    using var clock = Clock.Fake(at: monday9am);
    await using var database = await TestDatabase.Start<CrmContext>();   // SQLite in memory, its own
    var company = await Company.Create(CompanyName.Create("Acme"));
    await Contact.Add(company, ContactName.Create("Ann"));

    (await Test.Refuses(() => Company.Delete(company))).Whole();   // its Deleting() says why
}
```

`TestDatabase.Start<CrmContext>()` — or a `Db.Use(…)` the test makes — is the test's say: its reads and writes
go to that database, through the app's own context (its model, its `SaveChangesAsync`), and the app's `Program.cs`
(with whatever settings it demands) never runs for it. An app on Rask's own context writes `TestDatabase.Start()`.
`Db.Use(app.Services)` (or `Db.Use(factory)`, `ReadDb.Use(() => ctx)`) is `Db.Configure` for the calling test alone,
until disposed: call it in the test or its constructor — `InitializeAsync` is async, so a binding made there is gone
before the test runs. `Db.Configure` points the whole process, which is an app's startup and never a test's.

**In memory is the way to test a model** — and the only database an app's tests need. With nothing to configure, `Start` makes a SQLite database in memory for
the test alone, through `UseRaskSqlite` (it comes with `Rask.SQLite.EntityFrameworkCore`, which `Rask.Server` brings):

- every context it hands out — `database.Context`, `database.Factory`, `database.Load<T>`, `Company.Where(…)` and the
  rest of the model surface — opens its own connection to the same named database, so they all see the same rows;
- tests run **in parallel**: a database started inside the test binds the model surface for that test alone, so two
  tests side by side never read each other's rows — not through the read face, the aggregate's statics, a handler,
  nor `database.Factory` handed to a test host. Nor do their pages disturb each other: a save reads again the open
  pages of the database it wrote — every page of the same test, and of a host over that database — and no other test's.
  A database started in a class or collection fixture's `InitializeAsync` reaches no test's flow by itself (xUnit ran it
  in its own), so the test hook binds it before each test of the class — a fixture that is a `TestDatabase` or holds one as a public property — and two fixture classes run side by
  side, each on its own (`using var bound = fixture.Database.Bind();` does it by hand where the hook is off);
- a save runs the app's whole interceptor chain, **domain-event publication and the outbox included**: a saved
  aggregate's events reach their handlers after the commit and are cleared, as in production, and a durable
  handler's event is stored (or recorded by `Outbox.Fake()`). What the handlers need beyond Rask's own registrations
  goes in `TestDatabase.Start<CrmContext>(services: s => s.AddSingleton(fakeMailer))`;
- **the batteries are their fakes**: when the model maps a battery's table — a RaskApp's context maps them all — that
  battery is its test fake for the database's lifetime, so a save handler's `Mail.Send`, `Jobs.Enqueue`,
  `Cache.Remember`, `Push.Send` or `Files.Save` records what it would have done instead of throwing for want of a
  host, and a class that injects `IMail`/`IJobs`/`ICache`/`IPush`/`IFiles` is handed the same fake. The test reads
  them back from the database — `database.Mail.Sent().To("ann@x.io").Once()`, `database.Jobs.Enqueued<SendReceipt>().Once()`
  — and `await database.Jobs.Run()` runs the recorded jobs through their real handlers, in a scope of the database's
  own services, with no host. A fake the test made before starting the database (`using var mail = Mail.Fake();`) is
  the one used; a battery the test registers itself through `services:` replaces the fake. The outbox stays real
  (`Outbox.Fake()` when a test wants to step it);
- the schema is made once per model and copied into each later database through SQLite's backup API — a start over
  a 54-table model took ~0.7 ms (median) after the first, against ~74 ms when every test ran `EnsureCreated`;
- a decimal orders as a number, and text compares in the app's language — case aside, accents apart — as on every
  database: `"csaba"` finds `Csaba`, `Contains("árv")` finds `Árvíztűrő`, a unique index refuses `CSABA` beside it,
  and a bare `OrderBy` is the language's alphabet ([data](data.md#app-wide-model-rules-one-iraskmodel)). A test that
  starts no host is in the app's language, English where the app names none;
- a second context type of the app's — one that reads the tables as the database has them, a host's context with
  interceptors of its own — opens on the same database with **`database.Options<TOther>()`**: the provider exactly as
  the fixture's contexts have it (`UseRaskSqlite` on the same in-memory database), none of the fixture's interceptors,
  so `new LegacyDb(database.Options<LegacyDb>().AddInterceptors(keeper).Options)` saves as the host does;
- **`database.Context` reads what the database has**, the way a page's context — opened for its request — does: a row
  another context saved (`Order.Find(id)` → `order.Save()`, a handler, `database.Factory`) is the saved row in it too,
  version and all, so the next query through it, or a change made on the instance it already tracked and saved through
  it, is the database's row and not the one it seeded. A row it tracks that the test changed and has not saved stays
  the test's. A save of its own that fails — a refused rule, a taken unique value — lets go of
  everything it tracked, so the refused change never rides along with the next save; inside a `Db.Transaction` too. A
  save of its own that a `Db.Transaction` took in and then rolled back is taken back: a row it added is let go, a row it
  changed or deleted is tracked again at the values the database still has, so the next save neither resends it nor
  trips over a version the database never kept. No `ChangeTracker.Clear()` is needed to hand it to code that takes a
  context;
- disposing it lets the database go.

**No test passes a `CancellationToken`.** On xUnit v3, Rask.Testing's test hook makes the test's own
(`TestContext.Current.CancellationToken`) the ambient one (`Current.Cancellation`), and every Rask call given no token
uses it: `TestDatabase.Start()`, `database.Load<T>(…)`, a generated entry (`await Product.Create(…)`), a read
(`await Order.Where(…).First()`), `Jobs.Enqueue`, `Cache.Remember`. A stopped or timed-out test stops its database work
with it. A token passed by hand still wins; a render still sets the test's aside, so what it mounts lives as long as
the component, and the app a test boots is not cancelled with the test either. In a `<RaskStrict>` app's test project,
xUnit's own xUnit1051 ("pass `TestContext.Current.CancellationToken`") is therefore off: the analyzer cannot be scoped
to Rask's calls, so it is off for the project — a call into another library takes the token by hand where cancelling
it matters.

`Start(o => o.UseSqlServer(cs))` still takes any provider, and `FromEnvironment` (below) the real server.
The app's model is there even when the test touched none of the app's types first: `Start<CrmContext>` runs the
app assembly's module initializer, which is what registers its aggregates, before it makes the schema.

### A signed-in user: `User.SignIn`

Code that reads who is signed in — `User.Current`, `Current.IsInRole`, the tenant filter, the audit stamps — runs as
a user after `User.SignIn(name, roles)` (from `Rask.Testing.Data`), for the rest of the test's flow:

```csharp
[Fact]
public async Task An_administrator_sees_every_tenant_s_orders()
{
    await using var database = await TestDatabase.Start<AppDbContext>();
    var admin = User.SignIn("admin@x.io", Role.Admin);

    var orders = await Order.Where(o => o.Open).ToList();
    …
}
```

It is your own `User` row, written when the name has none — no password, so no sign-in form opens it — holding every
role given, and signed in with the principal Rask.Auth issues for that row: its id, name, email, roles and tenant, and
the claims the `User` gives for itself. So `User.Current` is that row, and the same name is the same row every time;
sign in inside `acme.Use()` to make a user of Acme. A later `User.SignIn` in the same flow signs in someone else — the
admin who arranges the data, then the shopper the test is about:

```csharp
User.SignIn("admin@x.io", Role.Admin);
var anvil = await Product.Create(ProductName.Create("Anvil"), UnitPrice.Create(9.90m), StockLevel.Create(3));

User.SignIn("ann@x.io");
await Assert.ThrowsAnyAsync<Forbidden>(() => Product.Discontinue(anvil.Id, anvil.Version));
```

It is not async, so it signs in the flow that calls it: the test, or an `async` helper of its own — what a helper signs
in ends when it returns. `Visit(url).As(admin)` signs the same row in to a visited page. Only the test package
has this overload; the app signs in with `User.SignIn(email, password)`, which never writes a row. An app whose user is
no Rask.Auth account signs its own principal in with `Current.UsePrincipal(principal)`.

### Accounts and the app's own sign-in: `Accounts.Create`, `await User.SignIn(name, password)`

When the model maps the account tables — a RaskApp's context does — Rask.Auth runs inside the `TestDatabase` as it does
in the app: `Accounts.Create`/`SetPassword`/`Remove`, and the app's own `await User.SignIn(name, password)`,
`User.ActInTenant(id)`, `User.SignOut()` and `User.SignOutEverywhere()`. The sign-in makes the same checks as the
sign-in page — a wrong password reads like a name nobody has, too many attempts are held back — and starts the
`Session` row the cookie would, and the test is then signed in as it: `User.Current`, `Tenant.Current` and the tenant
filter read it.

```csharp
[Fact]
public async Task A_password_an_administrator_sets_ends_the_user_s_sessions()
{
    await using var database = await TestDatabase.Start<AppDbContext>();
    await AsAdministrator(() => Accounts.Create("ann@x.io", "Password1"));
    await User.SignIn("ann@x.io", "Password1");
    var ann = User.Current!;

    await AsAdministrator(() => Accounts.SetPassword(ann.Id, "NewPassword1"));

    Assert.Empty(await Session.Where(s => s.UserId == ann.Id));
    Assert.False((await User.SignIn("ann@x.io", "Password1")).Succeeded);
}

// An administrator for the call it makes: signed in inside an async helper, gone again when it returns.
static async Task<T> AsAdministrator<T>(Func<Task<T>> work)
{
    User.SignIn("root@x.io", Role.Admin);
    return await work();
}
```

The settings are the app's: `Rask:Auth` from the `appsettings.json` (and `appsettings.Test.json`) beside the tests and
`Rask__Auth__…` in the environment — `ExpireDailyAt`, `SignInAttemptsPerMinute`, `Registration` and the rest — and its
clock is the database's, so `Clock.Fake` or `TestDatabase.Start(timeProvider: clock)` moves the throttle and the
session expiry. A test with settings of its own registers them:
`services: s => s.AddSingleton<IConfiguration>(settings)`. A principal the test opened itself (`User.SignIn(name, roles)`,
`Current.UsePrincipal`) comes first while it is open, which is why the administrator above signs in inside a helper.
Passkeys need a browser and stay out of a `TestDatabase`.

### Test data: written out, through the app's own entries

A test makes its data the way the app does — through the aggregate's generated entries and the value objects'
`Create`, with the values written out:

```csharp
await using var database = await TestDatabase.Start<AppDbContext>();

var acme   = await Company.Create(CompanyName.Create("Acme"));
var supply = await Supply.Create(acme, SupplyNumber.Create("S-1"), [new SupplyPartSpec(null, tank, Litres.Create(500))]);
```

There is no second, test-only way in — no factory, no sampled defaults — so the rules a test runs into are the ones a
page runs into, and a value the test cares about is on the line that makes it. A value object has no `with` outside
its type ([RASK127](diagnostics.md#rask127)): a test that wants another one writes `Vin.Create("…")`. Data many tests
share belongs in a helper of the test project's own (`Seed.Company()`), which calls the same entries.

### The test's tenant, and every row: `tenant:` / `database.InTenant` / `X.IgnoreQueryFilters()`

A test of a multi-tenant app says its tenant once, where it starts its database — Rails'
`setup { ActsAsTenant.current_tenant = acme }`, Laravel's `setUp()` — and every read and write after it runs there,
with no `using var … = Tenant.Use(acme)` before each step:

```csharp
await using var database = await TestDatabase.Start<AppDbContext>(tenant: acme);   // the tenant's own key
await Company.Create(CompanyName.Create("Fuvar Kft."));                            // Acme's

database.InTenant(globex);                                                          // the rest of the test is Globex's
Assert.Equal(0, await Company.Count());                                             // Acme's row is not Globex's
```

- The tenant is the key its aggregate is keyed by — a number, a `Guid` or a string holding one, a typed id as its
  `.Value` — exactly what `Tenant.Use(id)` takes. `InTenant` is no scope: nothing to dispose, it holds until the next
  one, and goes with the database.
- An explicit `using var scope = Tenant.Use(other)`, `Tenant.Across()` or `Tenant.None()` still wins while it is open,
  and the test's tenant is back when it closes — so `using var none = Tenant.None();` is still how a test proves that a
  read with no tenant throws.
- A database a class fixture started in a tenant stands each test in it: the test hook's `Bind()` (or
  `using var bound = fixture.Database.Bind();`) sets the tenant with the binding. `FromEnvironment` takes none — it is
  reached after an await, so the test says `database.InTenant(acme)` on its next line.

What the table holds — the check after a write that a row is there, is gone, is marked deleted or is in the tenant it
belongs to — is **`X.IgnoreQueryFilters()`**, a test's alone (Rails' `X.unscoped`, Laravel's
`X::withoutGlobalScopes()`). It lifts every filter — the tenant's, the app's own, and the archive — and reads
untracked, as the same `ModelQuery` `X.Where(…)` returns, so it chains both ways:

```csharp
var rows = await TransferRecord.IgnoreQueryFilters().OrderBy(r => r.AppliedAt);    // was db.Set<T>().IgnoreQueryFilters().AsNoTracking()
Assert.Equal(globex, (await Company.Where(c => c.Name == name).IgnoreQueryFilters().Single()).TenantId);
Assert.Equal(1, await Company.Count());                                             // X.Where(…) stays in the test's tenant
```

It comes from `Rask.Testing.Data`: the static `X.IgnoreQueryFilters()` is generated into the test project that
references the package — for the app's aggregates and a battery's (`QueuedMail`, `StoredFile`) alike — and the chained
form is the package's own, so the app's code has neither. An app crosses tenants with `X.Across("why")`.

### A state the aggregate would not make: `database.Arrange` / `database.ArrangeGone`

Some tests start from a state no operation leads to — a legacy row from before a rule, a user moved to another tenant,
a period closed under a note already written. `Rask.Testing.Data` writes it straight to the table, one statement each,
and hands back how many rows it wrote:

```csharp
await database.Arrange<Period>(p => p.Id == id, set => set.SetProperty(p => p.Closed, true));   // an UPDATE
await database.ArrangeGone<User>(u => u.Id == anna);                                              // a DELETE
```

- **Setup, never the write under test.** Every tenant's rows are matched and archived ones too (no query filter, and no refusal of a write to an archived row). No `LockedBy` is asked, `UpdatedAt` and `Version` stay as they
  were, no live page is told and nothing counts toward [`manyAggregates:`](#one-aggregate-per-transaction-dbrecord).
- **What the app does goes through the aggregate**: `X.UpdateWhere(…)` / `X.DeleteWhere(…)` and its entries keep all of
  the above. EF Core's own `ExecuteUpdateAsync`/`ExecuteDeleteAsync` in a test is
  [RASK187](diagnostics.md#rask187); `Arrange`/`ArrangeGone` are not, as their name says they are setup.
- It runs on `database.Context`, which reads what the database has afterwards: a row it tracks takes the arranged
  values on its next read.

### The form says what the domain says: `Test.FormShows`

One line per feature proves the reader is told a rule where they type it — the rule's own test proves the domain
refuses, this one that the form shows it:

```csharp
[Fact]
public Task A_part_of_no_litres_is_refused_on_the_form() =>
    Test.FormShows<Supply.RegisterRequest>(m => m.Parts[0].Quantity, 0m, Litres.TooLittle);

[Fact]
public Task The_km_end_comes_after_its_start_on_the_form() =>
    Test.FormShows<DeliveryNote.CreateRequest>(m => m.Km.End, value: 5, given: m => m.Km.Start = 10, KmRange.EndNotPastStart);
```

- **A real form.** The model is put in a `Form.Model(model)`, so the rules asked are the ones the page asks: the
  attributes, the validators found for the model, and the store's rules — on a form over
  [an entry's request](forms.md#an-entrys-request-and-uiformmodel) that is the entry's dry run, its `Saving()` among
  it, so it needs the test's database (`TestDatabase.Start`).
- **The value is put in, then the field is left** — its rules asked as a control's commit asks them — and, when that
  showed nothing of the kind, the form is **submitted**, so a rule over several fields counts too.
- **The path is reached as a form reaches it**: a row the list does not have yet is added (`m.Parts[1]` adds two), a
  sub-object nobody filled is made, and a number is converted to the field's type (`0` for a `decimal?`).
- **A value object is typed in, as the reader types it.** On a hand model that holds one as it is
  ([value objects on a form](forms-validation.md)), the value given is what the reader types — the primitive a value
  object of one value holds, or a member of one of several values — and it goes through the binding a control's goes
  through: made through the value object's `TryCreate`, its refusal said under the field, the property left as it was:

  ```csharp
  Test.FormShows<TankForm>(m => m.Size, 50, "Enter 100 or more.");              // TankCapacity? Size
  Test.FormShows<TankForm>(m => m.Start!.Quantity, 0m, TankOpening.AtLeastALitre); // TankOpening? Start
  Test.FormShows<TankRow>(m => m.Start.Value!.Quantity, 0m, TankOpening.AtLeastALitre); // Change<TankOpening?> Start
  ```

  A member of one of several values is typed into the form's draft of it, so a rule about the member is said under it
  and one about the whole under the property; `null` empties the field (a property that may not be empty says it is
  required).
- A model given as it is goes first: `Test.FormShows(model, m => m.Name, "", Texts.NameNeeded)`. For an update's or a
  step's form, start it the way the page does — `await Supply.UpdateRequest.Of(id)` reads it from the stored aggregate, at its
  version (and throws `NotFound` when nothing is stored under the id) — so a rule that reads what is stored is asked
  against it, and only the field under test changes. A `new Supply.UpdateRequest()` starts every field empty.
- The message not shown fails the test with a `FormAssertionException` that says what the field showed instead, what
  the top of the form showed, and why the store's rules could not be asked when they threw.
- A form over an entry with an `[Authorize]` asks its rules only for whoever may run it, so sign that user in first:
  `User.SignIn("admin", Role.Admin)`.

### Asserting a refusal: `Test.Refuses`

```csharp
Test.Refuses(() => KmRange.Create(10, 5, "Km")).At("Km.End");
(await Test.Refuses(() => Supply.Add(form))).At("Parts[2].Quantity");
(await Test.Refuses(() => Meter.Register(""))).Only("Number");
await Assert.ThrowsAsync<NotPaidYet>(() => Order.Ship(order, tracking));   // a step's own refusal: by its type
```

A refusal is any exception that names its fields — a failed rule, a value object's `Create`, a unique index (each an
`UnprocessableContent`), or a `Conflict`/`NotFound` a step throws, which is about the form as a whole. A step's own
refusal is asserted by its type with `Assert.ThrowsAsync<T>`; Rask's are `Stale`, `InUse` and `NotFound`. `.At(field)` asserts a failure under that field among any others, `.Only(field)` that every failure
is under that field alone, `.Whole()` that one is about the form as a whole; each hands back the same refusal, so
they chain, and `.Failures` holds them all. An operation that goes through, or throws anything else, fails with a
`RefusalAssertionException` saying what happened instead. A lambda that returns a `Task` is awaited; any other runs
as it is.

### Two at once: `Test.Concurrently`

```csharp
var version = supply.Version;                        // both forms were filled from the same version

(await Test.Concurrently(
    () => Supply.Update(id, version, details, partsA),
    () => Supply.Update(id, version, details, partsB))).Whole();   // one kept, the other refused as stale
```

`Test.Concurrently(first, second)` starts both at the same moment, each on a thread of its own and both in the test's
flow — so on the database the test started — and checks that **exactly one went through and the other was
refused**, handing back that refusal to assert on as `Test.Refuses` does. Both going through, both refused, any other
exception, or the two still running after 30 seconds (two operations waiting on each other) fails the test with a
`RefusalAssertionException` that says which. It is how a test proves a version check, a unique index, a
`ForUpdate()` read or a `Db.Lock` keeps two writers apart, on the SQLite in memory the tests run on.

### One aggregate per transaction: `Db.Record`

A `TestDatabase` runs at `OneAggregatePerTransaction = AggregatePolicy.Throw`: a `Db.Transaction` that writes a second
aggregate without `manyAggregates: "why"` fails the test with a `ManyAggregatesException` naming both
([the transaction boundary](domain.md#one-aggregate-per-transaction-manyaggregates)). To say outright that a feature is one aggregate's:

```csharp
using var saves = Db.Record();
await DeliveryNote.Write(note, 0);
saves.EachWroteOneAggregate();   // fails on a transaction that wrote more, reason or not
```

`saves.Transactions` holds every transaction that committed in the test's flow while the recording was open, each with
its `Aggregates` (`DeliveryNote 7`) and its `ManyAggregates` reason. A test that means to write several without a
reason sets the policy back in its `services:` — `s => s.Configure<RaskDataOptions>(o => o.OneAggregatePerTransaction = AggregatePolicy.Off)`.

### Asserting what was published: `Events.Fake()`

```csharp
using var events = Events.Fake();

await Driver.ChangeChips(driver.Id, chips);

events.Raised<DriverChipsChanged>().Once();
events.Raised<DriverChipsChanged>().Where(e => e.DriverId == driver.Id).Once();
events.Raised<DriverUpdated>().Where(e => e.Changed.Has(d => d.Chips)).Once();   // a lifecycle event
events.Raised<DriverRetired>().None();
var changed = events.Raised<DriverChipsChanged>().Only();   // the event itself; .All for every one

await Events.Deliver();   // now run their handlers — the durable ones too, here
```

It records every event handed to `Dispatcher.Publish` or an injected `IDispatcher` in the test's own flow —
and so the domain events an aggregate raises, which its save publishes once the change commits (with
`AddRaskCqrs()` registered, as a `RaskApp` has it). As with `Jobs.Fake()`, **nothing hears a recorded event**:
no handler, no subscription, no open page. `await events.Run()` publishes every recorded event for real, and
what its handlers publish in turn; a durable handler the outbox stored in the save's transaction stays the
outbox's to run (`Outbox.Fake()`). **`await Events.Deliver()`** runs every recorded event's handlers, its durable ones
included, inline — the way to test what a save sets off, end to end. While a fake is open every
[lifecycle event](domain.md#domain-events) a save makes is recorded, whether or not anything handles it.
`Published<T>()` is the older name of `Raised<T>()`. `.Twice()`, `.None()` and `.Exactly(n)` count as every fake does; a failed count names every event that was
published instead.

### A real database server, in CI

An app's tests run on **SQLite in memory**, and need no Docker and no database server on the machine: what the app
writes is neutral ([code written for one database](data.md#code-written-for-one-database)), and Rask's conformance
suite proves it behaves the same on SQL Server and PostgreSQL ([in Rask's CI, on Testcontainers](data.md#the-conformance-suite)).
A test of the database itself — a migration against the production engine, a schema another tool made — is the
exception, and it belongs in CI, where the pipeline provides the server (a Testcontainers fixture, or a database the
CI job owns). Name it with an environment variable that CI sets, and the tests run there and are **skipped** (not
failed) on a laptop, which never starts a container or a server for a test:

```csharp
[Fact]
public async Task An_invoice_number_is_never_handed_out_twice()
{
    await using var database = await TestDatabase.FromEnvironment<ShopContext>("SHOP_TEST_DB", (o, cs) => o.UseSqlServer(cs));
    var first = await Invoice.Issue(InvoiceDetails.Create("Acme", Clock.Today));
    var second = await Invoice.Issue(InvoiceDetails.Create("Acme", Clock.Today));

    Assert.NotEqual((await Invoice.Find(first))!.Number, (await Invoice.Find(second))!.Number);
}
```

```yaml
# The CI job — the connection string comes from wherever that pipeline's server is, never from a developer machine.
- run: dotnet test
  env:
    SHOP_TEST_DB: ${{ secrets.SHOP_TEST_DB }}
```

Without `SHOP_TEST_DB` the test reports *skipped — SHOP_TEST_DB is not set, so this test has no database to run on*
(xUnit v3's dynamic skip). With it, `database` is the same fixture `TestDatabase.Start` hands out — `Context`,
`Load<T>`, the model surface (`Product.Where(…)`) pointed at it — plus **`database.Factory`**, an
`IDbContextFactory<ShopContext>` over the same database for the code under test that takes one.

- **A database per test, by default.** The test gets the named database with a unique suffix (`Shop_3f9c…`; on
  SQLite, `shop-3f9c….db` beside the named file) — created, migrated (the app's migrations when it has any,
  otherwise its model), and dropped when `database` is disposed.
- **One standing database, shared.** `o => o.Shared = true` runs on the named database itself: it is migrated if it
  is behind and never created or dropped, and each test holds a lock file for as long as it runs, so test runs on
  one machine — in one process or in several — take turns at it. The default lock is one per connection string in
  the temporary directory; `o.LockFile = "/tmp/shop-test-db.lock"` names it, and since it is the lock `lockf` and
  `flock` take, another script that runs under `lockf /tmp/shop-test-db.lock …` (a reseed, a restore) and these
  tests wait for each other. **Never wrap the test run itself in that lock** (`lockf /tmp/shop-test-db.lock dotnet
  test …`): the test process takes the file on its own, so it would wait for its own parent until the timeout.
  Drop such a wrapper when the tests move to `Shared = true`.

```csharp
await using var database = await TestDatabase.FromEnvironment<ShopContext>(
    "SHOP_TEST_DB", (o, cs) => o.UseSqlServer(cs), o => (o.Shared, o.LockFile) = (true, "/tmp/shop-test-db.lock"));
```

Either way a process holds one at a time — a database started this way points the process-wide model surface, so a
second `FromEnvironment` waits until the first is disposed. (An in-memory `Start` binds the test's own flow instead,
which is why those run side by side.) The provider is the callback's: `(o, cs) => o.UseSqlite(cs)` works the same, which is
how Rask tests it.

## 1. Driving the app the way a person does

`Render` gives you one component and its handler ids. For a test about a **feature** — fill this in,
press that, see what it says — open the app at a URL instead. `Visit` **runs your app**: the test
project references it, and `Visit` boots its own `Program.cs` — its services, its settings, its pages — with a
database of its own for this test, then opens the URL through the real router, route guards included:

```csharp
[Fact]
public async Task An_admin_adds_a_product()
{
    await Accounts.Create<User>("ann@example.com", "a long passphrase", u => u.GrantRole(Role.Admin));
    var admin = await User.Where(u => u.Email == "ann@example.com").First();
    var page = Visit("/products/new").As(admin);

    await page.Type("Tea").Into("Name");
    await page.Pick("Green").From("Category");
    await page.Check("In stock");
    await page.Click("Save");           // what was typed, picked and ticked goes first, as in a browser

    page.Shows("Saved");
    page.IsAt("/products");
    Assert.Equal(1, await Product.Count());
}

[Fact]
public void A_visitor_is_sent_to_sign_in()
{
    var page = Visit("/products/new");

    page.IsAt("/login");
}
```

- **The app, as written.** Whatever `Program.cs` registers and configures is what the page gets; no service
  collection to build in the test. The app starts the way it does in production — pending migrations are
  applied — but opens no port.
- **A database per test.** Each visit gets fresh database files, so tests never see each other's rows and run
  side by side. The test's own reads and writes — `Accounts.Create(…)`, `await Product.Count()` — reach the same
  database the page does.
- **`.As(user)`** — visit signed in, as a row of your app's user table (or any `ClaimsPrincipal`), exactly
  as that user would be after signing in: `[Authorize]`, `Authorize(roles)` and `User.Current` all see them.
  Without it the visitor is signed out, and a guarded page sends them to `/login`; signed in without the role,
  they stay on the page and see *You do not have permission to view this page.* inside its layout, as the
  running app does.

A component library has no app to run; there `Visit(url, services)` routes over the services you pass.
The route guard checks `[Authorize]` there too, with ASP.NET's default policies (what `AddAuthorizationCore()`
registers) unless your services bring their own — so you hand in who is signed in and your fakes, nothing more.
It is also how a page whose path parameter is `required … { get; init; }` is tested: the router fills it from the
address, which markup cannot.

```csharp
var services = TestServiceProvider.With<IUserProvider>(signedIn);

var page = Visit("/orders/42", services);   // [Route("/orders/{Id}"), Authorize] … required OrderId Id { get; init; }

page.Shows("Order 42");
```

Nothing here names a handler id, a selector or a `data-testid`. A field is found by the text beside it —
its label, then its placeholder, then its `aria-label` — which is the same thing a person looks for, and
the reason a test written this way fails when the *screen* breaks rather than when the markup is
rearranged.

- **`page.Type(text).Into(field)`** / **`page.Pick(option).From(field)`** — type into an input, choose an
  option of a select by its visible text.
- **`page.Check(label)`** / **`page.Uncheck(label)`** — tick or clear a checkbox.
- **`await page.Click(text)`** — press the button or link with that text. `await page.Click("Delete").In("Tea")`
  narrows to one row, section or form when several say the same word.
- **`page.Shows(text)`** — asserts the text is on screen, **waiting** for work still in flight (up to
  `page.Patience`, 5 s) rather than failing on a race. `page.Shows("Saved").In("Toasts")` narrows it.
  **`await page.Settled()`** waits for the page's own reads to be in before the next step (see section 0).
  **`page.DoesNotShow(text)`** waits for it to go if it is still there.
- **`page.IsAt(path)`** — asserts where the app navigated to.

The handler-id API in section 0 is still there underneath, and the two mix freely: reach for
`page.HandlerId`/`page.Invoke` when what you are testing genuinely is the wiring.


**Referencing `Rask.Testing` boots nothing a test did not ask for.** On xUnit v3 every test gets its own app, but
it waits: only a call with nothing else to go on boots it — `Visit`, a battery's static (`Accounts.Create`,
`Jobs.Enqueue`), a read with no database configured. A lookup that has another answer (`Ambient.Services`, an
`IsOn` check) never does, and a test that sets up its own database never boots the app at all
([testing the domain](#testing-the-domain)).

**A test never reaches a database server it did not set up.** The app a test boots gets a SQLite database of its own in
a temp folder. An app whose `Rask:Database:Provider` is `sqlserver` or `postgres` is refused at its boot, before
anything opens a connection, with what to do instead: start the test's own database (`await using var database = await
TestDatabase.Start<AppDbContext>();`), record what it publishes with `using var events = Events.Fake();` (a published
event then boots nothing), or set `Rask__Database__Provider=sqlite` for the Test environment (`appsettings.Test.json`)
when the test means to visit the booted app.

**The fake clock is a `TimeProvider`.** Hand it to a type of the app's that takes one, and that type and `Clock.Now`
tell the same time, which `Advance` moves for both:

```csharp
using var clock = Clock.Fake(at: monday9am);
var lanes = new PumpLanes(clock);   // PumpLanes(TimeProvider time)

clock.Advance(2.Hours);             // lanes and Clock.Now both read monday 11:00
```

### Time and text, as the app keeps them

**The tests keep time and text as the app does.** An app's language, its zone and how its database keeps moments
([UTC or the wall clock](data.md#how-moments-are-stored-utc-or-the-wall-clock)) are the tests' too, though its
`Program.cs` never runs for them: Rask.Testing reads them as the test assembly loads — before theory data, a static
field or a fixture runs, on any test framework — and `TestDatabase.Start()` and the per-test hook again, as the app does —
`Rask:Cultures`, `Rask:TimeZone` and `Rask:StoredTimes` from the environment (`Rask__StoredTimes`, `Rask__Cultures__0`),
`appsettings.Test.json` and `appsettings.json` beside the tests (a test project that references the app gets its
appsettings.json copied there), under any constant the app's code overrides them with (`AddRask(culture: Culture.Hu,
timeZone: …, storedTimes: …)`, `c.Cultures`, `c.TimeZone`, `c.StoredTimes`; the build writes those into the app's
assembly). So a `Local` app's test database holds a moment as the wall clock of its zone, as its production database
does, and `Clock.Zone` is the app's zone, as on its pages; and a Hungarian app's test database orders and compares its
text in Hungarian, and a bare `OrderBy(x => x.Name)` over a list in the test does too — each test begins in the app's
culture (`RaskCulture.App`, the process's default as well), so a test never writes `TextOrder.In("hu")`. A host a test
boots (`Visit`) says the same. **No test project repeats the app's settings** — no `[ModuleInitializer]` calling
`AddRask(culture: …, timeZone: …)` again; delete one that does (`<RaskTestingAppSettings>false</RaskTestingAppSettings>`
turns the adoption off).

A test of the other mode says so for itself, until disposed — over a context type of its own, since EF Core builds one
model per context type for the whole run:

```csharp
using var utc = Test.StoredTimes(StoredTimes.Utc);              // or (StoredTimes.Local, budapest)
await using var database = await TestDatabase.Start<UtcShifts>();
```

**Signed in, with no session around the test.** `Current.UsePrincipal(principal)` is the signed-in principal until
it is disposed: `Current.Principal`, `Current.Claim`, `Current.IsInRole`, `User.Current` (found by its `NameIdentifier`) and
the tenant (its `rask:tenant` claim) all read it, the way they read a request's — no `IPrincipalSource` stub and no
`Db.UseScope` to hand-roll. `Current.UseUser(id)` and `Tenant.Use(id)` still win over it, as they do over a request's.

```csharp
using var signedIn = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity(
    [new Claim(ClaimTypes.NameIdentifier, ada.ToString()), new Claim(Tenant.ClaimType, acme.ToString())], "Test")));
```

### A flow across batteries

Each battery's static has a fake: `Mail.Fake()`, `Jobs.Fake()`, `Outbox.Fake()`, `Cache.Fake()`, `Files.Fake()`,
`Push.Fake()`. A fake records, sends nothing outside the test, and runs nothing until asked — so a test steps a
flow one stage at a time and stays deterministic:

```csharp
[Fact]
public async Task Placing_an_order_mails_the_customer_a_receipt()
{
    using var outbox = Outbox.Fake();
    using var jobs = Jobs.Fake();
    using var mail = Mail.Fake();
    var page = Visit("/orders/new").As(ann);

    await page.Type("Tea").Into("Item");
    await page.Click("Place order");
    await outbox.Run();   // the durable handlers of what was saved run
    await jobs.Run();     // the jobs they enqueued run, through their real handlers

    outbox.Stored<OrderPlaced>().Once();
    jobs.Enqueued<SendOrderReceipt>().Once();
    mail.Sent().To("ann@example.com").Once();
}
```

`Run()` executes each recorded piece of work as the tenant and user who started it, includes work a running
handler enqueues and delayed jobs (`.In`, `.At`), and lets a handler's exception out. `Outbox.Fake()` records
where the outbox is on; without it a durable handler already runs in line. A test with only a `TestDatabase` and no host runs
`jobs.Run()` (and an awaited `Jobs.Run(...)`) through the database's own services — the app such a test has — so the
job's handler, and what it saves, are the test's.

---

## 2. The test stack

Tests run on **xUnit v3** (`xunit.v3`; every `*.Tests` project is an executable, set once in
`tests/Directory.Build.props`). The `Rask.TestSupport` project (`tests/Rask.TestSupport/`) builds on
`Rask.Testing` and adds only what the shipped package deliberately doesn't have — helpers that call
`Assert` (the package is test-framework-agnostic and stays so), and helpers below the HTML +
handler-dispatch seam it covers. Attribute lookups over an HTML string are `MarkupAssert.Attr(html, name)`,
which compiles the same scanner `Rask.Testing`'s `Rendered.Attr` uses — there is one scanner.

- **`RenderHarness`** — `Render<T>(component, services)` begins a `LiveRenderContext`, resolves the
  component, and fires `NotifyParameters`; `EmptyServices()` builds an empty `IServiceProvider` for
  components that need no registrations. (`Render`'s default provider resolves *nothing*, by design,
  so the package takes no DI dependency — these are different tools, not duplicates.)
- **`MarkupAssert`** — the asserting/live-payload lookups: `RequireAttr`, `SessionId`,
  `FirstHandlerId(html)` and `FirstHandlerId(byte[] jsonPayload)`.
- **`Stubs`** — `StubComponent` (a live-render root that forwards to the component under test, which
  often can't itself be a root) and `ContextCapture` (captures the ambient `EditContext` during
  render so a test can assert against what a form/validator pushed).

The internal render entry points (`RenderAsLiveRoot`, `TryInvokeHandlerAsync`) are exposed to test
projects through `[InternalsVisibleTo]` on `Rask.Core` (`Rask.Core.Tests`, `Rask.Site.Tests`, the
validation test projects, …).

Each test class of `Rask.Core.Tests` that renders markup is a `partial class … : ComponentTest`, so tag entries (`Button`, `Div`), form entries (`Form`, `Input`) and the project's
own test components are all in scope unqualified.

### Rendering a component

For a standalone component, `ToHtml()` serializes it directly (no live context):

```csharp
Assert.Equal("<button></button>", Button.ToHtml());
```

For anything that needs a live context (event handlers, forms, DI services), wrap it in a
`StubComponent` and call `RenderAsLiveRoot()`:

```csharp
var view = new StubComponent(() => Button.OnClick(() => { })["x"]);
Assert.Equal("<button data-rask-on-click=\"h0\">x</button>", view.RenderAsLiveRoot());
```

`RenderAsLiveRoot(IServiceProvider)` takes a service provider when the component needs DI
(`RenderHarness.EmptyServices()`, or a project-specific builder like the site suite's
`TestServices.Default(...)` in `tests/Rask.Site.Tests/Infrastructure/`).

---

## 3. Unit-testing HTML output

A tag with behaviour of its own has a file in `tests/Rask.Core.Tests/Components/` (`InputTests.cs`,
`SelectTests.cs`), and the two cases worth writing first are the tag with nothing set and the tag with
everything set, which asserts the **exact attribute order**: `id`, `class`, `style`, `data-*`, then the
tag-specific attributes. Tests pin this with full-string equality, and a test is named as the sentence it
proves.

```csharp
[Fact]
public void Unset_props_render_empty_button_tags() =>
    Assert.Equal("<button></button>", Button.ToHtml());

[Fact]
public void Setting_every_prop_emits_the_base_attributes_before_the_tags_own() =>
    Assert.Equal(
        "<button id=\"go\" class=\"primary\" style=\"color:red\" data-test-id=\"primary\" disabled name=\"action\" type=\"submit\" value=\"save\"></button>",
        Button
            .Type(ButtonType.Submit)
            .Disabled()
            .Name("action")
            .Value("save")
            .Id("go")
            .Class("primary")
            .Style("color:red")
            .Data("test-id", "primary")
            .ToHtml());
```

Useful patterns from the suite:

- Boolean HTML attributes emit bare (`disabled`, not `disabled="true"`) when `true`, and are omitted
  when `false`/`null`.
- `Text` HTML-encodes (`Button["<click>"]` → `&lt;click&gt;`); `Raw(...)` emits verbatim.
- Elements are generated from MDN, so a new tag needs a test file only for behaviour written by hand
  (a typed binding, an event). Test files opt out of the `RASK014` "build it with the chain" analyzer with
  `#pragma warning disable RASK014` since they define their own `Component` subclasses.

---

## 4. Driving event handlers

Event handlers are registered against the live context at render time and surface as
`data-rask-on-*` attributes whose value is a handler id. To drive one in a test:

1. `RenderAsLiveRoot()` to get the HTML.
2. Pull the handler id with `MarkupAssert.Attr(html, "data-rask-on-click")` (or `-on-input`, `-on-change`,
   `-on-submit`, `-on-files`).
3. Invoke it with `view.TryInvokeHandlerAsync(id, jsonPayload)`, passing a `JsonElement` payload that
   mirrors what the client sends.

```csharp
var p = new Person { Name = "Ada", Age = 30 };
var view = new StubComponent(() => Form.Model(p)[Input.Bind(() => p.Name)]);
var html = view.RenderAsLiveRoot();

// A bound control writes through its `change` handler unless it says .Live() (then `-on-input`).
var changeId = MarkupAssert.Attr(html, "data-rask-on-change");
Assert.NotNull(changeId);

using var doc = JsonDocument.Parse("{\"value\":\"Bea\"}");
var ok = await view.TryInvokeHandlerAsync(changeId!, doc.RootElement);

Assert.True(ok);
Assert.Equal("Bea", p.Name);   // bound model was updated
```

Payload shapes by event:

- input / change → `{"value":"…"}`
- submit → `{"form":{"FieldName":"value", …}}`

`TryInvokeHandlerAsync` returns `false` when no handler matches the id — and, when the payload carries
the client's `"type"` field, when that event cannot feed the handler the id resolved to (an `"input"`
frame landing on a parameterless `OnClick`). A component reuses its own handler slots when it renders a
different set of handlers, so a frame that outlived its render could otherwise run whatever now occupies
one. A payload with no `"type"` — the
shape these examples use — makes no claim, so it dispatches on the id alone as before.

---

## 5. Forms and validation

Form tests follow the same render-then-invoke loop. A bound control's value arrives as a `change`, as it
does from a browser ahead of the next action; `page.Type(…).Into(…)` keeps it until the next `page.Click(…)`
for you. A kit control that draws its own list or grid — `Ui.Select.Listbox`, `Ui.Calendar`, a group — shows
the pick after `page.On(option).Click()` and writes the model with the next click on something of the page's,
so a test reads the model after its Save; `.Live()` on the control is for a test of what happens at the pick:

```csharp
[Fact]
public async Task Submit_InvalidModel_CallsOnInvalidSubmit_NotOnSubmit()
{
    var p = new Person { Name = "", Age = 0 };
    var validCalled = 0; var invalidCalled = 0;

    var view = new StubComponent(() => Form.Model(p)
        .OnSubmit(_ => validCalled++)
        .OnInvalidSubmit(_ => invalidCalled++)
        .Validate(m => string.IsNullOrEmpty(m.Name) ? ["Name required"] : [])[
        Input.Bind(() => p.Name), Input.Bind(() => p.Age)
    ]);
    var html = view.RenderAsLiveRoot();

    var submitId = MarkupAssert.Attr(html, "data-rask-on-submit");
    using var doc = JsonDocument.Parse("{\"form\":{\"Name\":\"\",\"Age\":\"0\"}}");
    await view.TryInvokeHandlerAsync(submitId!, doc.RootElement);

    Assert.Equal(0, validCalled);
    Assert.Equal(1, invalidCalled);
}
```

For validation state, capture the form's `EditContext` with `ContextCapture` and assert on its
messages / flags directly:

```csharp
var model = new SignupModel { Username = "ada" };
var ctx = new EditContext(model);
ctx.AddValidator(new RejectIfEqualsValidator("admin", "Already taken."));

var view = new StubComponent(() => Form.Model(model).Context(ctx)[Input.Bind(() => model.Username)]);
var html = view.RenderAsLiveRoot();

using var changeDoc = JsonDocument.Parse("{\"value\":\"admin\"}");
await view.TryInvokeHandlerAsync(MarkupAssert.Attr(html, "data-rask-on-change")!, changeDoc.RootElement);

var fid = new FieldIdentifier(model, "Username");
Assert.Equal(new[] { "Already taken." }, ctx.GetValidationMessages(fid));
```

For **async** flows, drive validation across the await boundary with a gated validator: invoke the
handler without awaiting it, assert `ctx.IsValidating(fid)` is `true` mid-flight, release the
validator, then await the dispatch task and assert it flips back to `false`. You can also call
`await ctx.Validate()` directly to exercise the pipeline without going through submit.

See `tests/Rask.Core.Tests/Forms/FormBindingTests.cs` and `AsyncFormBindingTests.cs` for the full
set. See [forms.md](forms.md) for the framework-side validation semantics.

### Page-level tests

A page is just a component rendered through the app root with a routed `RouteState` and the services
it needs, then asserted on the resulting HTML:

```csharp
var routeState = new RouteState { Path = "/" };
var html = new App().RenderAsLiveRoot(TestServices.Default(routeState: routeState));
Assert.Contains("Hello, world!", html);
```

That renders the root exactly as written — its body content, with no document around it. When the
assertion is about the *page* (the doctype, `<html lang>`, what landed in `<head>`), render the root
through `RenderDocument` instead, which composes the document the way a host does:

```csharp
var html = RenderDocument(App, TestServices.Default(routeState: routeState)).Html;
Assert.StartsWith("<!DOCTYPE html>", html);
```

`tests/Rask.Site.Tests/` shows page tests for routing, lifecycle, forms, uploads, and more.

---

## 6. Build & test commands

```bash
dotnet build
dotnet test                                                   # everything

dotnet test --filter "FullyQualifiedName!~Rask.Site.E2E"  # skip e2e (faster inner loop)
dotnet test --filter FullyQualifiedName~InputTests            # one class
```

### Coverage: leave out the generated files, not `[CompilerGenerated]`

Every source Rask's generators add to an app — the entries, requests, forms, read faces — is a file named `*.g.cs`, so
a coverage setting that leaves out generated code names those files:

```xml
<!-- coverage.runsettings (coverlet) -->
<ExcludeByFile>**/*.g.cs</ExcludeByFile>
<ExcludeByAttribute>GeneratedCodeAttribute,ExcludeFromCodeCoverageAttribute</ExcludeByAttribute>
```

Do **not** add `CompilerGeneratedAttribute`. The C# compiler marks the classes it writes for your own code with it: every
lambda body (the closure class), every `async` method's body (its state machine), every iterator. An opener's build
lambda — `public static Task<Supply> Create(SupplyNote note) => Create<Supply>(() => new Supply { Note = note });` — is
such a body, so excluding `CompilerGenerated` drops the line that actually makes the aggregate, along with every `async`
operation and every `Rules()` iterator, and the report shows the app as less tested than it is. Nothing in Rask can move
that code out of the compiler's classes; the setting is the fix.

---

## 7. When to reach for E2E

**The rule** (owner, 2026-12-10), for Rask and for apps:

1. **A new feature gets unit or in-process Ui/server tests by default** — the component rendered and driven
   in memory (§3–§5), the domain through its entries (`Testing the domain`), the host and its pages in process
   (§1). They run in seconds, in every shard, and the test-result cache skips them when nothing they read changed.
2. **Playwright E2E only for what needs a real browser:**
   - the JS runtime — the actual transports (WebSocket dispatch on Server; JSImport/JSExport on WASM) and
     `rask.js` / `rask.wasm.js` client behaviour (DOM diff application, scoped-asset delivery);
   - focus and keyboard (focus/IDL preservation on keyed reorders, focus traps, shortcuts);
   - WASM boot and the server↔WASM switch;
   - socket reconnect (after a drop, after sign-in; real auth handshakes such as the cookie redeem);
   - layout and visual parity (anything depending on real browser layout, e.g. `VirtualizeModel` scroll
     windowing; the Flux parity checks);
   - file upload;
   - plus **one critical journey per feature area** — the flow a person cannot do without, end to end
     (§8, "Journeys"); not one journey per feature.
3. **Anything that touches SQL keeps its provider tests** — SQLite in process, and SQL Server and PostgreSQL
   in the `providers` gate (`scripts/run-providers-local.sh`, "A real database server, in CI").

The Playwright suites (`tests/Rask.Site.E2E.Tests/` and the others) are heavy — each spins up a real host
and a browser, and they are the slowest gates of a train — so a browser test for something on neither list
is moved to an in-process test.

Everything else — rendering, attribute order, binding, validation, lifecycle ordering, event-handler
dispatch — is faster and more reliable as a unit test.

### Waiting for the page in browser tests

A browser test clicks, then asserts — and in between the page is settling: the click's event is on its way to the
app, its render is on its way back, a navigation is landing, a debounced field has not sent what was typed. Rask's
client runtime knows exactly when all of that is done, and says so on `<html>`: **`data-rask-busy`** is there while
the page is settling and gone once it has settled. The `Rask.Testing.Playwright` package waits for it:

```bash
dotnet add package Rask.Testing.Playwright
```

```csharp
using Rask.Testing;

await page.GotoAsync(baseUrl + "/orders");
await page.WaitForRask();                         // connected (Server) or booted (WASM)

await page.GetByRole(AriaRole.Button, new() { Name = "Ship" }).ClickAsync();
await page.WaitForRask();                         // the click answered and its render on the page

Assert.Equal("Shipped", await page.Locator("#status").TextContentAsync());
```

`WaitForRask(this IPage page, TimeSpan? timeout = null)` waits at most `timeout` (the page's default timeout when
null — Playwright's 30 seconds unless the test set it), and throws Playwright's `TimeoutException` when the page is
still settling then. `frame.WaitForRask()` does the same for a Rask app in an iframe. Laravel Dusk's
`waitForLivewire()` is the same idea.

The page is **busy** while any of these holds, on both hosts:

| Busy while… | Ends when… |
|---|---|
| a handler event (click, submit, key, change) has been sent | the render answering it is on the page (Server: its ack, then the render queue; WASM: the dispatch and the reads it started) |
| a navigation (a link, Back/Forward, `Go.To(…)`) is in flight | its page is on screen |
| a frame has arrived and is not applied | its render is on the page — a body held for its new stylesheet included |
| a live or debounced field has text not yet sent | it is sent (the next animation frame, or the pause) |
| a `.Confirm` yes waits for the page to catch up | the press is made again |
| the connection is opening, or re-opening after a drop (Server) | it is open — or the session has expired |
| the app is booting (WASM) | its first frame is on the page |
| the behaviour-hooks bundle is loading | it has run |

**Idle** is the moment nothing in that table holds. The mark goes on **in the same task** as the click or key that
caused it — Playwright's `ClickAsync` returns after the page's listeners ran — so a wait that starts after the click
never looks too early. It comes off a microtask after the last hold lets go, so one hold handing over to the next
(an ack to the render it answers) never shows as idle in between. Nothing is sent for it; while the page is idle
it costs nothing.

**What it does not cover.** The app's own timers, a `fetch` a script started, and a render the server *pushes* that
has not reached the browser yet: a push that arrives later is a busy period of its own. So a page that pushes a
render every second (a clock, a progress bar, a notification bell) still settles — each push is applied in the
task it arrives in — but a test that waits for a pushed value should assert it with Playwright's retrying
`Expect(...)`, not with `WaitForRask`. A field bound with plain `.Bind(…)` waits for the reader's next action by
design, so what is typed into it is not busy until that action is taken.

This replaces a hand-rolled "settled" helper — counting sent and acknowledged events, waiting for
`[aria-busy=true]` or a skeleton to go, and a "DOM quiet for 300 ms" window, which never settles on a live page and
settles too early on a slow one.

---

## 8. Testing an app end to end

`Visit` runs your app in the test process, without a browser. For the few things only a real browser and a
real server show — the page's stylesheet loading, the live connection staying open, a layout that fits a phone —
an app's E2E project runs the app **as a process of its own** and drives it with Playwright. `RaskSite<Program>`, in
the same `Rask.Testing.Playwright` package, is that host:

```bash
dotnet add package Rask.Testing.Playwright
```

```csharp
using Rask.Testing;

// One site for the whole test assembly: the app is started once, on first use, and ended after the last test.
[assembly: AssemblyFixture(typeof(RaskSite<Program>))]

public sealed class EveryPageTests(RaskSite<Program> site)
{
    public static TheoryData<string> Pages() => [.. RaskSite.Pages<Program>().Without("/logout")];

    [Theory]
    [MemberData(nameof(Pages))]
    public Task Every_page_opens_whole_for_a_visitor(string path) => site.Walk(path);

    [Theory]
    [MemberData(nameof(Pages))]
    public Task Every_page_opens_whole_for_the_administrator(string path) => site.Walk(path).As(site.Admin);
}
```

- **The app's own build, in a process of its own.** The test project references the app, so the app is built with
  the tests; `RaskSite<Program>` runs that build (`dotnet App.dll`) from the app's own folder — its
  `appsettings.json`, its `wwwroot` — on a free port, and waits until its health check (`/health` on a `RaskApp`)
  answers. Nothing runs in the test process, so what a test sees is what a deployment serves.
- **A database of its own.** The app runs with `ASPNETCORE_ENVIRONMENT=Testing` and its database and log store as
  SQLite files in the run's own folder (`site.Folder`), deleted when the site is disposed. Pending migrations are
  applied as the app starts. An app given a database of its own keeps it: a `Rask__ConnectionStrings__App` (or
  `…__Logs`) set in `site.Environment`, or already in the test process's environment (a CI runner's), is used as it
  is, and only a store named nowhere gets the SQLite file.
- **One browser.** Chromium is installed on first use and launched once; every page is a context of its own, so no
  cookie or storage reaches the next test, and the contexts a test opened are closed once it is over (before the next
  test of its collection opens one; the rest close with the browser) — no `CloseAsync` to remember. Every page
  resolves a relative URL against the app: `await page.GotoAsync("/orders")`. `await site.Context(state)` is a context
  of your own on the same terms — `site.Contexts`'s viewport and locale, started from a storage state Playwright wrote.
- **Signed in once.** `await site.SignedIn(site.Admin)` hands back a page signed in as the app's administrator — the
  first account, registered with the app's one-time token, through Rask.Auth's API where the app maps it (a
  WebAssembly app's host) and through the `/login` and `/register` pages `rask new` writes otherwise. Any other name
  is registered as an ordinary account. The first page for a name signs in; every later one starts from its cookies,
  once the app still answers them as signed in (Rask.Auth's `/api/auth/me` where it is mapped, otherwise the sign-in
  page, which `[Guest]` sends a signed-in reader away from) — a shared sign-in a test signed out is signed in again,
  so no test signs the others out. `await site.SignedIn(name, fresh: true)` signs in anew, a sign-in of that page's
  own, for a test that signs them out: the shared one is left as it was. `await site.SignedOut()` is a visitor's page.
- **`site.Walk(path)`** opens the page and fails — with every problem it found, and the last lines the app wrote — on
  an answer that is not a success (the not-found page, the forbidden one), a console or page error, a request to the
  app that failed or answered 400 or worse, a live connection opened twice or closed, the error overlay, and a page
  wider than a phone held upright (390 px; it names the element reaching furthest). `.As(name)` walks it signed in,
  and fails too when the page sends them to sign in (`site.SignInPage`, `/login`) — the sign-in did not hold.
- **`RaskSite.Pages<Program>()`** lists every page the app's route table opens without a value, in path order —
  the generated table, joined through its layouts the way the router joins them. A page that needs one
  (`/orders/{id}`) is left out; add it with a value: `.And("/orders/1")`. Leave out a page a walk must not open
  with `.Without("/logout")`.
- **`site.Watch(page)`** collects the same problems on a page a test drives itself: `var problems = site.Watch(page);`
  … `Assert.Empty(problems);`. `site.Log` is everything the app wrote; `site.Said("…")` asks whether it wrote a line.
  `site.HostLog = "artifacts/host.log"` also appends each line to that file as the app writes it, so a run cut short
  still leaves what the app said.

An app sets its site up in a class of its own — and, keeping stand-ins of its own (a mail catcher, a fake payment
provider), disposes them with the site by overriding `DisposeAsync`:

```csharp
[assembly: AssemblyFixture(typeof(Site))]

public sealed class Site : RaskSite<Program>
{
    private readonly FakeMailServer _mail = new();

    public Site()
    {
        Environment["Rask__ConnectionStrings__App"] = System.Environment.GetEnvironmentVariable("TA_TEST_DATABASE_URL");
        HostLog = Path.Combine("artifacts", "host.log");     // survives a run that is cut short
        Health = "/version";                                  // an app that maps its own health check
        Password = System.Environment.GetEnvironmentVariable("SMOKE_PASSWORD") ?? "";  // its test accounts' password
        Contexts.ViewportSize = new() { Width = 1600, Height = 1000 };
        Contexts.Locale = "hu-HU";
        SignIn = async (page, name) =>                        // an app that signs in its own way
        {
            await page.GotoAsync("/login");
            await page.GetByLabel("Felhasználónév").FillAsync(name);
            await page.GetByRole(AriaRole.Textbox, new() { Name = "Jelszó" }).FillAsync(Password);
            await page.GetByRole(AriaRole.Button, new() { Name = "Bejelentkezés" }).ClickAsync();
            await page.WaitForURLAsync(url => !new Uri(url).AbsolutePath.StartsWith("/login", StringComparison.Ordinal));
        };
    }

    public override async ValueTask DisposeAsync()
    {
        await _mail.DisposeAsync();
        await base.DisposeAsync();
    }
}
```

`Environment` is the app's environment over the test process's own; a `null` value removes a variable, and
`Rask__Section__Key` is the setting `Rask:Section:Key` — an app on SQL Server names its test database there (and
`Environment["ASPNETCORE_ENVIRONMENT"]` its hosting environment, `Testing` unless set). A test
that only reads the site runs side by side with others; xUnit's collections decide the rest, as before.

**Before** — every app wrote its own host fixture (one app's was 280 lines) and a hand-kept list of its pages:

```csharp
public sealed class Site : IAsyncLifetime
{
    public async ValueTask InitializeAsync()
    {
        Address = $"http://localhost:{FreePort()}";
        var app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Shop"));
        var host = Path.Combine(app, Path.GetRelativePath(/* … */), "Shop.dll");
        var start = new ProcessStartInfo("dotnet", [host]) { WorkingDirectory = app, /* redirects… */ };
        start.Environment["ASPNETCORE_URLS"] = Address;
        _host = Process.Start(start)!;
        _host.OutputDataReceived += (_, line) => Heard(line.Data, log);
        await Answering();                                    // poll /version for three minutes
        Microsoft.Playwright.Program.Main(["install", "chromium"]);
        _playwright = await Playwright.CreateAsync();
        Browser = await _playwright.Chromium.LaunchAsync();
    }

    public async Task<IPage> SignedIn(string username, IList<string>? problems = null) { /* storage-state cache, semaphore… */ }
    private async Task<IPage> NewPage(string? state, IList<string>? problems) { /* PageError, Response >= 400… */ }
    public async ValueTask DisposeAsync() { /* browser, playwright, Kill(entireProcessTree: true)… */ }
    private async Task Answering() { /* … */ }
    private static int FreePort() { /* … */ }
}

public static readonly string[] Pages = ["/home", "/orders", "/partners", /* … kept by hand */];
```

**After** — the site, the sign-in that is the app's own, and one line for the pages:

```csharp
public sealed class Site : RaskSite<Program>
{
    public Site() => SignIn = async (page, name) => { /* the app's sign-in form */ };
}

public static TheoryData<string> Pages() => [.. RaskSite.Pages<Program>()];

[Theory, MemberData(nameof(Pages))]
public Task Every_page_opens_whole(string path) => site.Walk(path).As("smoke-user");
```

`new RaskSite("path/to/App.dll")` runs an app the test project does not reference — a publish folder, a scaffold a
test just built — from that folder, or from `ContentRoot` when it is set.

### Journeys: one flow, named steps

A walk opens a page; a **journey** is a flow a person takes — sign the guestbook, find your row, leave — written as
named steps over one page. A page booting and a live connection opening cost seconds, so a flow pays them once: each
journey is a test class named `…JourneyTests`, of one `[Fact]`, which xUnit runs beside the others.

```csharp
using Rask.Testing;

public sealed class GuestbookJourneyTests(Site site) : IClassFixture<Site>
{
    [Fact]
    public async Task A_guest_signs_the_guestbook_and_leaves_it()
    {
        await using var journey = await site.Journey(nameof(GuestbookJourneyTests), site.Admin);
        var page = journey.Page;

        await journey.Step("signs it", async () =>
        {
            await page.GotoAsync(Routes.GuestsPage());           // the app's typed Routes, never a hand-written URL
            await page.Fill(("Name", "Ann"));
            await Listbox.Choose(page, "Colour", "Green");
            await Controls.Tick(page.GetByLabel("Agreed"));
            await page.Submit();
            await Controls.Said(page, "Ann signed in Green");
        });
        await journey.Step("leaves it", async () =>
        {
            await RowMenu.Choose(await page.RowOf("Ann"), "remove");
            await Controls.Answer(page);
        });

        Assert.DoesNotContain("Ann", await page.Rows(1));
    }
}
```

- **Navigate with the app's `Routes`, never hand URLs.** `page.GotoAsync(Routes.FuelingsPage(vehicle))` — a `RouteUrl`
  converts to the string Playwright takes, so a renamed or re-parameterised page fails to compile instead of 404ing
  in a run. (Rails: `visit fuelings_path`; Laravel Dusk: `visit(route('fuelings'))`.)
- **Read rows with `page.Rows`, never by waiting.** `await page.Rows(4)` waits until the page has settled and the
  table's skeleton rows are gone, then returns each data row's first four cells (`"Ann | Red | …"`); inside an open
  dialog or flyout it reads that dialog's table. `page.RowOf("Ann")` is the row holding the text. Never type Rask's
  skeleton markup (`data-rask-key^=ui-skeleton`) in an app's test: it is the kit's own business. (Capybara and Dusk
  work the same way: `have_selector`/`waitFor` retry until the page has it.)
- **One patience setting.** `site.Patience` (a `TimeSpan`, one minute by default) is the default timeout of every
  context the site opens, so every helper's wait and every Playwright call share it; no call carries
  `new() { Timeout = 60000 }`. (Capybara: `Capybara.default_max_wait_time`.) Set it once in the site class:
  `Patience = TimeSpan.FromSeconds(90);`.
- **A step stops the journey.** A step that throws, or in which one of the journey's pages meets a page error or an
  answer of 400 or worse, fails with a `JourneyException` naming the step; no later step runs. A step that expects
  a failed answer says so: `journey.Step("opens a gone order", …, problem => problem.StartsWith("404"))`.
- **Only a failure leaves anything.** A trace of every page is recorded throughout; a failed journey keeps it, with
  each page's screenshot and HTML and the console, under `TestResults/E2E/<journey>` at the repository's root — the
  folder a CI job uploads from a red run. A green one writes nothing.
- **More pages.** `await journey.Tab()` is a second tab of the same person; `await journey.Watch(await site.SignedIn("bob"))`
  joins another person's page. `Journey.Start(await site.Context(state), name)` starts one from a context of your own
  — signed in and with a tenant already chosen, say.

**Data through the app's own entries.** A journey's data is a state the app makes, written the way the app writes it
— no seed of raw rows. What every journey of a site needs goes in its `Arrange`, which `Start` runs once the app
answers and before any page opens; `Database<TContext>()` is the app's database as the app opens it (its appsettings
and environment: the SQLite file in `site.Folder` unless the site names another), its schema made from the model when
it has none, bound to the calling flow like `TestDatabase.Start`:

```csharp
public sealed class Site : RaskSite<Program>
{
    protected override async Task Arrange()
    {
        await using var database = await Database<ShopContext>();
        await Customer.Register("Ann", "ann@example.com");          // the app's own entries
        await Order.Place("A-1");
    }
}
```

A test that needs data of its own arranges it the same way inside the test (`await using var database = await site.Database<ShopContext>();`),
or through the page itself.

**The kit, driven as a person drives it** — each one waits for what it caused, so a step needs no sleeps:

| Call | Does |
|---|---|
| `await page.Settled()` | `WaitForRask`, then until no `[data-loading]`, `[aria-busy=true]` or loading skeleton is left (a list's pushed read), then for what that drew |
| `await page.Fill(("Name", "Ann"), ("City", "Leeds"))` | types into the form's fields by name — the open dialog's form when one is open |
| `await page.Submit()` | presses submit, waits until the server's answer to it is on the page (`WaitForRask`: a save that only redraws a line returns as soon as it is drawn) or, sooner, the form gave way (the address read off the page, so a move made before any wait listened counts; or its dialog closed), a field complained or a toast or alert spoke, then `Settled` |
| `await page.FormErrors()` | what the form's fields say is wrong |
| `await Listbox.Choose(scope, "Company", "Acme")` | a `Ui.Select` listbox by its exact label, else by the member it is bound to (`"CompanyId"` — a select in a form's row, a label with a badge): opened, searched when the option is not shown yet, chosen — again, when a render undid it. `ChooseExactly` for "Diesel", never "Diesel premium" |
| `await RowMenu.Choose(row, "edit")` | the row's menu that holds the item — its ⋯ (`Ui.RowActions`) or a `Ui.Dropdown` of the page's own, grouped or not — opened, and the item by key: `view`, `edit`, `remove`, or the page's own (`choose` finds `choose-17`) |
| `await Controls.Answer(page)` / `Answer(page, "No")` | the open `Ui.Confirm` (a row's delete, a `.Confirm(…)`) answered |
| `await Controls.Tick(box)` | a kit checkbox or radio ticked |
| `await Controls.Said(page, "Saved")` | waits until the text is shown — a toast, a callout |
| `await Controls.Download(page, press)` | the file the press hands the browser: `(Name, Bytes)` |
| `await page.Rows(2)`, `page.RowOf("Ann")`, `page.NextPage()` | waits for the table's skeleton rows to be gone, then reads the list (the open dialog's table when one is open), page after page: each row's first cells, or the row holding a text |
| `await page.AsPhone()`, `AsWide()`, `Resize(size)` | the page at 390 × 844, 1600 × 1000 or a size of your own, settled and its animations over |
| `await page.ScrollingSideways()`, `ScrollingSidewaysInDialog()`, `ScrollingNeedlessly()` | what scrolls though it need not — assert it empty |

What an app adds on top — its sign-in, choosing a tenant, a form only it has — stays in its own site class, built on
these.
