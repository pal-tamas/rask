<!-- Written by scripts/docs/readme.cs from the site's identity, the Introduction and the Counter that compiles (tests/Rask.Ui.Sample/CounterPage.cs). Edit those. -->
# Rask

Rask is the full-stack .NET web framework: UI, data, auth, background jobs, realtime and deploy in one C# codebase, for a team of one or fifty.

Components are plain C# classes that return a tree of HTML from `Render()`: state is a field, and an event handler is a delegate.

```csharp
[Route("/counter")]
public sealed partial class Counter : Component
{
    private int _count;

    protected override Component? Render() =>
        Button.OnClick(() => _count++)[$"Current count: {_count}"];
}
```

Every guide shows an example that compiles, the rule and the common mistake. New here? Getting started takes ten minutes, and the tutorial builds a whole shop.

```bash
curl -sSL https://rask.sh/rask.sh | sh
rask new MyApp
cd MyApp && rask dev
```

## The install

Nothing preinstalled: the installer brings the .NET SDK with it, under `$HOME`, with no `sudo`. On Windows it is `irm https://rask.sh/rask.ps1 | iex`. Add `--template wasm` to `rask new` for a standalone browser app. Accounts and cookie sign-in are already on.

## Guides

- [Installation](https://rask.sh/docs/installation/)
- [Getting started](https://rask.sh/docs/getting-started/)
- [Building with an AI assistant](https://rask.sh/docs/ai-agents/)
- [The tutorial: a whole shop](https://rask.sh/docs/00-overview/)

The rest, by subject:

- [Data](https://rask.sh/docs/domain/)
- [Auth](https://rask.sh/docs/authentication/)
- [Backend services](https://rask.sh/docs/jobs/)
- [Realtime](https://rask.sh/docs/webpush/)
- [Frontend](https://rask.sh/docs/building-components/)
- [Forms](https://rask.sh/docs/forms/)
- [Languages](https://rask.sh/docs/localization/)
- [Command line](https://rask.sh/docs/cli/)
- [Deploy & operate](https://rask.sh/docs/deployment/)
- [Testing](https://rask.sh/docs/testing/)
- [Browser & devices](https://rask.sh/docs/wasm/)
- [Advanced](https://rask.sh/docs/code-analysis/)

[All guides](https://rask.sh/docs/)

## Packages

- [`Rask.Auth`](https://rask.sh/docs/authentication-providers/): Register, sign in and sign out for a Rask app, on by default.
- [`Rask.Auth.Client`](https://rask.sh/docs/): The browser half of Rask.Auth.
- [`Rask.Cache`](https://rask.sh/docs/cache/): A developer-facing cache for a Rask app, stored in its own database — no broker, no Redis.
- [`Rask.Cli`](https://rask.sh/docs/installation/): The `rask` .NET tool: a productivity front-door for the Rask framework.
- [`Rask`](https://rask.sh/docs/value-objects/): The core of Rask, a full-stack .NET web framework: C# components and the element chain, routing, forms, the typed browser APIs and scoped CSS/TypeScript, with the source generators and build integration that make them work.
- [`Rask.Dashboard`](https://rask.sh/docs/dashboard/): A built-in operator dashboard for the Rask One Person Framework batteries.
- [`Rask.Data`](https://rask.sh/docs/domain/): A .NET data layer for Entity Framework Core apps where you declare DDD aggregates and nothing else: no DbContext class, no DbSet property, no IEntityTypeConfiguration, no registration, and no IDbContextFactory injected to read a row.
- [`Rask.DevTools`](https://rask.sh/docs/devtools/): Debug-only developer tools for Rask apps on ASP.NET Core and .NET WebAssembly.
- [`Rask.Jobs`](https://rask.sh/docs/jobs/): Durable background jobs for a Rask app, stored in its own database — no broker, no Redis.
- [`Rask.Logging`](https://rask.sh/docs/logging/): A durable, queryable log store for ASP.NET Core apps built with Rask — kept in a SQLite file of its own, or in the application's PostgreSQL or SQL Server database through EF Core, with no agent and no hosted log service.
- [`Rask.Mail`](https://rask.sh/docs/mail/): Durable transactional email for a Rask app, queued on its own database — no broker, no Redis.
- [`Rask.Old`](https://rask.sh/docs/): The Rask component kit: the chrome, controls, data display and overlays the framework's own surfaces are built from — shell, top bar, breadcrumb switcher, tab bar, buttons, search, status dots, metric rows, detail lists, code blocks, sheets and toasts.
- [`Rask.Outbox`](https://rask.sh/docs/): A transactional outbox for .NET on your app's own database (no broker, no Redis): give a domain-event handler `IDurableHandler<T>` and its row is written to an `OutboxMessage` table in the **same transaction** as the change that raised the event, so it is never lost and never fires for a rolled-back change.
- [`Rask.Pdf`](https://rask.sh/docs/pdf/): A PDF of a Rask page or component, as the calling user sees it: await Pdf.From(Routes.Report(id)).
- [`Rask.Postgres`](https://rask.sh/docs/): PostgreSQL for .NET apps on Entity Framework Core: `UseRaskPostgres(...)` is a drop-in replacement for `UseNpgsql` that applies the production session settings (`statement_timeout`, `lock_timeout`, `idle_in_transaction_session_timeout`) to every connection the context opens and turns on Npgsql's transient-failure retrying.
- [`Rask.SQLite`](https://rask.sh/docs/sqlite-raw/): Applies a tuned production SQLite pragma set — WAL journal, `synchronous=NORMAL`, `foreign_keys=ON`, a `busy_timeout`, a shared `mmap_size` and a capped `journal_size_limit` — to every SQLite connection, so a .NET app gets correct, concurrent, production-ready SQLite by default instead of the locking-prone stock configuration.
- [`Rask.SQLite.EntityFrameworkCore`](https://rask.sh/docs/sqlite/): The Entity Framework Core integration for Rask.SQLite: `UseRaskSqlite(...)`, a drop-in replacement for `UseSqlite` that also registers a `ConnectionOpened` interceptor applying the production pragma set (WAL, `synchronous=NORMAL`, `foreign_keys=ON`, a `busy_timeout`, `mmap_size`, `journal_size_limit`) to every connection the context opens, and full-text search on SQLite FTS5 for Rask.Data's `HasFullTextSearch` — migrations create the index and its sync triggers, and `Search(text)` translates to a ranked query; `UseRaskFullTextSearch()` adds that search alone to a plain `UseSqlite`, such as a browser app's; and JSON path indexes for Rask.Data's `HasJsonIndex`.
- [`Rask.SQLite.Litestream`](https://rask.sh/docs/sqlite-backups/): Supervises the Litestream sidecar from inside your .NET app: restores the SQLite database from its replica on startup (if the local file is missing) and continuously streams the write-ahead log to S3/GCS/Azure/file storage for the life of the process, via a hosted background service.
- [`Rask.SQLite.Snapshots`](https://rask.sh/docs/): Takes consistent, point-in-time file snapshots of a live SQLite database on a schedule using SQLite's Online Backup API (never an unsafe file copy), keeps the newest N, and writes them to a directory (or a pluggable store for object storage).
- [`Rask.Server`](https://rask.sh/docs/migrations/): The ASP.NET host for Rask, a full-stack .NET web framework, with every battery: database (SQLite or SQL Server, and PostgreSQL with the Rask.Postgres package, picked by Rask:Database:Provider), mediator and query cache, accounts, background jobs, transactional email, cache, file storage, outbox, operator dashboard, durable logs, Web Push, SQLite snapshots and continuous backup.
- [`Rask.Spa.Hosting`](https://rask.sh/docs/spa/): ASP.NET Core host for a Rask WebAssembly app written in C#, or any other built single-page app.
- [`Rask.SqlServer`](https://rask.sh/docs/): SQL Server for .NET apps on Entity Framework Core: `UseRaskSqlServer(...)` is a drop-in replacement for `UseSqlServer` that applies `SET XACT_ABORT ON` and a `LOCK_TIMEOUT` on every connection the context opens, sets a client command timeout, turns on transient-failure retrying, and fits Rask's cache key inside SQL Server's index key limit.
- [`Rask.Storage`](https://rask.sh/docs/file-storage/): File upload storage for ASP.NET Core and .NET: keep user uploads on disk, in S3-compatible storage, in Azure Blob Storage or in your own SQL Server, PostgreSQL or SQLite database, with a row per file in your database.
- [`Rask.Testing`](https://rask.sh/docs/testing/): Test a Rask app the way a person uses it — no browser, no server, no WebSocket.
- [`Rask.Testing.Data`](https://rask.sh/docs/): The half of Rask.Testing that needs Rask.Data, so a component-only test project never pulls in EF Core.
- [`Rask.Testing.Playwright`](https://rask.sh/docs/testing-e2e/): Browser tests for a Rask app.
- [`Rask.Ui`](https://rask.sh/docs/): shadcn/ui's components for Rask, as typed C#: buttons, fields, dialogs, sheets, menus, tables, a calendar, a combobox, a sidebar and toasts, drawn from shadcn's own source, in its nova and vega looks.
- [`Rask.Wasm`](https://rask.sh/docs/wasm/): The Rask browser host: runs a Rask app's C# components client-side on .NET WebAssembly, with the client halves of the batteries — the mediator and query cache, remote dispatch, accounts, validation and the component kit — on by default.
- [`Rask.Web`](https://rask.sh/docs/): Every web API the browser ships, generated from MDN's own data for Rask: MDN's globals and interfaces in C# (await Navigator.Clipboard.WriteText("hi"), await Window.MatchMedia(query).Matches), each chain run in one round trip, on the server host over its socket and in WebAssembly in-process.
- [`Rask.WebPush`](https://rask.sh/docs/webpush/): Server-side Web Push for Rask: the browsers that subscribed, kept on the app's own database, and a send that reaches them — Push.Send(message) for everyone, .To(userId) for one person's devices — dropping subscriptions the push service says are gone.
- [`Rask.Wire`](https://rask.sh/docs/refusals/): The primitives Rask's generated wire codecs are written against: reflection-free `Utf8JsonReader`/`Utf8JsonWriter` helpers with one well-worded error per shape mismatch, plus the file carriers a message uses in each direction (`RemoteFile` up, `FileDownload` down).
- [`Rask.Xlsx`](https://rask.sh/docs/xlsx/): Writes an Excel workbook (.xlsx) from headings and rows with nothing but System.IO.Compression: bold frozen headings with a sort-and-filter button, fitted columns, amounts with thousands, days and moments (an instant written in the app's Clock.Zone, as the reader's clock shows it), rows folded under the one before them, and a total row that follows the filter.

## License

MIT License, © 2026 Tamas Pal and Rask contributors: see [LICENSE](https://github.com/pal-tamas/rask/blob/main/LICENSE). To help, read [CONTRIBUTING](https://github.com/pal-tamas/rask/blob/main/.github/CONTRIBUTING.md).
