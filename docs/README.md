# Rask documentation

Guides for building with Rask, the full-stack .NET web framework — UI, data, auth, background work, realtime and
deploy, all in C#. They are published, with live demos, at [rask.sh/docs](https://rask.sh/docs/); this index is
the same list in the same order as the site's sidebar.

**Reading order:** [Install](installation.md), then [Getting started](getting-started.md), then the
[Tutorial](tutorial/00-overview.md) — a whole product, one pillar per chapter. After that, read the concept guide
for what you are building ([domain modelling](domain.md) for every write, [building components](building-components.md)
for the UI) and reach for the rest as reference. Keep the [cheat sheet](cheatsheet.md) open; [recipes](recipes.md)
answer "how do I do X?".

## Start here

| Guide | What it covers |
|---|---|
| [Installing Rask](installation.md) | Install the rask CLI with one curl or PowerShell command. It adds the .NET SDK, dotnet-ef and the wasm-tools workload under your home directory, no sudo. |
| [Getting started](getting-started.md) | Scaffold and run your first app, then write a C# component, handle events and add a route. Components render on the server over WebSocket or in WebAssembly. |
| [Philosophy: the One Person Framework](one-person-framework.md) | The philosophy behind Rask: one C# codebase on one server, SQLite-first data, built-in batteries and a one-command deploy, for one developer or a team. |
| [Building with AI assistants](ai-agents.md) | Point an AI coding assistant at llms.txt and the published guides so it scaffolds and extends C# apps following the framework's conventions and diagnostics. |
| [Migrating from Blazor](migration-from-blazor.md) | Map Blazor concepts to plain C# components: .razor to Render(), [Parameter] to properties, cascading values to Context, lifecycle, routing and forms. |
| [Recipes](recipes.md) | Task-first answers for an existing app: add a CRUD feature, relate entities, require login, run background work, send email, cache queries, deploy and test. |
| [Cheat sheet](cheatsheet.md) | One dense page of every rask CLI command and flag, a CRUD slice in one place, and the idioms for data, CQRS, jobs, mail, cache, outbox, auth and routing. |
| [Best practices](best-practices.md) | Patterns that keep a C# component app correct, secure and fast: keys and encoding, state and callbacks, forms, routing, JS interop, accessibility and testing. |
| [Upgrading Rask](upgrading.md) | Upgrade a Rask app across releases: every API a release removed, from CLI flags to Ui components, beside the call that replaces it today. |
| [Roadmap](roadmap.md) | What is shipped and what is next for the full-stack .NET web framework: UI hosts, CLI, CQRS, data, jobs, mail, cache, outbox and SQLite, plus known gaps. |

## Tutorial

| Guide | What it covers |
|---|---|
| [Ch 0 · Overview](tutorial/00-overview.md) | Build Shop, a .NET app, chapter by chapter: value objects, aggregates and forms over their operations, tests on SQLite, auth, jobs, email, events and deploy. |
| [Ch 1 · Scaffold](tutorial/01-scaffold.md) | Create the Shop project with rask new, run it, and tour what the server template generates: an ASP.NET Core app with SQLite, auth and batteries wired. |
| [Ch 2 · First feature](tutorial/02-first-feature.md) | Build a Products catalog the DDD way: value objects, an aggregate whose methods are its writes, forms over those methods, and tests on SQLite in memory. |
| [Ch 3 · Orders & auth](tutorial/03-orders-and-auth.md) | Add an Orders feature on the same DbContext and SQLite database, then lock down catalog edits with [Authorize] pages and the Authorize component in C#. |
| [Ch 4 · Background jobs](tutorial/04-background-jobs.md) | Move order processing off the request thread with a durable background job stored in SQLite: write a job and handler, enqueue it, and let it retry on failure. |
| [Ch 5 · Email](tutorial/05-email.md) | Email customers an order receipt whose body is a C# component. Mail is queued in SQLite and sent over SMTP by a background worker, triggered from a job. |
| [Ch 6 · Cache](tutorial/06-cache.md) | Cache the product list in a typed, SQLite-backed cache: write an accessor around Cache.Remember, read through it, and forget it when the catalog changes. |
| [Ch 7 · Outbox & events](tutorial/07-outbox-events.md) | Raise a domain event when an order is placed; each handler runs in memory, or durably through a transactional outbox that survives a crash. C# and EF Core. |
| [Ch 8 · Production SQLite](tutorial/08-production-sqlite.md) | Make one SQLite file production-safe for a .NET app: WAL, busy-timeout and foreign-key pragmas, scheduled snapshots and off-box backup with Litestream. |
| [Ch 9 · Push](tutorial/09-web-push.md) | Send Web Push from your own ASP.NET Core server with VAPID keys: the scaffolded wiring, subscribing a browser, and pushing from an outbox handler. |
| [Ch 10 · Watching it run](tutorial/10-ops.md) | Build an /ops page that reads each pillar's SQLite table to show outbox, job, mail and cache state, make it live, check pragmas, and meet the dashboard. |
| [Ch 11 · Deploy](tutorial/11-deploy.md) | Ship the app to one Linux server with rask deploy: an image built off the box, automatic Let's Encrypt HTTPS via Caddy, health-checked swaps, CI deploys. |

## Data

| Guide | What it covers |
|---|---|
| [An aggregate, all in one](aggregate.md) | One C# aggregate whole on EF Core: value objects, rules on every save, steps as one-transaction writes, a form, outbox events, read-face queries and a test. |
| [Domain modelling](domain.md) | Model a C# domain the DDD way on EF Core: one-line value objects that carry their rules, typed ids, and aggregate methods that are each one transaction. |
| [Upgrading to the domain way](upgrading-to-domain.md) | Move an EF Core app from DbContext services and hand-written forms to DDD aggregates, value objects and typed ids, with SQLite tests and checked data. |
| [Rask.Data — storage](data.md) | Query generated read faces with inferred joins, map aggregates to tables, and run one model, its indexes and text order on SQLite, SQL Server and PostgreSQL. |
| [Writing many rows](data-writes.md) | Update, delete, upsert and import many rows of an aggregate with its rules kept, load thousands with BulkInsert, and move stored rows in C# migrations. |
| [Data access](data-access.md) | How EF Core and SQLite sit under a C# domain: a context per read and write in a long-lived session, your own DbContext, lifecycle loading and SQLite decimals. |
| [Rask.Query](query.md) | Wrap the CQRS dispatcher in a TanStack Query-style cache for C# components: request dedup, staleness, background refetch, keys, invalidation and commands. |
| [CQRS](cqrs.md) | A source-generated CQRS mediator for .NET: dispatch queries, commands and events through IDispatcher with no reflection, plus pipeline behaviors. |
| [Production SQLite](sqlite.md) | Run SQLite as a production database with ADO.NET or EF Core: WAL pragmas, BEGIN IMMEDIATE retries, STRICT tables, FTS5 full-text search and Litestream backup. |
| [Database backups](database-backups.md) | Back up a .NET app's SQL Server without SQL Agent: full and log backups to Azure Blob with a create-only SAS, point-in-time restore, verification. |
| [Multi-tenancy](multi-tenancy.md) | Serve many customers from one C# app and one database: a table opts in to a tenant id, every query is filtered to the current tenant, and writes are stamped. |
| [Full-text search](full-text-search.md) | Add ranked full-text search to a C# app on its own database, SQLite FTS5 or PostgreSQL: declare the searched columns, query from EF Core, highlight the matches. |
| [Outbox](outbox.md) | Run event handlers crash-safely with a transactional outbox on your app's database: a durable handler commits with the data and runs at-least-once, no broker. |

## Auth

| Guide | What it covers |
|---|---|
| [Authentication](authentication.md) | Add passkeys and accounts to a C# app: WebAuthn verified on the BCL, sign-in pages you own, a session row per device, PBKDF2 or bcrypt, throttling. |
| [Auth — cookie](authentication-cookie.md) | Wire cookie-based login and sessions by hand, for the server-rendered WebSocket host and for a WebAssembly SPA backed by your own ASP.NET Core API. |
| [Auth — providers](authentication-providers.md) | Sign in through Keycloak, Auth0, AWS Cognito or Duende IdentityServer over OpenID Connect, with Rask still owning the session cookie. |
| [Auth — hardening](authentication-hardening.md) | Harden authentication for production: session trust model, CSRF protection, reverse proxy forwarded headers, Content-Security-Policy and a security checklist. |

## Backend services

| Guide | What it covers |
|---|---|
| [Background jobs](jobs.md) | Run .NET background jobs off the request thread, stored in your app's database with no Redis or broker: enqueued, delayed and recurring, retried with backoff. |
| [Transactional email](mail.md) | Send transactional email from .NET off the request thread: messages queue in your database, bodies are C# components, and a worker delivers over SMTP. |
| [Cache](cache.md) | A cache stored in your app's own database instead of Redis: it implements IDistributedCache and adds Cache.Remember(key, load).For(10.Minutes). |
| [File storage](file-storage.md) | Keep user uploads in .NET on disk, S3, R2 or Azure Blob with a row in your database: sniffed content types, size limits, public and signed temporary URLs. |
| [Excel export](xlsx.md) | Write an Excel .xlsx workbook from .NET and read one back by heading, with no library: frozen headings, filters, dates, merged two-row headings. |
| [PDF](pdf.md) | Print a page of your .NET app to PDF as its signed-in user sees it: rendered on the server, drawn by a pinned headless Chrome, headings on every page. |
| [HTTP APIs](api-endpoints.md) | Host ASP.NET Core controllers and minimal APIs, and get a typed HTTP client generated from them, with validation from [Required] and AbstractValidator rules. |
| [HTTP & files](http-and-files.md) | Fetch JSON with a dependency-injected HttpClient, accept uploads through a typed file picker, and send downloads to the browser, on server and WASM hosts. |

## Realtime

| Guide | What it covers |
|---|---|
| [Subscriptions](subscriptions.md) | Keep C# pages current: Live() refetches a query when anyone writes, and QueryClient.Subscribe pushes real events to every subscribed component. |
| [Web Push (server)](webpush.md) | Send Web Push notifications from an ASP.NET Core backend to subscribed browsers with your own VAPID keys, aes128gcm encryption and zero external dependencies. |
| [IWebRtc](apis/webrtc.md) | Connect two browsers peer-to-peer from C# with IWebRtc: WebRTC data channels with batched messages plus camera, microphone and screen streams. |
| [ISignaling](apis/signaling.md) | Relay WebRTC offers, answers and ICE candidates between browsers with ISignaling and a WebSocket relay on any ASP.NET host. Authentication is on by default. |

## Frontend

| Guide | What it covers |
|---|---|
| [Building components](building-components.md) | Learn how C# markup chains work: required steps come first, bound versus controlled form controls, callbacks, your own components, and lists of components. |
| [Elements & the DSL](elements.md) | Reference for HTML in C#: Text, Raw and Doctype primitives, a typed entry for every HTML and SVG element, universal attributes and the children indexer. |
| [Routing](routing.md) | Declare routes with [Route] and navigate with source-generated, type-safe URLs. Covers route and query parameters, nested layouts, Go.To and Go.With. |
| [Composition](composition.md) | How C# components compose: children and fragments through the indexer, static vs stateless vs stateful components, and hosting components built at runtime. |
| [Composition — callbacks & context](composition-callbacks-context.md) | Send events from a child component to its parent with Callback properties that re-render the owner, and pass values down with context, not prop drilling. |
| [Composition — lists & more](composition-lists.md) | Render windowed lists with Virtualize, keep list identity with keys, and add toast messages, drag-and-drop and error boundaries to C# web components. |
| [Lifecycle](lifecycle.md) | The lifecycle hooks a component can override, their order and sync vs async rules, plus disposal, cancellation tied to component lifetime and hosted services. |
| [Cached fragments](cached-fragments.md) | Keep the markup of an expensive part of a page — a dashboard, a long option list — and serve it to later requests, keyed per tenant, user and culture. |
| [Live pages](render-modes.md) | Server-rendered HTML with no hydration, a live session per page over a WebSocket or an automatic HTTP fallback, async data, status codes and redirects. |
| [Forms & validation](forms.md) | Bind a form to an aggregate's operation with Form.For: its fields are the parameters, checked by their value objects and Refuse as typed. Two-way binding too. |
| [Forms — validation](forms-validation.md) | Validate a form with inline rules on a field or the form, sync or async, or with DataAnnotations. A database unique-constraint error shows under its field. |
| [Forms — advanced](forms-advanced.md) | Bind and validate nested models and collections, build radio and checkbox groups, keep form state across a redeploy, and write your own form controls in C#. |
| [Validation](validation.md) | Built-in .NET validation: inline rules in a form, and DataAnnotations or FluentValidation rules that run again on the server before a request is handled. |
| [JavaScript interop](js-interop.md) | Ship component-scoped CSS and TypeScript with C# components, call the script's exports as typed C# methods, and see how the assets are compiled and cached. |
| [JS interop — runtime](js-interop-runtime.md) | Call JavaScript from C# with an injected IJSRuntime, use typed browser APIs and element refs, and wrap a third-party JavaScript library with TypeScript types. |
| [WebAssembly app on its host](spa.md) | Host a Rask WebAssembly app on the ASP.NET Core server that answers its API: one publish ships both, MapRaskSpa() serves the bundle cached and pre-compressed. |
| [Tailwind CSS](tailwind.md) | Compile Tailwind CSS with dotnet build: no package.json, node_modules or PostCSS. The build scans your C# for classes, with knobs and fixes. |
| [UI kit](ui-kit.md) | Flux UI's components as typed C# components, no npm or Tailwind config: accessible menus, modals, a sortable paged table, a sidebar layout, dark mode. |
| [Accessibility](accessibility.md) | Set ARIA attributes, roles, tab order and language on any element, trap focus in overlays, and catch missing image alt text with a compile-time analyzer. |
| [Localization](localization.md) | Ship an app in several languages: how the visitor's culture is chosen, translating text with placeholders and plurals, right-to-left layouts and WASM ICU. |

## Deploy & operate

| Guide | What it covers |
|---|---|
| [The rask CLI](cli.md) | Reference for the rask .NET tool: rask new to scaffold projects, rask dev for hot reload, rask db for EF Core migrations and backups, rask deploy over SSH. |
| [Deployment](deployment.md) | Ship a .NET app to a single VPS with rask deploy: host setup, images built off the box, automatic HTTPS, CI-gated GitHub Actions and backups. |
| [Scaling](scaling.md) | How far one server goes: measured live sessions per GiB, what survives a restart, the single SQLite writer as the real wall, and running more instances. |
| [Secrets](secrets.md) | Keep secrets out of source control: put them in .env.production, deploy with rask deploy --env-file, read them via IConfiguration, and know the limits. |
| [Configuration](configuration.md) | Configure every Rask package from appsettings.json: the Rask section each one reads, overriding it with environment variables or code, and startup validation. |
| [Dashboard](dashboard.md) | The operator dashboard a server app ships with, over your own database: outbox, job and mail queues, dead letters, cache, live logs, backups and SQLite status. |
| [Logging](logging.md) | Store application logs in a SQLite file through a standard ILoggerProvider, with batched background writes, retention by age and row count, and scopes. |
| [Observability](observability.md) | Monitor a .NET web app in production with structured logging, Meter metrics, ActivitySource tracing and health checks, ready to export via OpenTelemetry. |

## Browser & devices

| Guide | What it covers |
|---|---|
| [Web APIs from MDN](web-apis.md) | Every web API the browser ships, generated from MDN into C#: Navigator, Window, Document, localStorage by MDN's names, one round trip per await. |
| [Browser APIs](browser-apis.md) | Call browser Web APIs from C#: MDN's surface in Rask.Web, typed wrappers, Web Share and gesture triggers on the server host, subscriptions into C#. |
| [Browser APIs — reference & demos](browser-apis-reference.md) | Which browser API wrapper works on the server host and on WebAssembly, then runnable demos with C# beside the result: storage, sensors, media, crypto and files. |
| [Mobile & PWA](pwa.md) | Turn a C# WebAssembly app into an installable Progressive Web App: web app manifest, offline service worker, background sync, push notifications, device APIs. |
| [IIndexedDb](apis/indexeddb.md) | Store strings and byte arrays in IndexedDB from C# through an async key/value store. Works on Server and WebAssembly; bytes are kept as a real Uint8Array. |
| [IWebAuthn](apis/webauthn.md) | Register and sign in users with passkeys from C# through IWebAuthn, a typed Web Authentication API (WebAuthn) wrapper for Server and WebAssembly hosts. |

## Advanced

| Guide | What it covers |
|---|---|
| [Testing](testing.md) | Test aggregates on SQLite in memory, a database per test, with Test.Refuses and Test.FormShows; render C# components to HTML and drive handlers. |
| [DevTools](devtools.md) | Inspect a running C# web app from inside the page: wire traffic, the component tree with props, what rendered and why, interaction timings and errors. |
| [Building form controls](building-form-controls.md) | Build your own C# form control by implementing IFormControl<T>. Get two-way binding, per-field validation and a controlled mode, shown with a full example. |
| [AOT compilation](aot.md) | Publish a .NET WebAssembly app AOT-compiled with one MSBuild property. Covers mixed mode, custom IParsable registration, JSON source generation and limits. |
| [Prerendering](prerendering.md) | Render each route of a .NET WebAssembly app to HTML at publish time, so crawlers see content, not a spinner. Also writes sitemap.xml and robots.txt. |
| [Code analysis](code-analysis.md) | How Rask builds with .NET analyzers and warnings as errors, how an app opts into a strict gate with RaskStrict, and the SOLID and Clean Code standard. |
| [Public API style](api-style.md) | The naming rules every public API in the framework follows: short nouns, BCL verbs, no Async suffix, an ambient token, no bare bool, and the RS0016/RS0017 gate. |
| [Diagnostics](diagnostics.md) | Every RASK compile-time diagnostic from the source generators and analyzers: what triggers it, its severity, how to fix it, and which ship an IDE quick-fix. |

## Contributing & internals

| Guide | What it covers |
|---|---|
| [Development workflow](development-workflow.md) | How changes to the framework are built, tested and shipped: warnings-as-errors builds, CI gates on every push, MinVer tags and NuGet releases. |
| [Testing gaps](testing-gaps.md) | Where the framework's own tests are thin: coverage per package, what each test layer proves, the riskiest untested behaviours and the tests that close them. |
| [Repo administration](repo-administration.md) | The GitHub settings behind the repository: branch protection on main, required code owner review, why no status checks are required, and workflow secrets. |
| [Live-rendering internals](architecture/live-rendering.md) | How one C# component tree stays live after first paint: a shared render and diff pipeline, sent over a WebSocket on ASP.NET Core or JSImport on WebAssembly. |
| [Live rendering — walk & codec](architecture/live-rendering-codec.md) | How a render emits HTML and a frame stream together, how FrameDiffer turns two renders into minimal edit ops, the JSON wire format, and LIS-based keyed moves. |
| [Live rendering — cache & dispatch](architecture/live-rendering-runtime.md) | Inside a live session: the two-buffer diff baseline, head and query-only navigations, handler ordering on WebSocket and WASM, and slow-connection indicators. |

---

Every guide is also a page on [rask.sh/docs](https://rask.sh/docs/), built from [`src/Rask.Site`](../src/Rask.Site) —
one app, so a demo you read here is one you can click. Contributors start at [AGENTS.md](../AGENTS.md).
