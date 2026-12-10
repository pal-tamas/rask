# Live pages

How a Rask Server page reaches the browser, what it costs, and what you can say about the response.

Rask server-renders. The first `GET` returns a complete document — doctype, `<head>`, `<body>`, and every
event-handler id — and the client attaches to that markup rather than replacing it. There is no hydration
step: the ids in the served HTML *are* the event binding.

## Every page is live

There is nothing to choose. `RaskApp.Create(args).Run<App>()` is the whole of it, and every page a Rask Server app renders is live:

1. the `GET` creates the page's session and renders it;
2. the response carries the session id and the runtime script;
3. the browser connects, and every state change from then on streams to it as a minimal diff.

A page with no handler still gets a session, so a component that pushes from a timer or an event
subscription just works — there is no render-time guess about which pages need a connection, and so no
page that guessed wrong and went silently inert.

What that costs is bounded, not unlimited:

| Bound | Default | What it does |
|---|---|---|
| [`UnconnectedSessionGracePeriod`](configuration.md) | 10 s | A session whose browser never connects — a crawler, a bounced visit — is released after this. A real tab that connects later, starved on a busy machine, is rebuilt from the record its page carries rather than reloaded. |
| [`MaxSessions`](configuration.md#sizing-maxsessions-for-a-memory-budget) | set it for your memory budget | A `GET` that would exceed it is answered `503` instead of taking a session the box cannot hold. |

So `MaxSessions` bounds live sessions *and* recent page loads together. Size it against both — see
[Scaling](scaling.md).

## When WebSockets are blocked

The browser connects with a WebSocket. Some networks refuse one — a corporate proxy, a captive portal, a few
mobile operators — and a page that cannot connect is not a page, so the runtime falls back on its own to
plain HTTP: a Server-Sent Events stream carries the frames down, and the tab's own frames go up as `POST`s.
There is nothing to configure and nothing to turn off. It is the same protocol, the same session and the
same limits (`MaxInboundFrameBytes`, `MaxInboundFramesPerSecond`, `MaxPendingHandlers`, the grace period),
checked the same way — the host-only `Origin` check and the signed-in user, now on every request.

| Endpoint | What it carries |
|---|---|
| `GET /_rask/stream` | The server's frames, as an event stream, with a comment heartbeat every 15 s on a quiet page. |
| `POST /_rask/send` | The tab's frames, as a JSON array — whatever piled up while the previous `POST` was in flight. |
| `POST /_rask/leave` | Sent as the tab closes, so its session is freed now rather than after the grace period. |

Each names its session in the `Rask-Session` header, never in the path: the session id is what drives the
session, and a path is written down by the request log, every proxy on the way and the browser's history of
requests.

**When a tab switches.** It tries the socket first, and makes HTTP the candidate when the socket errors
before opening, has not opened within 5 seconds, or is cut off within 5 seconds of opening three times in a
row. It *remembers* HTTP — for that tab only, in `sessionStorage` — once an HTTP stream has actually opened
where the socket did not. A server that is simply mid-redeploy fails both, and a tab is never left on the
slower transport for that; a new tab tries the socket again.

**What it costs.** One request per batch of interactions instead of a frame on an open socket, and one
long-lived request per tab. Browsers allow only six HTTP/1.1 connections per origin, so a tab on the
fallback holds one of them for as long as it is open: serve over HTTP/2, which Kestrel does over TLS and
most proxies do by default.

**Proxies and compression.** A proxy that buffers the stream holds frames until it has "enough" of them,
which for a live page is for ever. Rask answers with `Cache-Control: no-cache, no-transform` and
`X-Accel-Buffering: no` (which nginx honours), and the heartbeat keeps a quiet stream inside the usual idle
timeouts — see [Deployment](deployment.md). `AddRaskSpaHost` never compresses `text/event-stream`; if you add
response compression yourself, exclude that type too.

## Render modes

WebAssembly is a render mode. One line in the app's project file says how its pages reach the browser, for the whole
app; `Program.cs` does not change:

```xml
<PropertyGroup>
  <RaskRender>auto</RaskRender>   <!-- server (the default) | wasm | auto | static -->
</PropertyGroup>
```

| Mode | First paint | After the runtime boots | The server holds |
|---|---|---|---|
| `server` | a live render | every change as a diff over the socket | a render session |
| `wasm` | server HTML without a session, the page's query data embedded | the page runs in the browser, data over the channel | a data session |
| `auto` | a live render | an in-place switch to WebAssembly once the page is idle, its state carried across | a render session, then a data session |
| `static` | publish-time HTML, or the shell | WebAssembly, data over the channel | data sessions only |

The page's code is the same in every mode. A read in a `Query(…)`, a write through an entry, a call on a service the
component was handed: in the browser each of these call sites is **frozen** — the browser sends the call and the values
it reads, and the server runs the original code. There is no hand-written API to keep a page working in the browser,
and no page that only works on the server.

With the browser modes comes a downgrade-only switch, `Rask:Render=server` in `appsettings.json`, which takes a deployed
app back to live server pages without a rebuild.

**Where it stands.** The server mode is the one that runs today. `wasm`, `auto` and `static` are being built; today
`<RaskRender>` decides how loud the readiness rules below are, so an app can get ready before it moves. A Rask app that
is a single-page browser app of its own — `rask new --template wasm`, or a `RaskApp` that serves one with `Serve()` — is
still the way to ship one now: see [serving a WebAssembly app](deployment.md#serving-a-webassembly-app).

### Server-only code

Some code cannot run in a browser at all, and the browser build leaves it out. Rask decides which, with no marking:

1. **A type from a server-only assembly:**

   | Assemblies | What they are |
   |---|---|
   | `Microsoft.EntityFrameworkCore*` | EF Core and its providers |
   | `Microsoft.Data.*`, `System.Data.SqlClient`, `Npgsql*` | the ADO.NET drivers |
   | `ClosedXML*`, `DocumentFormat.OpenXml*` | Office files (Rask's own `Rask.Xlsx` runs in the browser) |
   | `UglyToad.PdfPig*` | PdfPig, PDF reading |
   | `System.Net.Sockets`, `System.IO.Ports`, `System.Diagnostics.Process` | sockets, serial ports, processes |
   | `MailKit`, `MimeKit` | mail |
   | `Rask.Server`, `Rask.Pdf`, `Rask.Mail`, `Rask.SqlServer`, `Rask.Postgres`, `Rask.SQLite` (and its `.EntityFrameworkCore`, `.Litestream`, `.Snapshots`) | Rask's server-side packages |

   An entry ending in `*` covers every assembly whose name starts with it.
2. **A type of the app that reaches one** through its base type, an interface, an instance field or property, or a
   constructor parameter: `TaDomain : DbContext`, a service that holds an `IDbContextFactory<TaDomain>` or a `TcpClient`.
   A method's signature does not count — an aggregate's `Configure(EntityTypeBuilder<T>)` leaves it a browser type.
3. **A service a component is handed** — a class or interface of the app's own — is neither: the browser holds a
   stub, and every call on it runs on the server.

### Getting an app ready

The readiness rules report what in a component cannot move as written. They are an **Info** while `<RaskRender>` is
`server` or absent — in view, never in the way — and an **Error** under `wasm`, `auto` and `static`:

| Id | What | Fix |
|---|---|---|
| [RASK331](diagnostics.md#rask331) | a `DbContext` or `IDbContextFactory<T>` handed to a component — an **Error in every mode** | read through the read face in a `Query`, write through an entry or a service's method |
| [RASK332](diagnostics.md#rask332) | `Current.Service<T>()` of a server-only service in a component | take it as a constructor parameter (quick-fix) |
| [RASK333](diagnostics.md#rask333) | the service container (`IServiceProvider`) held or passed in a component | take what it resolves as constructor parameters |
| [RASK334](diagnostics.md#rask334) | a frozen lambda takes along a value with no wire shape | pass an id, a value, a record |
| [RASK335](diagnostics.md#rask335) | a frozen lambda takes along a delegate | pass the value the delegate would decide on; a local the lambda changes is fine, it is copied back |
| [RASK336](diagnostics.md#rask336) | under `auto`, a component field the in-place switch cannot carry | hold a value with a wire shape, or read it in a `Query` |
| [RASK337](diagnostics.md#rask337) | outside `server`, `Form.For(…)` or an aggregate's `Editor(…)` | a form over the entry's request: `Ui.Form.Model(request).OnSubmit(r => X.Entry(r))` |

[RASK260](diagnostics.md#rask260) — a read while `Render` renders, a service's own state included
(`board.StatusOf(id)` → a `Query(() => …).On<E>()`) — is an Error in every mode already.

`rask doctor --render auto` builds the app once in that mode and lists every finding as `file:line`, without touching
the project file ([`rask doctor`](cli.md#rask-doctor--check-before-you-hit-it)).

## The initial GET waits for your data

`OnMount` is fire-and-forget by design: the render walk starts it, keeps walking, and the continuation
paints later over the live connection. That is right once a connection exists, and wrong for the first
response — where "later" is after the bytes have already gone.

So a page like this would serve its placeholder as the first paint, and as the entire document every
crawler and cache ever saw:

```csharp
public sealed partial class Weather(IForecastService service) : Component
{
    private Forecast[]? _forecasts;

    protected override async Task OnMount() =>
        _forecasts = await service.GetForecasts();

    protected override Component? Render() =>
        _forecasts is null ? P["Loading…"] : Ul[_forecasts.Select(f => Li[f.Summary])];
}
```

The `GET` waits for that work, so the document carries the forecasts. Nothing in the component changes.

It renders in **waves**: render, wait for what that render started, render again. A wave is the right unit
because resolved data mounts new components, which start their own work — a page whose list loads and whose
rows then load is two waves, not one longer wait.

```jsonc
{ "Rask": { "Server": { "QuiescenceTimeout": "00:00:05" } } }   // default; "00:00:00" disables the wait
```

It is also an environment variable (`Rask__Server__QuiescenceTimeout=00:00:05`), and
`AddRask(configureServer: o => o.QuiescenceTimeout = 5.Seconds)` still works, running after the
section.

Blowing the budget is not an error. The page is served as it stands, and the load finishes over the live
connection. It does mean a slow page holds a request open for up to that long, so size it together with
`MaxSessions` — the two multiply.

**A page reached later, in place, is not waited for** — a link, Back, `Go()` sends the new page at once, and
its data follow in the next frame: see
[a page reached in place is sent at once](routing.md#a-page-reached-in-place-is-sent-at-once).

**Work you deliberately detach is not waited on.** A polling loop started with `_ = Loop()` returns
immediately from the hook, so the response goes out and the loop keeps pushing over the connection.

**Work blocked on JavaScript is not waited on either**, and cannot be. A JS call made during a render queues
onto a frame, and during the `GET` there is no client to send that frame to — so the awaiting task completes
once the browser has connected and never before. A hook that reads browser storage is exactly this shape:

```csharp
protected override async Task OnMount()
{
    var stored = await _protectedStorage.GetAsync<string>("token");   // needs the browser
    // …
}
```

The render stops waiting the moment it sees a queued JS call, and the page finishes over the connection.
Waiting would only have spent the whole budget on every page load.

### Queries

A query is waited for too. A component's `Query(…)` member starts its read where the render reads it rather
than in a lifecycle hook, so the render hands it over at that point — which means the `GET` waits for exactly
the queries that page actually displays:

```csharp
public sealed partial class Orders : Component
{
    private Query<List<OrderRead>> Open => Query(() => Order.Where(o => o.Status == OrderStatus.Open));

    protected override Component? Render() =>
        Open.IsLoading ? P["Loading…"] : Ul[Open.Data!.Select(o => Li[o.Number])];
}
```

That page serves its orders, not its spinner.

Only a query with **nothing to show** holds the response. One that still shows the previous key's rows has real
content to render, and its new rows land over the live connection.

A query belongs to its component, so every initial `GET` starts cold: keeping rows while a newer read runs only
arises inside a live session, never on a first paint.

## Caching

Every page carries `Cache-Control: no-store, no-cache, must-revalidate, private` and `Pragma: no-cache`.
The document holds a session id that belongs to one visit, so no cache — the browser's own back/forward cache
included — may keep it. Put public content that should be cached somewhere that renders without a session: a
[prerendered WebAssembly site](prerendering.md), or a plain ASP.NET endpoint.

## Saying what the response is

### Status codes

A path that falls through to the not-found page answers a real **404**, which tells caches, crawlers and uptime
checks that a missing page is missing.

`/products/9999` matches a real route, and the page's `await Product.Find(Id)` throws `NotFound` for an id no
row has: Rask then draws the not-found page in its place and answers **404** by itself
([a page that finds nothing](routing.md#not-found-and-auth-gating)). A page that draws its own "no such product" state
instead reads `FindOrDefault` and sets the status itself:

```csharp
public sealed partial class ProductPage(IPageResponse response, IProducts products) : Component
{
    public int Id { get; set; }

    private Product? _product;

    protected override async Task OnMount()
    {
        _product = await products.FindOrDefault(Id);
        if (_product is null)
        {
            response.SetStatus(404);
        }
    }

    protected override Component? Render() =>
        _product is null ? P["No such product."] : H1[_product.Name];
}
```

A faulted render still wins with `500` — a page that threw does not get to claim it succeeded. Setting `200` on
the not-found page is the supported way to express a deliberate soft-404.

`IPageResponse` is legal only during the initial server render (`Render`, `OnMount`). From an
event handler it **throws**: by then the response is long gone, and a silently dropped status is worse than a
crash you can see. On WASM it is a no-op — there is no response to shape — so a component calling it runs
unchanged on both hosts.

### Redirecting on load

Use `Go.To`, the same call you would make from a handler:

```csharp
protected override async Task OnMount()
{
    if (!_tenant.IsProvisioned)
    {
        Go.To("/onboarding");
    }
}
```

During the initial render the host turns that into a real **302**, before rendering a body at all — one
response instead of a whole page the client immediately navigates away from, and one a crawler and a cache both
understand where a client-side hop is neither. No session is left behind, and the redirect is `no-store`: one
computed from runtime state that a browser pinned would be unrecoverable without changing the URL.

Only same-site paths are accepted; anything else throws.

## See also

- [Lifecycle](lifecycle.md) — when `OnMount` runs and what the initial render waits for.
- [Routing](routing.md) — `[NotFound]`, `Go`, and [redirecting from a lifecycle hook](routing.md#redirecting-from-a-lifecycle-hook).
- [Scaling](scaling.md) and [Deployment](deployment.md) — session accounting and sticky routing in production.
- [Serving a WebAssembly app](deployment.md#serving-a-webassembly-app) — a browser app, served by a server that renders none of its pages.
- [Diagnostics](diagnostics.md#rask331) — the readiness rules, RASK331–RASK337.
