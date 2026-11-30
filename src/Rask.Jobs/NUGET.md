# Rask.Jobs

**Durable background jobs** for a Rask app — enqueued work that runs off the request thread, stored in the
app's own database, with no broker or Redis.

- Mark a type **`IJob`** and write an **`IJobHandler<TJob>`** to do the work — found at build time, nothing to
  register. Underneath it travels through [Rask.Cqrs](https://www.nuget.org/packages/Rask.Cqrs) as a command, so
  a handler written as `ICommandHandler<TJob>` keeps working.
- A background **`JobProcessor`** polls the `Job` table and runs each due job — **at-least-once**, with
  **exponential-backoff** retries up to `MaxAttempts` (then left as a dead letter for inspection).
- **Delayed** (`await Jobs.Enqueue(job).In(24.Hours)`, `.At(when)`) and durable **recurring**
  (`o.Run<T>().Every(1.Hour)`, `.Daily.At(3, 0)`, `.Weekly.On(DayOfWeek.Monday).At(9, 0)`) jobs — recurring
  runs are tracked in the DB, so a restart never double-runs them. Read the schedule back from
  `JobsOptions.RecurringJobs`.
- **Pruning** declared on the aggregate: `b.Prune(s => s.ExpiresAt < Clock.Now).Daily.At(3, 0)` in its `Configure`
  deletes the matching rows on that schedule (daily at 03:00 without one), in batches, across every tenant.
  `b.Prune((f, keep) => f.DoneAt < Clock.Now - keep, keep: 30.Days)` reads how long rows are kept, and every prune is
  configured by its aggregate's name — `o.Prune["QueuedFile"].Keep = 60.Days`, or `Rask:Jobs:Prune:QueuedFile:Keep`,
  `…:At`, `…:Every`, `…:Off`. Rask's own tables (jobs that ran, published outbox messages, sent mail, ended sessions,
  expired cache entries) are pruned the same way.
- **Metrics** on the `Rask.Jobs` meter: processed / failed / **dead-lettered** counters, a duration
  histogram, and pending / dead-letter gauges. `rask.jobs.deadletters` is the one to alert on.
- A **source generator** registers every `IJob` type for reflection-free rehydration on the run path.

## Use

```csharp
public sealed record SendWelcomeEmail(Guid UserId) : IJob;

public sealed class SendWelcomeEmailHandler(IEmailSender email) : IJobHandler<SendWelcomeEmail>
{
    public Task Handle(SendWelcomeEmail job) => email.SendWelcomeAsync(job.UserId, Current.Cancellation);
}

// Program.cs
builder.Services.AddRaskCqrs();
builder.Services.AddRaskJobs<AppDbContext>(o =>
{
    o.Run<PurgeStaleCarts>().Every(1.Hour);
    o.Run<NightlyBackup>().Daily.At(3, 0);
});

// AppDbContext.OnModelCreating:  modelBuilder.AddRaskJobs();
// then:  rask db add AddJobs && rask db update
```

```csharp
// enqueue from anywhere — a handler, a render, a request, another job:
await Jobs.Enqueue(new SendWelcomeEmail(user.Id));
await Jobs.Enqueue(new SendReminder(order.Id)).In(24.Hours);
```

Register your context as an `IDbContextFactory<AppDbContext>` (Rask Server sessions are long-lived).
Several instances is safe: each processor **leases** the batch it claims, so a job runs on exactly one of
them. On SQLite you will still usually run one, because SQLite is single-writer, so the processor claims
work by polling and writing sequentially. Need a job to commit atomically with a business change? Raise a domain event and deliver it with
[Rask.Outbox](https://www.nuget.org/packages/Rask.Outbox) instead — the two pillars are complementary.

**Lanes.** `Jobs.Enqueue(job).InLane(pump.Id)`: jobs of one lane run one at a time, different lanes side by side - a
ten-minute job holds up its own lane only. Adds the `Lane` column: `rask db add AddJobLane && rask db update`.

**Work a deploy must not cut.** `Jobs.Enqueue(job).InLane(pump.Id).Uninterruptible()`: `rask deploy` asks the running
version `dotnet App.dll rask jobs busy` and waits while such a job runs (up to `--wait-for-work`, 30 minutes) before it
stops or switches it. Adds the `Uninterruptible` column: `rask db add AddJobUninterruptible && rask db update`.

**Await a job's answer.** `var done = await Jobs.Run(new AtPump(pump.Id)).InLane(pump.Id);` stores the job (an
`IJob<Done>`, handled by an `IJobHandler<AtPump, Done>`), runs it in its lane on whichever host, and hands back its
answer - or throws `JobFailedException` with its error; it is tried once. Cancelling the wait (or `.Within(2.Minutes)`
running out) stops the waiting, never the job. Adds two columns: `rask db add AddJobResult && rask db update`.

**Stop a job, or let it stop itself.** `await Jobs.Stop(id)` cancels a running job's `Current.Cancellation` on whichever
host runs it (a waiting one never runs); `c.Jobs.Limit<AtPump>().After(30.Minutes).IdleFor(5.Minutes)` stops it at a
time limit, or when no `Jobs.Report(…)` came for that long. A stopped job is not failed and not retried, and its lane
moves on at once. `await Jobs.Lanes(pumpIds)` reads what runs and what waits in many lanes in one query. Adds two
columns: `rask db add AddJobStop && rask db update`.

**Show a job to the person who started it.** `await Jobs.Enqueue(job).Noticed($"Import of {file.Name}")` titles the
row, `Jobs.Report(kept, total)` in the handler fills its bar, and `Ui.WorkNotices` (a bell in `Ui.AppFrame`'s
`.Notices(…)`) or `Ui.WorkList` shows it to its enqueuer alone, in their tenant, live: running, done, failed or stopped.
The `WorkReported` event carries it (latest only, at most about four a second); the row keeps the latest, written at most
once a poll, and `LaneJob.Progress`/`.Done`/`.Of` read it. Adds four columns: `rask db add AddJobProgress && rask db update`.

**Share it, say how it ended, start several at once.** `.Noticed(…).ByTenant()` shows a job to its tenant's users who
pass its handler's `[Authorize]`; `Jobs.Warn(…)`, `Jobs.Refuse(…)` (failed for good, never retried) and `Jobs.Note(…)`
say how it ended; `await Jobs.Enqueue(jobs).Noticed(j => …)` writes a batch in one save, which `Ui.WorkNotices` draws
as one group with one toast.

**A job runs as whoever enqueued it.** The row records the signed-in user (`Current.UserId`) and, in a
multi-tenant app, the tenant; the processor re-enters both before the handler runs, so the handler reads
`Current.UserId` and filters tenant-scoped tables as the page that enqueued it would have. Upgrading adds the
`UserId` column: `rask db add AddJobUser && rask db update`. `Job.Where(…)` queries the queue with no context of your
own.
