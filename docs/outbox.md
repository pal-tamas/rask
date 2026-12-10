# Rask.Outbox — a transactional outbox on your database

> **In practice:** [Tutorial Ch 7](tutorial/07-outbox-events.md) · recipe [publish a domain event through the outbox](recipes.md#publish-a-domain-event-through-the-outbox) · [cheat sheet](cheatsheet.md).

`Rask.Outbox` runs a handler **durably**: the event is written to a table in the same transaction as the change
that raised it, and the handler runs from there after the commit, retried until it succeeds and run again after a
crash rather than lost. It uses the app's own database, with no message broker and no Redis. Chapter 7 of
[the tutorial](tutorial/07-outbox-events.md) builds one.

> Included in [`Rask.Server`](../README.md), with nothing to install. It is always on while the data battery is:
> a **handler** chooses durability, so there is nothing to switch off.

## One event, one way to hear it

An event is an ordinary `IEvent` — one an aggregate raises (`Raise(new OrderPlaced(Id))`), or the `XCreated`/`XUpdated`/
`XDeleted` every save raises ([domain events](domain.md#domain-events)). A `static Task On(E e)` hears it, durably:

```csharp
[LocalOnly]                                                       // only the server says a sale happened
public sealed record OrderPlaced(OrderId Id) : IEvent;

public static class Receipts
{
    static Task On(OrderPlaced e, IMailer mail) => mail.Send(…);   // through the outbox: atomic, retried

    [Immediate]
    static Task On(OrderPlaced e, IDashboard board) => board.Bump(); // in memory, right after the commit
}
```

- **Durable, the default**, gets its own outbox row, written in the save's transaction. So it can never be skipped for a
  change that committed, and never runs for one that rolled back. Use it for what must happen: a receipt, a charge, a
  call to another system.
- **`[Immediate]`** runs in memory straight after the save commits. It is fast, but it is lost if the process dies
  between the commit and the handler. Use it for what can be rebuilt: a cache, a counter.
- **The parameters after the event are services**, resolved per call from the scope the handler runs in, and a
  `CancellationToken` (cancelled with the outbox's shutdown grace).

Each durable handler is its **own row**. When one fails, only it is retried; a second durable handler of the same
event has already succeeded and is not run again.

An event published straight through the dispatcher, with no save behind it, stores its durable rows in a small
transaction of its own. From that moment it is just as crash-safe; it just isn't atomic with any other change,
because there is none:

```csharp
await dispatcher.Publish(new OrderPlaced(id));   // the durable On → outbox row, the [Immediate] one → now
```

### A handler on the aggregate

When what an event does is change **another aggregate** — a fuel card was used, so the vehicle takes the company it
was used for — the handler belongs on the aggregate it changes, as one line:

```csharp
public sealed class Vehicle : Aggregate<int, …>
{
    static Task On(VehicleUsed e) => Vehicle.Update(e.Vehicle, v => v.TakeCompany(e.Company));
}
```

- **It runs in a transaction of its own**, never in the one that raised the event: one aggregate per transaction,
  and the event is how a change reaches the next one (redraw the boundary first, then an event, and only then
  [`manyAggregates:`](domain.md#the-transaction-boundary)). It changes another aggregate only through that one's entry
  — or `X.Where(where).ForEach(x => x.Step(…))`, which loads and saves each one ([RASK205](diagnostics.md#rask205)).
- **Its stored name is `{Type}:{Event}`** (full names) — the aggregate's or the static class's — so its rows stay its
  own across rebuilds.
- **The shape is checked at build** ([RASK179](diagnostics.md#rask179)), and the registration needs a non-generic type
  declared in a namespace ([RASK191](diagnostics.md#rask191)); nothing needs `partial`.
- A long one — an import, a pull from a partner — runs as a job instead: [`[Job(…)]`](jobs.md#an-event-handler-as-a-job).

### Exactly once for the database: the inbox, on by default

A durable handler runs inside one `Db.Transaction` **with the mark** that says its row is done: they commit together,
or neither does. That is the outbox's inbox — a retry after a crash never applies a handler's writes twice:

- A handler that throws, a mark that fails, a lease another instance took over — each rolls the handler's writes back
  with the mark, and the next run starts from where the last one was. For what goes to the database, that is exactly
  once.
- Everything the handler writes joins — `X.Update`, `Save`, a context of the app's own, even one from
  `IDbContextFactory` — as it does inside any [`Db.Transaction`](domain.md#a-check-and-the-writes-it-guards-dbtransaction).
  It needs the model database the app registers (`AddRaskData<AppDbContext>()`, which `RaskApp` does); a hand-wired
  host without one runs its handlers as below.
- The transaction stays open while the handler runs: keep a slow call outside the database out of it — or make the
  handler a [job](jobs.md#an-event-handler-as-a-job).

Turned off, a handler's own writes commit on their own and the mark follows; a crash between the two runs the handler
again, so its writes must be safe to make twice:

```csharp
app.Configure(c => c.Outbox.Configure(o => o.HandlerInTransaction = false));
```

**A call outside the database** (a mail, a payment, a partner's API) is still at-least-once. `DurableEvent.Current`
names the stored row the handler runs for — the same `MessageId` on every attempt, and which `Attempt` this is — so
the other side can do it once:

```csharp
await partner.Charge(e.Order, idempotencyKey: $"charge-{DurableEvent.Current?.MessageId}");
```

It is `null` outside a durable handler run by the outbox (an `[Immediate]` one, or an app with no outbox).

### One aggregate's events, in the order raised

Each row remembers the aggregate that raised its event — its `Stream`, `{type}:{key}`. A handler is handed one
aggregate's events in the order they were raised: the processor takes no row while an older row of the same aggregate
**and the same handler** is running or waiting out a retry. A failure holds that aggregate's later events back for
that handler until it succeeds or dead-letters; every other aggregate, and every other handler, carries on in
parallel. An event published straight through the dispatcher belongs to no aggregate and waits for nothing.

### Retries back off

A failed row is tried again after `RetryDelay` (1 second), twice as long after each further failure, up to
`MaxRetryDelay` (5 minutes) — each wait moved by up to a fifth either way, so rows that failed together (a partner down
for a minute) do not all come back at once. After `MaxAttempts` (10) it is a dead letter: the dashboard's outbox page
shows it with its error, and **Retry** replays it at once (one row, or all of them). While it waits its row is
*Delayed* on that page, with the moment of its next attempt.

### Stable event names

An event is stored under a name, and read back by it. Without a word it is the full type name
(`Supplies.SupplyClosed`); `[Event("…")]` gives it one of its own, so the type can be renamed or moved freely:

```csharp
[Event("supply.closed")]
public sealed record SupplyClosed(SupplyId Id) : IEvent;
```

- **A rename keeps its rows** when the new type carries the old name: `[Event("Supplies.SupplyClosed")]`. A row stored
  under the full type name before the type took an `[Event]` name still reads.
- **`events.manifest`** — one stored name per line, committed beside the `.csproj` — is the project's memory of what it
  stored. With one in the project, deleting an event whose name it lists is a build warning,
  [RASK210](diagnostics.md#rask210): rows may still wait, so keep an event of that name with a no-op handler until the
  outbox holds none, then delete the type and the line. An event it does not list yet is [RASK211](diagnostics.md#rask211)
  (an IDE suggestion naming the line to add). Start one with an empty file; no manifest, no check.
- **An event carries ids and small facts**, never an aggregate or an entity ([RASK212](diagnostics.md#rask212)): it is
  JSON, stored once per handler and read after the row has moved on.

## Configure

Every key has a default; set only what you change:

```csharp
app.Configure(c => c.Outbox.Configure(o => o.PollInterval = 1.Second));
```

```jsonc
// appsettings.json
{
  "Rask": {
    "Outbox": {
      "PollInterval": "00:00:05",        // the safety-net poll; a save wakes the processor at once
      "BatchSize": 100,
      "MaxAttempts": 10,
      "RetryDelay": "00:00:01",          // doubled after each failure, with jitter…
      "MaxRetryDelay": "00:05:00",       // …up to this
      "HandlerInTransaction": true       // the inbox: a handler's writes commit with its mark
    },
    "Jobs": {
      "Prune": {
        "OutboxMessage": { "Keep": "7.00:00:00" }   // "Off": true keeps published messages forever
      }
    }
  }
}
```

The code runs after the section and wins.

### Wiring it by hand

`RaskApp` does all of this for you. A hand-wired host adds:

```csharp
builder.Services.AddRaskCqrs();
builder.Services.AddRaskOutbox<AppDbContext>();   // brings AddRaskData with it

builder.Services.AddDbContextFactory<AppDbContext>((sp, o) => o
    .UseSqlite("Data Source=app.db")
    .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
```

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    base.OnModelCreating(modelBuilder);
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    modelBuilder.AddRaskOutbox();              // maps the OutboxMessage table
    modelBuilder.ApplyRaskConventions(this);   // last: it walks every table mapped above
}
```

Add a migration for the table before running: `rask db add AddOutbox && rask db update`
(or `dotnet ef migrations add AddOutbox` directly). Without an outbox (a browser app, or `Rask.Cqrs` on its own) a
durable handler runs in memory like any other.

## Upgrading

**One subscription shape.** `IEventHandler<T>` and `IDurableHandler<T>` are retired ([RASK204](diagnostics.md#rask204),
with a quick fix): a handler class becomes a static class with `static Task On(E e, …services)` — durable, or
`[Immediate]` for a former `IEventHandler`. A durable handler's rows name it `{Type}:{Event}` either way, so the fix keeps
the rows that wait for it. `b.Job<E>()` is gone: `[Job(…)]` sits on the handler.

Two changes arrive together.

- **Durability moved to the handler.** `IOutboxEvent` is gone. Declare the event `: IEvent`, and give the handler that
  must not be lost a durable `static Task On(E e)`. `c.Outbox.Off()` is gone as well, since
  there is nothing to switch off.
- **The table gained a `Handler` column**, holding one row per durable handler. Add it with
  `rask db add AddOutboxHandler && rask db update`. Until you do, the processor logs exactly that line on every
  poll. A row stored before the upgrade has no handler, and runs every handler of its event once, as it would have
  then. The processor drains only while the app has a durable handler, so keep at least one until those rows are
  gone.

**Per-aggregate order and retry backoff added two columns**, `Stream` and `NextAttemptAt` (and an index over
`Stream`). Add them with `rask db add AddOutboxStream && rask db update`; the processor logs that line until you do.
A row stored before has no stream and waits for nothing, as before. The same release turned the inbox on
(`HandlerInTransaction` now defaults to `true`); set it to `false` to keep the old behaviour.

A later release added a `UserId` column, the user a handler runs for. Add it with
`rask db add AddOutboxUser && rask db update`; the processor logs that line until you do.

**The key became a `Guid` Rask makes before the insert** (version 7, so the drain still takes the oldest first), and
`DurableEvent.Current.MessageId` with it. The next migration (`rask db add RaskGuidKeys && rask db update`) rebuilds
the `OutboxMessage` table as an [exclusive migration](deployment.md): `rask deploy` stops the old version first. It
refuses to run while a message is pending, dead letters included — let the outbox drain, retry or delete what the
dashboard shows failed, then deploy. Processed rows are history and are not carried over, so no idempotency key a
partner has already seen is ever handed out again. See [docs/data.md](data.md#rasks-own-tables-re-keyed-from-store-numbers-to-guids).

## How it works

- **`OutboxInterceptor`**: in `SavingChanges`, writes an `OutboxMessage` row for each durable handler of each event
  the tracked aggregates raised, on the same context, so the rows commit with the change. After the commit it wakes
  the processor.
- **`DomainEventInterceptor`** (Rask.Data) publishes the same events to their `[Immediate]` handlers and components after the commit.
  The events are cleared only then, so the order of the two interceptors doesn't matter.
- **`OutboxProcessor<TContext>`**: a hosted `BackgroundService` woken by every save that wrote rows. It also polls
  every `PollInterval`, as the safety net for rows another instance wrote, for a backlog, and after a restart. It
  runs each row's handler and stamps `ProcessedAt`, or records the error and attempt count, retrying up to
  `MaxAttempts`. Published messages are kept a week, then pruned by `OutboxMessage`'s own `b.Prune(…)` (`Prune:OutboxMessage`,
  daily at 03:00, 1000 to a statement), so the table doesn't grow for the life of the app. **Dead letters are never
  pruned**, because they have no `ProcessedAt` for the predicate to match. A failing handler never crashes the app, and neither does a failing poll: a
  transient database error is logged and retried on the next one. Each message's outcome is saved on its own, so a
  row edited or deleted underneath the drain costs that one row, rather than re-running everything the batch had
  already delivered.
- **The Rask.Cqrs source generator** records every durable handler beside its event, so the processor reads a
  stored event back and runs its handler with no runtime `Type.GetType` or assembly scanning. A handler renamed or
  deleted while rows still name it fails those rows with a message saying so, and they dead-letter where the
  dashboard shows them. `OutboxSerializerRegistry.RegisterEvent("Old.Name", typeof(OrderPlaced))` keeps a renamed
  *event*'s stored rows readable.
- **The tenant travels with the event.** In an app with [multi-tenancy](multi-tenancy.md), each row records the
  tenant of the row that raised the event — or, for a table not partitioned by tenant, the tenant in flight when the
  change was saved — and the processor re-enters it before running the handler. So a handler that reads a
  tenant-scoped table sees the same tenant the change was made in, even though no one is signed in on the
  processor's thread, and never opens `Tenant.Use(e.TenantId)` itself. A partner's row saved under `Tenant.Across()`
  still records the partner; an event of a shared row raised by the host itself, or inside `Tenant.Across()`, records
  none. An `[Immediate]` handler runs in the same tenant ([multi-tenancy](multi-tenancy.md#an-event-is-handled-in-the-tenant-it-was-raised-in)).
- **So does the user.** Each row records the signed-in user when the change was saved, and the handler reads the same
  value. A handler is work in progress like a request, so `Jobs.Enqueue(…)`, `Mail.Send(…)` and the model's reads
  work inside it with nothing injected. An event nobody's work raised — a recurring job's, a data step's — is handled
  as the system (`Current.IsSystem`, no `[Authorize]` asked of its writes), and its lines are logged `actor=system`;
  the dashboard's **By** column says `system` for it.
  The table is not partitioned by a filter, because one processor drains every tenant's events.
- **`OutboxMessage` has a read face**, like every Rask.Data entity, so the queue can be queried with no context of
  your own: `OutboxMessage.Where(m => m.ProcessedAt == null).Count()`.

## Shutdown

On `SIGTERM` the processor stops picking up **new** messages immediately, but the one already inside your
handler gets `OutboxOptions.ShutdownGracePeriod` (default 5s) to finish rather than being cancelled
mid-call. Only one message is ever in that window, so shutdown is extended by at most a single grace period.

A message that outlives its grace is cancelled and run again whole on the next boot. It does **not** count as a
failed attempt: `MaxAttempts` defaults to 10, so counting redeploys would let ten unlucky deploys abandon a message
nobody ever failed to publish. `rask.outbox.interrupted` counts these, and a warning is logged.

`ShutdownGracePeriod` cannot exceed `HostOptions.ShutdownTimeout`: once that elapses the host stops waiting
for hosted services, so a longer grace silently does not happen. `TimeSpan.Zero` cancels immediately.

## Notes

- **Server-side.** The processor is a hosted service and the store is your EF Core database; this is not a
  browser/WASM concern.
- **Mark a domain event `[LocalOnly]`.** An event travels from a browser like any message, so without it a signed-in
  user could publish `OrderPlaced` for an order nobody placed, and `SendReceipt` would run. See
  [`[LocalOnly]`](cqrs.md#localonly).
- **An event with a durable handler is stored as JSON**, so it should be a plain record of values. It is read back
  by the name of its type, so keep that name, or register the old one when you rename it (above).
- **Running more than one instance is safe.** Each processor *leases* the batch it claims, so a message is run by
  exactly one instance. See [running more than one instance](scaling.md#running-more-than-one-instance). On SQLite
  you will still usually run one instance, for the unrelated reason that SQLite has a single writer. WAL and a busy
  timeout (see [Rask.SQLite](sqlite.md)) keep reads flowing while it writes.
- **`Attempts` counts attempts *started*, not failures.** The claim increments it, so a handler that takes
  the process down with it still counts toward `MaxAttempts` instead of being retried forever.
- **Ordering is per aggregate and handler, not global.** One aggregate's events reach each handler in the order raised
  ([above](#one-aggregates-events-in-the-order-raised)); events of different aggregates run in parallel and in no
  promised order. An aggregate whose key the database makes on insert has a temporary key when its first events are
  stored, so key it on the client ([RASK145](diagnostics.md#rask145)) for its first events to share its stream.
- **Outbox vs. jobs.** A durable handler reacts to an event *derived from a transaction*, atomic with the data
  change; [`Rask.Jobs`](jobs.md) runs work you *explicitly enqueue*. Reach for a durable handler when a reaction
  must commit with its change, and for a job when you're scheduling work.
