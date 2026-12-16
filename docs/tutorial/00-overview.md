# Tutorial: build and ship a whole product

This is the hands-on companion to [Getting started](../getting-started.md). Where that guide teaches you
the UI (components, state, routing), this tutorial takes you the rest of the way — from an empty folder
to a **deployed, database-backed product on one server** — data, auth, jobs, email, cache, events and
deploy, all in C#. That is what a full-stack framework should hand you, whether one person builds it or a
team does ([the philosophy](../one-person-framework.md)), and this is the walk-through that proves it.

We build a small online shop — **Shop** — and grow it one chapter at a time. Every step is a real command
you type and real code you write. Nothing here is pseudo-code.

## What you'll build

By the last chapter, Shop has:

- a **Products** catalog — an aggregate with value objects and a typed id, its operations, and one page that adds,
  edits, pictures and deletes through forms over those operations, backed by SQLite;
- an **Orders** feature — an order with lines, a shipping address and a gift note — on the same database;
- **roles on the operations**, so only an administrator can change the catalog;
- **tests on SQLite in memory** for every rule: a database per test, run side by side;
- a **background job** that works off the request thread through the order's own operation;
- **transactional email** (an order receipt) whose body is a Rask component;
- a **cache** in front of the catalog, forgotten by the catalog's own domain event;
- **domain events** delivered through a durable outbox — an order placed takes its stock and queues its receipt;
- **production-grade SQLite** — WAL, a busy-timeout, snapshots, and continuous off-box backup;
- **push notifications** sent from your own server on your own keys;
- an **ops page** that shows every background worker's state;
- and finally, a **one-command deploy** to a single server behind automatic HTTPS.

Every one of those is a first-party Rask **pillar** — a thin, opinionated package that rides on the app's
own SQLite database. No Redis, no message broker, no managed queue, no second server. One box runs the
whole product.

## The chapters

| # | Chapter | Pillar | You'll build |
|---|---------|--------|-----------|
| 1 | [Scaffold the app](01-scaffold.md) | CLI · Auth | `rask new Shop` |
| 2 | [Your first feature](02-first-feature.md) | Data · SQLite | a `Product` aggregate · plain forms over it · its tests |
| 3 | [A second feature + locking it down](03-orders-and-auth.md) | Auth | an `Order` with lines · operation roles |
| 4 | [Background jobs](04-background-jobs.md) | Jobs | an `IJob` whose handler calls an operation |
| 5 | [Transactional email](05-email.md) | Mail | an email component + `IMail` |
| 6 | [Caching the catalog](06-cache.md) | Cache | a cached read · a domain event |
| 7 | [Domain events + the outbox](07-outbox-events.md) | Outbox | `OrderPlaced` · a handler on the aggregate |
| 8 | [Production SQLite](08-production-sqlite.md) | SQLite | WAL pragmas · snapshots · Litestream |
| 9 | [Push notifications](09-web-push.md) | Web Push · PWA | `Push.Subscribe` · `Push.Send(…).To(customer)` |
| 10 | [Watching it run](10-ops.md) | Observability | an `/ops` page |
| 11 | [Deploy to one box](11-deploy.md) | Deploy | `rask deploy --host … --domain …` |

Read them in order — each chapter builds on the app the previous one left behind. Every chapter ends with
a **Verify** section (how to confirm it works) and a **Learn more** link to that pillar's reference doc.

One command in Chapter 1 wires every pillar in; each chapter then teaches you what one of them is *for* and
how to use it. If you'd rather add them one at a time, every flag works on its own —
Every server battery is always on, and one whose external piece is not configured stays inert; `rask new Shop --no-data` is the one way to leave something out — the database.

## Before you start

You need the **.NET 11 SDK or newer** and the **`rask` CLI**. One command gets you both:

```bash
curl -sSL https://rask.sh/rask.sh | sh
```

It installs the SDK only if you don't already have one, adds the `rask` command, and finishes by
running `rask doctor` so you can see where you stand. Everything lands under `$HOME` — no `sudo`.
On Windows, use `irm https://rask.sh/rask.ps1 | iex`.

Already set up? `dotnet --version` should print `11.0` or newer, and
`dotnet tool install -g Rask.Cli` (or `dotnet tool update -g Rask.Cli`) is all you need. Full
detail: [Installing Rask](../installation.md).

This tutorial assumes you're comfortable with C#. It does **not** assume you know EF Core, domain-driven design or
Rask — each idea is introduced where it first appears. There is one way to write a feature, and every chapter uses
it: the business is an **aggregate** whose properties are **value objects**, every write is one of its
**operations**, a form calls the operation's entry (`Ui.Form.OnSubmit`), and a test proves the rule on SQLite in memory. The
[domain modelling guide](../domain.md) is the reference for all of it. If you've never built a Rask UI, skim
[Getting started](../getting-started.md) first; we won't re-teach components here.

Ready? → **[Chapter 1: Scaffold the app](01-scaffold.md)**
