<div align="center">

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="assets/rask-logo-dark.svg">
  <img alt="Rask" src="assets/rask-logo.svg" width="300">
</picture>

### The full-stack .NET web framework — for a team of one or fifty.

**[Site ↗](https://rask.sh/)** · **[Docs ↗](https://rask.sh/docs/)**

</div>

UI, data, auth, background work, realtime and deploy — **all in C#, in one codebase**, on standard
ASP.NET Core and EF Core. [Rask.Data](https://rask.sh/docs/guides/data/) and source-generated [events](https://rask.sh/docs/guides/outbox/) with a
cached [query layer](docs/query.md); accounts, [jobs](https://rask.sh/docs/guides/jobs/), [email](https://rask.sh/docs/guides/mail/), an
[outbox](https://rask.sh/docs/guides/outbox/), [cache](https://rask.sh/docs/guides/cache/) and [file storage](https://rask.sh/docs/guides/file-storage/) on your own
database; [multi-tenancy](https://rask.sh/docs/guides/multi-tenancy/) and
[full-text search](https://rask.sh/docs/guides/full-text-search/); the
[`/_rask` operator console](https://rask.sh/docs/guides/dashboard/); and `rask new` → `rask db` → `rask deploy` from the
[CLI](https://rask.sh/docs/guides/cli/). SQLite is the production default; PostgreSQL and SQL Server are a package away.
Small teams ship like big ones, and one developer can still ship the whole thing alone.

The UI is C# too. Components are plain C# classes that return a tree of HTML from `Render()`: state is a
field, and an event handler is a delegate.

```csharp
[Route("/counter")]
public sealed partial class Counter : Component
{
    private int _count;

    protected override Component? Render() =>
        Button.OnClick(() => _count++)[$"Current count: {_count}"];
}
```

## Install

```bash
curl -sSL https://rask.sh/rask.sh | sh
```

On Windows, in PowerShell: `irm https://rask.sh/rask.ps1 | iex`.

**Prerequisites: none.** The installer adds whatever is missing — the .NET SDK and the `wasm-tools`
workload — all under `$HOME`, no `sudo`. Already have the SDK and want only the tool?
`dotnet tool install -g Rask.Cli`. See [installation](https://rask.sh/docs/guides/installation/).

Adding Rask to a project you already have is one package — the host, with every battery:

```bash
dotnet add package Rask.Server   # an ASP.NET app: live pages, database, auth, jobs, mail, …
dotnet add package Rask.Wasm     # a browser app on .NET WebAssembly
```

## C# components

Pages are C# components, server-rendered, with every state change streaming to the browser as a minimal diff
over a WebSocket. Pick `--template wasm` and the same components run in the browser as a static
WebAssembly app. Rask builds on ASP.NET Core and
EF Core rather than replacing them.

```bash
rask new Shop
```

→ [Render modes](https://rask.sh/docs/guides/render-modes/) · [Building components](https://rask.sh/docs/guides/building-components/)

## Ship it

```bash
rask dev                                                  # run it — it applies its pending migrations as it starts
rask db add AddProducts                                   # after you change the model
rask deploy --host root@box --domain shop.example.com     # bare box → Docker + auto-HTTPS, zero-downtime
```

Run `rask` with no arguments for a wizard.

## Batteries included

Auth, jobs, mail, cache, events and file storage are on by default, and every one of them keeps its
records in the app's own SQLite database (an upload's bytes go to disk or a bucket) — no broker, no
Redis, no second service to run. A fresh app can register somebody, sign them in, confirm their address
and reset their password with no auth code written.

- **[Auth](https://rask.sh/docs/guides/authentication/)** — accounts out of the box: register, sign in, sign out, route
  guards, and the first account to register is the administrator.
- **[Background jobs](https://rask.sh/docs/guides/jobs/)** — enqueued, delayed and recurring work on your database,
  at-least-once with exponential backoff.
- **[Email](https://rask.sh/docs/guides/mail/)** — transactional mail queued in the same database and delivered over SMTP
  off the request thread; bodies are Rask components.
- **[Outbox](https://rask.sh/docs/guides/outbox/)** — domain events committed in the same transaction as your data and
  relayed at-least-once, with no message broker.
- **[Cache](https://rask.sh/docs/guides/cache/)** — the standard `IDistributedCache` plus `Cache.Remember(key, load).For(10.Minutes)`
  and `Cache.Forget(key)`.
- **[Data](https://rask.sh/docs/guides/data/)** · **[Events](https://rask.sh/docs/guides/outbox/)** — audit stamps, opt-in archiving, optimistic
  concurrency and domain events on EF Core, published through a source-generated, reflection-free fan-out.
- **[Production SQLite](https://rask.sh/docs/guides/sqlite/)** — WAL and busy-timeout pragmas, continuous Litestream backup,
  scheduled snapshots.
- **[Logging](https://rask.sh/docs/guides/logging/)** — the `ILogger` pipeline kept in a SQLite file of its own, with
  retention by age and row count.
- **[Operator console](https://rask.sh/docs/guides/dashboard/)** — `/_rask`: queue depth, dead letters and the errors behind
  them, cache contents and a log tail, behind an authorization policy.
- **[PWA](https://rask.sh/docs/guides/pwa/)** · **[Web Push](https://rask.sh/docs/guides/webpush/)** — installable, offline apps, and push sent
  from your backend on your own VAPID keys.
- **[File storage](https://rask.sh/docs/guides/file-storage/)** — uploads in your own database by default, or on disk, in S3-compatible
  storage or in Azure Blob, with a row per file on your database and public or expiring links.
- **[Deploy](https://rask.sh/docs/guides/deployment/)** — `rask deploy` takes a bare VPS to a live HTTPS site with
  zero-downtime swaps.

They build on the standard .NET pieces — EF Core, hosted services, `ILogger`, `IDistributedCache`,
ASP.NET Core authentication — so adding one is a package reference, not a new stack to learn or a new
box to operate.

## Documentation

| | |
|---|---|
| **[Philosophy: the One Person Framework](docs/one-person-framework.md)** | One codebase, one server, the batteries — and why that lets one developer or a whole team ship fast |
| **[Getting started](https://rask.sh/docs/guides/getting-started/)** · **[Tutorial](docs/tutorial/00-overview.md)** | The UI end to end; then a whole product, one pillar per chapter |
| **[Building components](https://rask.sh/docs/guides/building-components/)** · **[Routing](https://rask.sh/docs/guides/routing/)** · **[Forms](https://rask.sh/docs/guides/forms/)** | How markup is written, the URLs it answers, and the form pipeline |
| **[The `rask` CLI](https://rask.sh/docs/guides/cli/)** · **[Deployment](https://rask.sh/docs/guides/deployment/)** | `new` / `dev` / `db` / `deploy`; Docker over SSH, auto-HTTPS, bare-VPS setup |
| **[DevTools](https://rask.sh/docs/guides/devtools/)** | A panel in the page while you develop: the wire traffic and the component tree with props. Gone from every Release build |
| **[Data](https://rask.sh/docs/guides/data/)** · **[Events](https://rask.sh/docs/guides/outbox/)** · **[Auth](https://rask.sh/docs/guides/authentication/)** · **[Jobs](https://rask.sh/docs/guides/jobs/)** · **[File storage](https://rask.sh/docs/guides/file-storage/)** · **[SQLite](https://rask.sh/docs/guides/sqlite/)** | The database-backed pillars |
| **[HTTP endpoints](https://rask.sh/docs/guides/http-endpoints/)** | Plain ASP.NET minimal APIs and controllers, with the tenant, the data and typed refusals answered as problem documents inside them |
| **[Diagnostics](https://rask.sh/docs/guides/diagnostics/)** | Every RASK build error and its fix |

The full index is **[`docs/`](docs/)**, and the other packages are listed in
**[NUGET.md](NUGET.md)**. To see it running, [rask.sh](https://rask.sh) *is* a Rask app — landing page,
guides and every live demo — built from [`src/Rask.Site`](src/Rask.Site).

*Rask* is the Norwegian/Danish/Swedish word for **fast**.

## Status

Rask is pre-1.0; APIs may change between minor versions. Every package ships for **.NET 11** (`net11.0` for
ASP.NET hosts, `net11.0-browser` for WASM), and that is what `rask new` scaffolds. Production use at your own discretion — issues and PRs welcome.

## License

[MIT](LICENSE).
