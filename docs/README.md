# Rask documentation

Guides and references for building with Rask, **the full-stack .NET web framework** — UI, data, auth,
background work, realtime and deploy, all in C#, for a team of one or fifty. **New to Rask?** Read
[Getting started](getting-started.md) start to finish — it goes from zero to a running, routed,
interactive app. **Ready to build something real?** The [**Tutorial**](tutorial/00-overview.md) takes you
from an empty folder to a deployed, database-backed product that uses every pillar. Want the philosophy
first? Read **[The One Person Framework](one-person-framework.md)**. Want the pitch and a quick demo?
See the project [README](../README.md). Already building? Keep the [**Cheat sheet**](cheatsheet.md) open
and reach for the [**Recipes**](recipes.md) when you need "how do I do X?".

## Start here

| Guide | What it covers |
|-------|----------------|
| [**The One Person Framework**](one-person-framework.md) | The philosophy: a whole product from one C# codebase on one server, SQLite-first — why it lets one developer ship alone and a team move as fast. |
| [**Tutorial: zero to deploy**](tutorial/00-overview.md) | Build the "Shop" app end to end — scaffold → first DB-backed feature → auth → jobs → email → cache → events → production SQLite → push → ops → deploy to one box. One chapter per pillar; you build the app as you go, starting from `rask new Shop`. |
| [**Cheat sheet**](cheatsheet.md) | The one page to keep open — every CLI command and flag, wiring one-liner (`AddRask…`), and code idiom, dense and scannable. |
| [**Recipes**](recipes.md) | Task-first "how do I do X?" — add a feature to an existing database, gate a page, run a job, cache a query, deploy an update — the command, the wiring line, and where to go deeper. |
| [Roadmap](roadmap.md) | The pillars — what's shipped (DB-backed jobs, outbox, mail, cache, file storage, subscriptions, multi-tenancy, full-text search), what's partial, and what's next. |

## Guides

| Guide | What it covers |
|-------|----------------|
| [Installing Rask](installation.md) | The one-line installer — what it puts where, every option, upgrading, uninstalling, and the manual path if you would rather not run a script from the internet. |
| [Getting started](getting-started.md) | Prerequisites, scaffold an app, a tour of the generated files, your first component, interactivity, routing, and troubleshooting. |
| [The `rask` CLI](cli.md) | The `Rask.Cli` .NET tool — the whole lifecycle: `rask new` (scaffold), `rask db` (migrations), `rask dev` (hot-reload run), `rask deploy` (bare box → live HTTPS site), `rask info`, `rask doctor`, `rask completion`. |
| [Best practices](best-practices.md) | Production patterns and common pitfalls across component design, state, forms, data access, security, accessibility, performance and testing — each linking to the deep dive. |
| [Building components](building-components.md) | How markup is written: naming a component and chaining onto it, the properties a component demands before it exists, bound versus controlled form controls, and what the IDE offers at each step. |
| [Building form controls](building-form-controls.md) | Author your own `IFormControl<T>`: two-way binding, per-field validation and a controlled mode, with a full example. |
| [Elements & the DSL](elements.md) | The primitives every component is built from: tag entries, universal attributes, the children indexer, `Text`/`Raw`, SVG, and the element catalog. |
| [Routing](routing.md) | `[Route]`, route/query params, nested routes, type-safe `Routes.*` URLs, `Go`, `RouteState`. |
| [Subscriptions](subscriptions.md) | Keeping a page current. `[Live(typeof(Order))]` on a query refetches it when anyone writes an order — no event, no record, no policy, and nothing in `Render`. For what is genuinely an event, `QueryClient.Subscribe<T>()` re-renders every subscribed page, narrowed by an `ISubscription<T>` record and its watch policy, over server-sent events from WebAssembly. `Dispatcher.Publish(…)` publishes with nothing injected. |
| [Composition](composition.md) | Children & fragments, callbacks (child→parent), context (provide/consume), built-in toasts (`Toast.Success("Saved")`), `VirtualizeModel`, drag-and-drop. |
| [Composition — callbacks & context](composition-callbacks-context.md) | `Callback` properties that re-render the owner, and values passed down with context instead of prop drilling. |
| [Composition — lists & more](composition-lists.md) | `Virtualize`, keyed lists, toasts, drag-and-drop and error boundaries. |
| [JS interop](js-interop.md) | Scoped CSS & TypeScript conventions (a `.js` sibling is RASK055), calling JS via `IJSRuntime`, element refs (`ElementRef<T>`), typed browser APIs, asset delivery. |
| [JS interop — runtime](js-interop-runtime.md) | Calling JavaScript through `IJSRuntime`, typed element refs, and wrapping a third-party library with TypeScript types. |
| [Web APIs from MDN](web-apis.md) | Every web API the browser ships, generated from MDN into C# (`Rask.Web`): `await Navigator.Clipboard.WriteText("hi")`, one round trip per await, kept objects as handles. |
| [Browser APIs](browser-apis.md) | The map of the typed Web-API wrappers and where `Rask.Web` takes over — shared vs WASM-only, declarative Web Share and gesture triggers on the server, the inject-from-ctor and push/`[JSInvokable]` subscription patterns. |
| [Browser APIs — reference & demos](browser-apis-reference.md) | Where each typed wrapper works (Server / WASM), then a runnable demo per API with the C# beside the result: storage, environment, location, sensors, observers, media, crypto and files. |
| [`IIndexedDb`](apis/indexeddb.md) | A large async key/value store for strings and bytes, on both hosts. |
| [`ISignaling`](apis/signaling.md) | The relay two peers trade an offer, an answer and their ICE candidates over (`AddRaskSignaling()` + `MapRaskSignaling()`). |
| [`IWebAuthn`](apis/webauthn.md) | Register and sign in with passkeys. |
| [`IWebRtc`](apis/webrtc.md) | Peer-to-peer data channels between two browsers, with batched delivery. |
| [📱 Mobile & PWA](pwa.md) | Build installable, offline mobile apps in C# (WASM): web app manifest, service worker, Web Push (MDN's `PushManager`), `rask new MyApp --template wasm`. |
| [AOT compilation](aot.md) | Opt-in full WASM AOT (`-p:RaskWasmAot=true`): the reflection-free binding registry, registering custom `IParsable` types, `InvokeAsync<T>` under AOT, and the continuous analyzer gate. |
| [Prerendering](prerendering.md) | Render a standalone WASM app's pages to real HTML at publish (`<RaskPrerender>true</RaskPrerender>`), so a crawler gets the page instead of the boot spinner: what is written, which routes are skipped and why, and why a route that throws is deliberately left out. |
| [Forms & validation](forms.md) | Two-way binding, `Form.Model(m)`/`EditContext`, inline `.Validate(…)` rules, radio & checkbox groups. |
| [Forms — validation](forms-validation.md) | Inline `.Validate(…)` on a field or the form, sync or async, with the rules kept in a value object; DataAnnotations and FluentValidation as alternatives; the validating indicator and first-error-wins. |
| [Forms — advanced](forms-advanced.md) | Nested models and collections, radio and checkbox groups, form state kept across a redeploy. |
| [Validation](validation.md) | The type side: which rule to write, and `[Required]`, `AbstractValidator<T>` and `IRequestValidator<T>` running in a form, on every dispatched request and at an HTTP endpoint, with nothing declared (the form side is [Forms — validation](forms-validation.md)). The off switch, validators that need services, and what a rejected request looks like on the wire. |
| [Live pages](render-modes.md) | How a Server page reaches the browser: every page live with a session of its own, waiting for async data before the first byte, cache headers, and setting a status or redirecting on load. |
| [Lifecycle](lifecycle.md) | `OnMount` / `OnUpdated` / `OnFirstRender` / `OnRendered` / `OnUnmount` — one hook per moment, cancellation, common gotchas. |
| [Authentication](authentication.md) | Accounts on your own `User`: sessions you can list and end, PBKDF2 or bcrypt, `Authorize`, route guards, OIDC (Keycloak / Auth0 / Cognito / Duende). |
| [Authentication — cookie](authentication-cookie.md) | Cookie login and sessions wired by hand, for the Server host and for a WebAssembly app backed by your own API. |
| [Authentication — providers](authentication-providers.md) | Sign in through Keycloak, Auth0, AWS Cognito or Duende IdentityServer over OpenID Connect, with Rask still owning the session cookie. |
| [Authentication — hardening](authentication-hardening.md) | The session trust model, CSRF, forwarded headers behind a proxy, Content-Security-Policy and a production checklist. |
| [Accessibility](accessibility.md) | Setting ARIA attributes, `Role`/`TabIndex`, and focus on any element; the `Img` alt-text analyzer (RASK023). |
| [Localization](localization.md) | Ship in more than one language: the visitor's culture negotiated per request, dates and numbers in their format, text from typed JSON catalogs (a missing key is a compile error), plural grammar per language, `<html lang>`/`dir`, and the WASM ICU opt-in. |
| [Testing](testing.md) | Unit-testing components with `Rask.Testing`, driving event handlers, when to reach for E2E. |
| [DevTools](devtools.md) | The in-page panel of a Debug build: every frame the page and the app exchange, and the component tree nested as on the page with each component's props (sensitive ones redacted at build time). On only in Development on this machine; nothing of it ships. |
| [Migrating from Blazor](migration-from-blazor.md) | Concept mapping, behavioural gotchas, and what stays the same. |
| [Upgrading Rask](upgrading.md) | What each release removed — CLI flags, CQRS and data types, `Ui.*` steps — and what replaces it. |
| [Building with AI assistants](ai-agents.md) | `llms.txt` and the published guide set that let AI tools scaffold and extend Rask apps. |

## The full-stack batteries (the back half)

The opinionated, DB-backed pillars that let a small team ship like a big one, and one developer ship alone —
each a thin, trim/AOT-safe package that rides the app's own database (SQLite by default). No Redis, no broker,
no second server. Walk through them in order
in the [Tutorial](tutorial/00-overview.md); the reference for each is here.

| Guide | What it covers |
|-------|----------------|
| [Domain modelling](domain.md) | **Start here for every write.** Aggregates, entities and one-line value objects (`record DriverName(string Value) : Text(Value, MaxLength: 200)`) carrying their own rules, typed ids, children held in one `HasMany<T>` and synced from a form's rows, operations as the aggregate's methods with a generated entry per method (`Supply.Update(id, version, …)`), typed refusals (`Conflict`, `Stale`, `InUse`), `Rules()`, `LockedBy`, domain events — one aggregate per transaction, no service layer — and testing it on SQLite in memory. |
| [Upgrading to the domain way](upgrading-to-domain.md) | Moving an existing app from `IDbContextFactory`, services and hand-written forms to aggregates, step by step: provider-neutral code (RASK177), tests on SQLite in memory, value objects and typed ids, operations, `Form.For`, events and `manyAggregates:`, a duplicate check before a unique index, data moved in C# — what the quick-fixes do and what is left by hand. |
| [Rask.Data — storage](data.md) | How the aggregates are read and stored: the generated read face (`Product.Where(…)`) with navigations inferred from the ids, the signed-in user with nothing injected (`Current.UserId`), mapping rules and `IRaskModel`, unique and covering indexes, text in the app's language (a bare `OrderBy`), `Db.Lock`, code that runs the same on SQLite, SQL Server and PostgreSQL (RASK177), migrations and choosing the database. |
| [Writing many rows](data-writes.md) | The writes over many rows of one aggregate — `UpdateWhere`/`DeleteWhere` (one statement), `UpdateEach`, `FindOrCreate`, `Import` (through the aggregate) — `BulkInsert`, a running number (`Numbered`), and moving stored rows when the schema or a rule changes (`b.Data`). |
| [Multi-tenancy](multi-tenancy.md) | One trait, `IBelongsTo<Tenant>`, partitions a table by tenant — a `TenantId` on the root, a query filter no read composes away, children read through their root — with the tenant taken from the signed-in user; `Tenant.Use`/`Tenant.Across` for explicit work, and what jobs, mail, the outbox, the cache, file storage and accounts do with it. |
| [Data access (EF Core)](data-access.md) | What sits under the domain: a context per read and per write in a long-lived session, an app's own `DbContext` wired with `AddRaskData<T>`, loading in the lifecycle, vertical slices with no service layer, lazy loading off, and the SQLite decimal gotcha. |
| [SQLite production pragmas](sqlite.md) | Production SQLite via `UseRaskSqlite` / `AddRaskSqlite` (standalone `Rask.SQLite`): WAL, `foreign_keys`, `busy_timeout` & friends applied on every connection open, STRICT tables, FTS5 full-text search and JSON path indexes through EF Core, the browser database (`Rask.SQLite.Browser`), plus Litestream backup. |
| [Full-text search](full-text-search.md) | `HasFullTextSearch` + `Search(text)`: ranked, word-aware, diacritic-insensitive search from LINQ, with highlighted matches — on SQLite FTS5, in the browser and on PostgreSQL (`tsvector` + GIN). |
| [CQRS](cqrs.md) | Source-generated, trim-safe queries / commands / events and pipeline behaviors via `AddRaskCqrs()` + `IDispatcher` (standalone `Rask.Cqrs`). |
| [HTTP APIs](api-endpoints.md) | Ordinary API controllers and minimal API endpoints, hosted properly and callable without a URL: `AddRaskApi()` + `MapRaskApi()` map them and answer 404 with a problem document under `/api` — where the catch-all used to render the app with a 200 — and `Rask.Api.Client` generates one typed client per controller straight from the declaration, so a route renamed on the server breaks the call site at compile time instead of at 404 time. For when someone other than your own browser code has to call you; [CQRS](cqrs.md) is the answer when nobody does. |
| [HTTP & files](http-and-files.md) | Fetching JSON with an injected `HttpClient`, uploads through a typed file picker, and downloads sent to the browser, on both hosts. |
| [A WebAssembly app on its host](spa.md) | The `wasm-hosted` template: a Rask WebAssembly app in `Client/`, built and published with the ASP.NET host that answers its API, and served by `MapRaskSpa()` (standalone `Rask.Spa.Hosting`) with cache headers that follow what the publish guarantees, precompressed files and a fallback that still 404s a missing asset. |
| [Tailwind CSS](tailwind.md) | Every project, no flag and no package: Tailwind v4 ships inside the host package and is compiled by `dotnet build` with no npm, no config file and no `node_modules` — it scans your C# string literals for class names, with Tailwind's standalone binary, fetched and verified by the build. |
| [Rask.Query](query.md) | The dispatcher wrapped in a cache for Rask components (standalone `Rask.Query`), reached through the static `QueryClient`: request dedup, staleness, background refetch, TanStack-shaped keys matched by prefix, commands (`Command<T>`) that invalidate what they change, and a `Rask.Data` write refreshing the queries about what it wrote. |
| [Background jobs](jobs.md) | Durable enqueued / delayed / recurring work on the app's own database via `AddRaskJobs<Ctx>()` + `IJobs` (standalone `Rask.Jobs`) — at-least-once, with backoff. |
| [Transactional email](mail.md) | Durable email queued on the app's own database via `AddRaskMail<Ctx>()` + `IMail` (standalone `Rask.Mail`) — delivered off the request thread over SMTP with backoff; bodies are Rask components. |
| [Cached fragments](cached-fragments.md) | `Cached.Name("sales").For(10.Minutes)[SalesSummary]` — a region's markup drawn once and served to later requests, keyed by tenant, user and culture plus `VaryByQuery`/`VaryByRoute`/`VaryByHeader`/`VaryBy`; `HybridCache` when registered; `CachedFragments.Forget(tag)`. |
| [Cache](cache.md) | A developer-facing cache on the app's own database via `AddRaskCache<Ctx>()` (standalone `Rask.Cache`) — standard `IDistributedCache` plus `Cache.Remember(key, load).For(10.Minutes)`, sliding and absolute expiry. |
| [File storage](file-storage.md) | Uploaded files kept on disk, in an S3-compatible bucket or in Azure Blob via `AddRaskStorage<Ctx>()` (standalone `Rask.Storage`) — a `StoredFile` row per file on the app's own database, content types sniffed from the bytes, public and temporary URLs, and downloads behind your own authorization check. |
| [Outbox](outbox.md) | Durable, crash-safe domain-event delivery via `AddRaskOutbox<Ctx>()` (standalone `Rask.Outbox`) — events committed in the same transaction as your data, delivered post-commit with retries. |
| [Web Push](webpush.md) | Server-sent Web Push from your backend via `AddRaskWebPush()` + `IWebPush` (standalone `Rask.WebPush`) — VAPID + aes128gcm, zero deps; the browser subscribes with MDN's `PushManager` from `Rask.Web`. |
| [Excel export](xlsx.md) | An `.xlsx` workbook from headings and rows via `Xlsx.Write(...)`, and read back via `Xlsx.Read(file)` with a cell by heading (standalone `Rask.Xlsx`, zero dependencies, server and browser) — bold frozen headings with a filter, fitted columns, amounts, days, folded rows, a `SUBTOTAL` total row; merged multi-row headings with `.HeadingsOn(3, 4)`. |
| [PDF](pdf.md) | A page or component to PDF via `await Pdf.From(Routes.X(...))` (standalone `Rask.Pdf`) — rendered on the server as its first GET, for the calling user after `[Authorize]`, drawn by a pinned headless Chrome the build fetches and the image carries; Flux report tables repeat their heading on every page, footer and page numbers, A4 portrait or landscape. |
| [Secrets](secrets.md) | Where an app's passwords and API keys live, how they reach the server, and what Rask deliberately doesn't do with them. |
| [Dashboard](dashboard.md) | A built-in operator dashboard at `/_rask` via `AddRaskDashboard<Ctx>()` (standalone `Rask.Dashboard`) — queue depth and dead letters for the outbox/jobs/mail, cache contents, a live log tail (plus searchable history with `Rask.Logging`), SQLite pragmas; fail-closed behind an authorization policy. |
| [UI kit](ui-kit.md) | Flux UI's components as typed Rask components (standalone `Rask.Ui`) — buttons, dialogs, menus, forms, calendars and the chrome the framework's own surfaces are drawn with. Its styles ship inside the package, so a consuming app needs no npm install and no Tailwind configuration. Every component live, with a reference of its steps: [the UI tab on rask.sh](https://rask.sh/ui/). |
| [Logging](logging.md) | A durable log store via `AddRaskLogging()` (standalone `Rask.Logging`) — the `ILogger` pipeline kept in a SQLite file of its own, or in a PostgreSQL or SQL Server app's own database, buffered off the request thread, with retention by age and row count and a searchable view in the dashboard. |
| [Observability](observability.md) | Structured logging, the `Rask.Server` meter and activity source, health checks — what to export and what the numbers mean. |
| [Configuration](configuration.md) | Every setting lives in `appsettings.json` under `Rask`: precedence, environment variables, value formats, every section and its options type, what stays in code, and migrating from the old keys. |
| [Database backups](database-backups.md) | One way to back up every Rask database: SQLite's file copy and Litestream, and SQL Server's full + log backups on the app's own schedule, sent off the box with a create-only SAS, restored to a moment beside the database and swapped in, verified, and taken and rehearsed before every deploy that migrates. |
| [Deployment](deployment.md) | Ship to a single box with `rask deploy`: Docker over SSH, a shared Caddy proxy for automatic HTTPS, zero-downtime blue-green swaps gated on `/health`, and bare-VPS setup. |
| [Scaling](scaling.md) | How far one box goes — measured, in sessions and in events per second — what survives a restart or a deploy, where the wall actually is, and what it takes to get past it. |

## Reference

| Reference | What it covers |
|-----------|----------------|
| [Diagnostics (RASK001–122)](diagnostics.md) | Every analyzer/generator diagnostic and build error, what triggers it, and how to fix it. |
| [Code analysis](code-analysis.md) | Analyzers, warnings-as-errors, and the per-PR adoption procedure. |
| [Public API style](api-style.md) | How every public name is chosen, and the gate that records the surface. |

## Contributing

| Doc | What it covers |
|-----|----------------|
| [Development workflow](development-workflow.md) | The format → warnings-as-errors → tests → benchmarks → docs → review gate, landing on `main`, CI, nightly, releases. |
| [Testing gaps](testing-gaps.md) | Coverage per package, what each test layer proves, the riskiest untested behaviours and the tests that would close them. |
| [Repo administration](repo-administration.md) | Branch protection, required checks, secrets, and the settings this repository expects. |

## Architecture

| Doc | What it covers |
|-----|----------------|
| [Live rendering & the diff codec](architecture/live-rendering.md) | How the render walk, frame stream, edit-op diff, keyed reconciliation, and the two transports (Server WS / WASM JSImport) work. |
| [Live rendering — the render walk & diff codec](architecture/live-rendering-codec.md) | How the render produces a frame stream alongside HTML, and how the diff codec turns two frame streams into a minimal edit-op list. |
| [Live rendering — cache, head & dispatch](architecture/live-rendering-runtime.md) | The per-session diff baseline, head/query-only navigations, handler ordering, and slow-connection affordances. |

---

The in-repo map for contributors is the [framework map](development-workflow.md#framework-map); AI assistants start at [AGENTS.md](../AGENTS.md). Every feature demo runs live at
[rask.sh/docs](https://rask.sh/docs), out of [`src/Rask.Site`](../src/Rask.Site) — one app, published
to the domain, so a demo you read here is the one you can click.
