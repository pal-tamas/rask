<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Jobs

Durable background jobs for a Rask app, stored in its own database — no broker, no Redis. Enqueue a job (an `IJob`, run by its `IJobHandler`, its payload validated at the call) with `Jobs.Enqueue` and a background `JobProcessor` polls the table and runs it — at-least-once, with exponential-backoff retries. Supports delayed (run-at) jobs and durable interval-recurring jobs. A source generator registers each job type and its handler for reflection-free lookup. Server-side; pairs with EF Core.

A job is work done after the answer: a mail, a report, a slow call. The app's own database keeps it, so a restart loses none, and a failed one is tried again.

```csharp
public sealed partial class Order : Aggregate<OrderId>
{
    public bool ReceiptSent { get; private set; }

    public void MarkReceiptSent() => ReceiptSent = true;
}

public sealed partial class ReceiptMail : Mail
{
    protected override string Subject => "Your receipt";

    protected override Component Body() => P["Thank you for your order."];
}

public sealed record SendReceipt(OrderId Order) : IJob;

public sealed class SendReceiptHandler : IJobHandler<SendReceipt>
{
    public async Task Handle(SendReceipt job)
    {
        var order = await Order.Find(job.Order);
        if (order.ReceiptSent)
        {
            return;
        }

        await Mail.To("ada@example.com").Send(new ReceiptMail());
        await Order.MarkReceiptSent(order);
    }
}
```

From a page, an endpoint or another job:

```csharp
var orderId = OrderId.Create();
await Jobs.Enqueue(new SendReceipt(orderId));
await Jobs.Enqueue(new SendReceipt(orderId)).In(24.Hours);
```

A record says what to do and one `IJobHandler` does it. The build finds both, and there is no service to run beside the app. The job runs as the user who enqueued it.

## When it runs

| Write | It runs |
|---|---|
| `Jobs.Enqueue(job)` | as soon as a worker is free |
| `.In(24.Hours)`, `.At(moment)` | later |
| `.InLane(order.Id)` | one at a time with every other job of that lane, in order |
| `.UnlessWaiting()` | not at all when the same job waits already |
| `.Shown("Import of prices")` | and tells the person who started it how it goes |
| `c.Jobs.Run<Digest>().Daily.At(6, 0)` | every day, from `app.Configure(c => …)` |
| `await Jobs.Run(job)` | now, and hands back the answer of an `IJob` |

## When it fails

An exception puts it back, with a longer wait each time, 25 times unless `Rask:Jobs:MaxAttempts` says otherwise. Then it stays on the dashboard for you to look at. A [refusal](https://rask.sh/docs/refusals/) is an answer and is not tried again.

Enqueued inside `Db.Transaction`, a job is saved with the rest: it runs when the transaction commits, and never if it does not.

Everything a job somebody waits for can do is on [its own page](https://rask.sh/docs/job-progress/), and what runs by the clock is a [schedule](https://rask.sh/docs/schedules/).

## For whom it runs

The handler sees `User.Current` and the tenant of whoever enqueued the job, with the roles they had then and still have. A job nobody enqueued, a schedule or one written at the start, runs for nobody.

## While the app is replaced

On a deploy no new job is begun, and a running one may finish: `rask deploy` waits for the old version, 30 minutes unless its `stopTimeout` says otherwise. What is cut off then runs again from its beginning. Work that must never be cut is enqueued `.Uninterruptible()`, and the deploy does not begin while it runs. A short call that must finish, from a button or an endpoint, is a method marked `[Uninterruptible]`.

## The common mistake

Counting on one run. A job runs at least once, and again after a crash in the middle. Let its handler look at what is already done, as the one above does, or let the aggregate refuse the second time.

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Jobs__PollInterval`.

| `Rask:Jobs` | Default | |
|---|---|---|
| `PollInterval` | `00:00:05` | How often the processor polls the jobs table for due work. |
| `BatchSize` | `100` | How many jobs to claim and run per poll. |
| `LeaseDuration` | `00:05:00` | How long a claimed job stays invisible to other processor instances. |
| `MaxAttempts` | `25` | How many times to attempt a failing job before it is left as a dead letter (kept for inspection). |
| `BaseRetryDelay` | `00:00:10` | The base delay before the first retry; each further retry doubles it (capped at `MaxRetryDelay`). |
| `MaxRetryDelay` | `01:00:00` | The cap on the exponential retry backoff. |
| `ShutdownGracePeriod` | `none` | How long a running job may go on once the host is asked to stop; no new one is started. By default as long as the host itself has, which `rask deploy` sets from the app's `stopTimeout`. A job cancelled then runs again from its beginning on the next start, and the attempt is not counted. `Zero` cancels at once. |
| `StopAfter` | `none` | The time limit of a job whose type has no `Limit` of its own: one that runs longer is stopped and is not tried again. |
| `TimeZone` |  | The zone a schedule's time of day is read in, summer time included: `.Daily.At(3, 0)`. Unset, the app's own, `Clock.Zone`. |
| `Prune` |  | The settings of each `b.Prune(…)`, by the pruned aggregate's name, over what its declaration says: `o.Prune["QueuedMail"].Keep = 60.Days`, `o.Prune["CacheEntry"].Every = 1.Minute`, `o.Prune["Visit"].Off = true`. Bound from `Rask:Jobs:Prune:<Aggregate>:Keep\|At\|Every\|Off`; what code says wins. `Keep` is read again at each run, the schedule and `Off` at start. |

More guides of this package:

- [Jobs somebody waits for](https://rask.sh/docs/job-progress/)
- [Schedules](https://rask.sh/docs/schedules/)

## Install

```sh
dotnet add package Rask.Jobs
```

The whole guide: https://rask.sh/docs/jobs/
