# The .NET One Person Framework

Rask is built on one conviction: **a single developer should be able to build, run, and ship a complete
product — the UI, the data, the auth, the background work, and the deployment — from one C# codebase on
one server.** No PaaS to rent, no stack of services to assemble and glue, no second language to
context-switch into. That is what "One Person Framework" means here, and every design decision serves it.

It is a floor, not a ceiling. Rask is a full-stack .NET web framework, and the same stack that lets one
developer carry a product lets a team of five or fifty move without a platform group: every feature is a
C# slice anyone on the team can read end to end, the batteries replace services someone would otherwise
have to own, and one deploy command replaces a pipeline. Small teams ship like big ones; one developer can
still ship alone.

This page is the philosophy. The [getting-started guide](getting-started.md) is the hands-on UI path, the
[zero-to-deploy tutorial](tutorial/00-overview.md) builds a whole product end to end, and the
[docs index](README.md) is the full map.

## The problem it removes

Shipping a product the conventional way means assembling a stack: a frontend framework in one language, a
backend in another, a managed database, a queue for background jobs, a cache, and a
deployment pipeline to tie them together. Each piece is rented, integrated, monitored, and paid for. For a
large organization that division of labor can pay off. For **one person or a small team**, it is mostly overhead — the integration seams,
the context-switching, and the monthly bill for capacity you don't yet need.

Rask's answer is to collapse the stack. One language (C#), one codebase, one database file, one server.

## One codebase, every surface

You write the UI once, as plain C# components that return a tree of HTML from `Render()`. The *same*
component code runs on two hosts — you pick per project, not per component:

- **Server** — rendered server-side, updated live over a WebSocket with a minimal diff.
- **WASM** — the same component running fully client-side in the browser (and installable as an offline PWA).

Behind the UI, features are **vertical slices** around an aggregate ([domain modelling](domain.md)): its
properties are value objects, every write is one of its methods, and the build generates the entry that runs it in
one transaction, the read face that queries it and the form over each operation. [`Rask.Data`](data.md) gives every
aggregate timestamps, opt-in soft delete, optimistic concurrency and domain events through EF Core interceptors, and
[`Rask.Cqrs`](cqrs.md) is there for the commands, queries and events that are no aggregate's. You don't wire a
mediator or write a repository or a service layer.

## SQLite-first: one server, no PaaS

Rask treats **SQLite as the production database**, not a toy or a test double. A single database file on
the server's local disk, configured for real concurrent web traffic (WAL journaling, a busy-timeout,
enforced foreign keys) and **continuously backed up** by streaming its write-ahead log to object storage —
plus scheduled full-file snapshots as a second line of defence.

The payoff: **one box runs the whole product.** No managed database to provision and pay for, no network
hop to a database tier, no separate cache or queue service — because everything stateful can ride the same
SQLite database. When you outgrow one box, the door to a client-server database is open; most solo products
never need to walk through it.

That is measured, not asserted: on one laptop, one file sustains **~99,000 operations/second of realistic
90/10 read-write traffic at a p99 of 10 ms**, and with WAL a writer hammering the same file costs concurrent
readers under half their throughput — the same reads without WAL collapse to roughly 1% of it. The full
load-test tables, including where the defaults *don't* save you, are in
**[Load-test numbers](sqlite.md#load-test-numbers)**.

The full reasoning — why WAL, why a busy-timeout, why single-writer is fine for a web app, and how the
continuous backup works — is in **[Why one server, no PaaS](sqlite.md)**.

## The batteries

Everything a solo developer needs to go from empty folder to shipped, in the box:

| Battery | What it does |
|---------|--------------|
| **[The `rask` CLI](cli.md)** | `rask new` (scaffold), `rask dev` (watch + hot reload), `rask db`, `rask deploy`. The front door. |
| **[A CRUD vertical slice](tutorial/02-first-feature.md)** | An aggregate with value objects, its operations, one page of forms over them (`Form.For`) and the tests that prove its rules — written once in the tutorial and repeated per feature. |
| **[`Rask.Data`](data.md)** | `Aggregate<TId>` + EF interceptors: timestamps, opt-in soft delete, optimistic concurrency, domain events. |
| **[`Rask.Cqrs`](cqrs.md)** | Source-generated, reflection-free CQRS/mediator — trim/AOT-safe, zero runtime scanning. |
| **[`Rask.Jobs`](jobs.md)** | Durable background jobs on the app's own database — enqueue, delayed, and recurring, run by a hosted worker. |
| **[`Rask.Mail`](mail.md)** | Transactional email queued in the same database and delivered by a background worker (SMTP/MailKit). |
| **[`Rask.Cache`](cache.md)** | A database-backed cache: the standard `IDistributedCache` plus a typed `ICache` with `Cache.Remember(…).For(…)` and absolute/sliding expiry. |
| **[`Rask.Storage`](file-storage.md)** | Uploaded files on disk, in an S3-compatible bucket or in Azure Blob, with a row per file on the app's own database — content types sniffed from the bytes, public and temporary URLs, downloads behind your own check. |
| **[`Rask.Logging`](logging.md)** | A durable log store in a SQLite file of its own (or the app's own PostgreSQL or SQL Server database) — the `ILogger` pipeline kept across restarts, buffered off the request thread, with retention by age and row count. |
| **[`Rask.Outbox`](outbox.md)** | Transactional outbox — domain events captured in the same transaction and relayed at-least-once, no external broker. |
| **[`Rask.Dashboard`](dashboard.md)** | An operator dashboard at `/_rask` over the pillars above: queue depth, dead letters and the error behind each, one-click retry, and the log. |
| **[Production SQLite](sqlite.md)** | WAL + busy-timeout pragmas, continuous backup (Litestream), scheduled snapshots. |
| **[Auth](authentication.md)** | Accounts, on by default: register, sign in, sign out, email confirmation, password reset and passkeys, with the first account as administrator. Cookie sessions, claims and authorization. MFA beyond passkeys and built-in external providers are still [ahead](roadmap.md#not-shipped). |
| **[PWA](pwa.md)** | Installable apps from the same components — fully offline on the WASM host. |
| **[Web Push](webpush.md)** | Server-sent Web Push on your own VAPID keys (RFC 8292/8291), zero external deps — the browser subscribes with MDN's `PushManager` from `Rask.Web`. |
| **[Secrets](secrets.md)** | Environment variables, remembered by name so a redeploy can't silently drop one. No vault or rotation. |
| **[Deploy](deployment.md)** | `rask deploy` takes a bare VPS to a live HTTPS site — installs Docker, a non-root deploy login, a firewall and SSH hardening, then builds on the box and swaps in with zero downtime. No SSH session of your own required. |

## See it running

The [tutorial](tutorial/00-overview.md) wires **every battery above into one app**, starting from the
CLI's own output rather than a hand-written showcase: `rask new Shop` plus one slice per chapter. Place
an order and watch `/ops`: the domain event commits with the order through the outbox, its handlers take the
stock and queue the receipt job, the job sends the email, and every pillar's state sits in the same SQLite
file.

## What isn't in the box

The claim above is "everything a solo developer needs to go from empty folder to shipped", and it's worth
being precise about the edges. Rask does **not** ship the rest of the account lifecycle (MFA beyond
passkeys, built-in external providers), rate limiting, or a
secret store beyond environment variables. The [roadmap](roadmap.md#not-shipped) lists each one and what
you'd reach for instead. Knowing that before you start is worth more than a longer list of batteries.

## DB-backed by default

The through-line for everything stateful: **it rides the app's own SQLite database.** No external broker,
no Redis, no separate infrastructure to stand up for a hello-world. Background jobs, the transactional
outbox, cache, and mail all persist to the same database the app already has — so each is on in a new app,
not a new service to operate.

See the **[roadmap](roadmap.md)** for what's shipped and what's next along this line.

## Where to go next

- **[Tutorial: zero to deploy](tutorial/00-overview.md)** — build a whole product, one pillar per chapter.
- **[Getting started](getting-started.md)** — zero to a running, routed, interactive app.
- **[The `rask` CLI](cli.md)** — scaffold and run.
- **[Why one server, no PaaS](sqlite.md#why-one-server-no-paas)** — the SQLite production story.
- **[Roadmap](roadmap.md)** — the DB-backed pillars, shipped vs planned.
