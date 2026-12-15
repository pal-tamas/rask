# Chapter 10 — Watching it run

> **Goal:** be able to answer "is the background work actually happening?" without SSH-ing into anything.
> **You'll add:** an `/ops` page that reads every pillar's own table.

Shop now has five background workers: the outbox relay, the job processor, the mail sender, the cache purger
and the snapshot service. All of them succeed silently and fail silently. Before you deploy, you want one
page that says what they're doing.

Here is where the DB-backed design pays off a second time. There is no broker console to open and no
separate metrics stack to stand up, because **every pillar's state is a table in the database you already
query**. Queue depth is `SELECT count(*)`.

## 1. The tables

| Pillar | Table | The question it answers |
|--------|-------|------------------------|
| `Rask.Outbox` | `OutboxMessage` | How many events are waiting, delivered, or erroring? |
| `Rask.Jobs` | `Job`, `RecurringJobState` | Is anything queued, and did the recurring work fire? |
| `Rask.Mail` | `QueuedMail` | Is mail going out, or piling up? |
| `Rask.Cache` | `CacheEntry` | How much is cached right now? |

They're ordinary EF entities, mapped into the same `RaskAppDbContext` as your products. They aren't
aggregates, so there's no `OutboxMessage.Where(…)` — you reach them through the context itself. This is the one place
the tutorial opens a context, and it only reads: the batteries' tables are Rask's own bookkeeping, not your domain.
Your aggregates are still read through their read faces and written through their operations — a save on a context
of your own would go around their rules ([RASK133](../diagnostics.md#rask133)).

A component never takes a context itself ([RASK331](../diagnostics.md#rask331)): a page can move to the browser, and a
database connection cannot go with it. So the reads live in a small service, `OpsStats`, which takes
`IDbContextFactory<RaskAppDbContext>` as `dbFactory` and opens one context per read; the page is handed the service,
and every call on it runs on the server. These are EF Core's own calls, which do not pick up the page's cancellation by
themselves, so each is handed a token that ends with the page (`ct` below):

```csharp
// In OpsStats.Read(ct): ct is the page's token, cancelled when the page unmounts — see the whole file below.
await using var db = await dbFactory.CreateDbContextAsync(ct);
```

## 2. Count what matters

Four counts tell you almost everything:

```csharp
OutboxProcessed = await db.Set<OutboxMessage>().CountAsync(m => m.ProcessedAt != null, ct),
OutboxFailed    = await db.Set<OutboxMessage>().CountAsync(m => m.Error != null, ct),
JobsProcessed   = await db.Set<Job>().CountAsync(j => j.ProcessedAt != null, ct),
MailSent        = await db.Set<QueuedMail>().CountAsync(m => m.ProcessedAt != null, ct),
```

The **failed** count is the one people leave out, and it's the one that matters. Delivery is at-least-once
with retries: a message the processor can't handle doesn't throw and doesn't disappear — it records an
`Error`, increments `Attempts`, and comes back on the next poll until it hits `MaxAttempts`. A dashboard
that only shows "processed" reports a healthy system while an event retries itself to death.

So: processed climbing is good, **failed above zero is the alert**.

## 3. Make it live

A page that needs refreshing won't get looked at. Poll in the background and re-render on a real change:

```csharp
protected override async Task OnMount()
{
    await Refresh().ConfigureAwait(false);
    _ = Poll();
}

private async Task Poll()
{
    for (var tick = 0; tick < MaxTicks && !_stopped.IsCancellationRequested; tick++)
    {
        await Task.Delay(1.Second, _stopped.Token).ConfigureAwait(false);

        var before = _stats;
        await Refresh().ConfigureAwait(false);
        if (_stats != before)
        {
            StateHasChanged();
        }
    }
}
```

Three things in that loop are deliberate:

- **`ConfigureAwait(false)` on every await.** It keeps the loop off the lifecycle sync-context, so the
  framework doesn't render once per `await`. You call `StateHasChanged()` yourself, once per real change.
- **Compare before re-rendering.** `_stats` is a `readonly record struct` (`OpsCounts`), so `!=` is a value comparison. An
  idle system produces no diffs and no WebSocket traffic.
- **The loop is bounded.** Every open tab is a reader competing with five writers for SQLite's single write
  lock. An unbounded 1 Hz poll per session is a real cost — stop after a few minutes.

## 4. Prove the pragmas

While you're here, read the connection settings back from the live database, rather than trusting that
the database was opened the way Chapter 8 said:

```csharp
JournalMode = await ScalarAsync(db, "PRAGMA journal_mode", ct),   // → wal
ForeignKeys = await ScalarAsync(db, "PRAGMA foreign_keys", ct),   // → 1
```

`ScalarAsync` is a few lines of ADO.NET over the context's own connection — it is in `OpsStats` below.

## The whole page

Here are the pieces put together, as `Features/Ops/OpsPage.cs`: the service that reads, the counts it hands back, and
the page. `Job`, `QueuedMail` and `OutboxMessage` are in namespaces every Shop file already imports. The page shows the same rows as the
dashboard below, so it is gated on the same **admin** role. `_stopped` is cancelled when the page leaves the
render tree — Rask calls `Dispose` on a component that is `IDisposable`, and a type that owns a disposable says so —
which is what ends the loop when the tab closes, and the refresh uses its token (`ct`) rather than the page's
`CancellationToken`: the loop runs between events, where nothing else would cancel it.

```csharp
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace Shop.Features.Ops;

// The reads, on the server. The page is handed this service rather than a context (RASK331).
public sealed class OpsStats(IDbContextFactory<RaskAppDbContext> dbFactory)
{
    public async Task<OpsCounts> Read(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct).ConfigureAwait(false);

        return new OpsCounts
        {
            OutboxProcessed = await db.Set<OutboxMessage>().CountAsync(m => m.ProcessedAt != null, ct).ConfigureAwait(false),
            OutboxFailed = await db.Set<OutboxMessage>().CountAsync(m => m.Error != null, ct).ConfigureAwait(false),
            JobsProcessed = await db.Set<Job>().CountAsync(j => j.ProcessedAt != null, ct).ConfigureAwait(false),
            MailSent = await db.Set<QueuedMail>().CountAsync(m => m.ProcessedAt != null, ct).ConfigureAwait(false),
            JournalMode = await ScalarAsync(db, "PRAGMA journal_mode", ct).ConfigureAwait(false),
            ForeignKeys = await ScalarAsync(db, "PRAGMA foreign_keys", ct).ConfigureAwait(false),
        };
    }

    // One value from the live connection: what the pragmas actually are, not what the config says.
    private static async Task<string> ScalarAsync(DbContext db, string sql, CancellationToken ct)
    {
        var connection = db.Database.GetDbConnection();
        await db.Database.OpenConnectionAsync(ct).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToString(await command.ExecuteScalarAsync(ct).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture) ?? "";
    }
}

public readonly record struct OpsCounts(
    int OutboxProcessed, int OutboxFailed, int JobsProcessed, int MailSent, string JournalMode, string ForeignKeys);

[Authorize(Roles = "admin")]
[Route("/ops")]
public sealed partial class OpsPage(OpsStats stats) : Component, IDisposable
{
    // About five minutes of 1 Hz polling per open tab, then the page stops asking.
    private const int MaxTicks = 300;

    private readonly CancellationTokenSource _stopped = new();
    private OpsCounts _stats;

    protected override string? PageTitle => "Ops";

    protected override async Task OnMount()
    {
        await Refresh().ConfigureAwait(false);
        _ = Poll();
    }

    public void Dispose()
    {
        _stopped.Cancel();
        _stopped.Dispose();
    }

    private async Task Poll()
    {
        try
        {
            for (var tick = 0; tick < MaxTicks && !_stopped.IsCancellationRequested; tick++)
            {
                await Task.Delay(1.Second, _stopped.Token).ConfigureAwait(false);

                var before = _stats;
                await Refresh().ConfigureAwait(false);
                if (_stats != before)
                {
                    StateHasChanged();
                }
            }
        }
        catch (OperationCanceledException)
        {
            // The page went away.
        }
        catch (ObjectDisposedException)
        {
            // The page went away mid-tick.
        }
    }

    private async Task Refresh() => _stats = await stats.Read(_stopped.Token).ConfigureAwait(false);

    protected override Component? Render() =>
    [
        Ui.Heading.Level(1).Xl["Ops"],
        Ui.Card.Class("mt-4")[
            Ul[
                Li[$"Outbox processed: {_stats.OutboxProcessed}"],
                Li[$"Outbox failed: {_stats.OutboxFailed}"],
                Li[$"Jobs processed: {_stats.JobsProcessed}"],
                Li[$"Mail sent: {_stats.MailSent}"],
                Li[$"journal_mode: {_stats.JournalMode}"],
                Li[$"foreign_keys: {_stats.ForeignKeys}"]
            ]
        ]
    ];
}
```

The page is handed `OpsStats` by the app's services, so the service is registered once, in `Program.cs`:

```csharp
using Shop.Features.Ops;
using Shop.Features.Shared;

var app = RaskApp.Create(args);
app.Services.AddScoped<OpsStats>();
app.Run<App>();
```

## Verify

- Place an order and watch, without touching anything: outbox processed goes up, then jobs processed, then
  mail sent — the chain from Chapter 7 moving through three pillars.
- Outbox failed stays at `0`.
- `journal_mode` reads `wal` and `foreign_keys` reads `1`.

> **Beyond counters.** `RaskApp` also answers `/health`, including whether the live-session pool has room, and
> `rask deploy` probes it to gate a zero-downtime swap. Standard `ILogger` output goes wherever you point it. See [observability](../observability.md).

## 5. You don't have to write this one

You just did, and it was worth doing — the point of the exercise is that every pillar's state is an ordinary
table you can `SELECT` from, and now you've proved it.

For the parts you'd rather not hand-roll, `Rask.Dashboard` ships the same idea finished: `/_rask` with the
queue rows behind each counter, the error that caused each dead letter, a one-click retry, a log tail, and
the pragmas you read above. It is a battery like the others, so your Shop already has it — nothing in
`Program.cs`, and it is always on. Its System page also lists which batteries are still *not configured* — Mail
without an SMTP server, Push without a VAPID pair — naming the setting each waits on.

The dashboard shows job payloads, stored email bodies and log lines, so it is gated on the **admin** role — the one the first account to register holds — rather than on
merely being signed in, which on an app with open registration would mean everyone. Sign in as that first
account and visit [https://localhost:5001/_rask](https://localhost:5001/_rask) to compare it with the page
you just built.

**Learn more:** [dashboard](../dashboard.md) · [observability](../observability.md) · [jobs](../jobs.md) · [outbox](../outbox.md)

Next → **[Chapter 11: Deploy to one box](11-deploy.md)**
