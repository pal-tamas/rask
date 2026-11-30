# Rask.Mail — durable transactional email on your database

> **In practice:** [Tutorial Ch 5](tutorial/05-email.md) · recipe [send a transactional email](recipes.md#send-a-transactional-email) · [cheat sheet](cheatsheet.md).

`Rask.Mail` sends **transactional email off the request thread**, queued in the app's own database — no message
broker, no Redis. Compose an email whose body is a **Rask component rendered to HTML**, call
`Mail.Send`, and a hosted worker delivers it later over SMTP, **at-least-once**, with exponential-backoff
retries. It also sends **delayed** email and works with **zero configuration** in development.

> Included in [`Rask.Server`](../README.md) — nothing to install, and **always on** while the app has a database:
> there is no `c.Mail.Off()`. Without an SMTP server (`Rask:Mail:Smtp:Host`) nothing fails — each message is written
> to `mail-pickup/` as an `.eml` (or to the log), and the dashboard's **System** page lists Mail as **not configured**
> until a server is set. `From` defaults to `no-reply@example.com`; change it with
> `c.Mail.Configure(o => o.From = "hello@yourapp.com")` or `Rask:Mail:From`.

## Why queue email

Sending mail inline with a request couples the response to a slow, flaky third party: the SMTP server is down,
or takes two seconds, and your user waits (or sees an error) for something that isn't really part of their
action. You want to return immediately and deliver the mail in the background, **durably**: if the process
restarts the message isn't lost, and a transient SMTP failure is retried rather than dropped.

`Rask.Mail` persists each email to a table in your database and a hosted worker polls it, so there's nothing
else to run. And because an email body is just a **component**, you compose it with the same render pipeline
you already use for pages — no separate templating language.

## Use

```csharp
public sealed partial class WelcomeEmail : Component
{
    public string Name { get; set; } = "";

    protected override Component? Render() =>
        Div[H1[$"Welcome, {Name}!"], P["Thanks for signing up."]];
}

// Program.cs
builder.Services.AddRaskMail<AppDbContext>();

builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite("Data Source=app.db"));
```

```jsonc
// appsettings.json
{
  "Rask": {
    "Mail": {
      "From": "hello@example.com",
      "MaxAttempts": 10,
      "Smtp": { "Host": "smtp.example.com", "Port": 587, "User": "…" }
    }
  }
}
```

The SMTP password does not belong in that committed file: set `Rask__Mail__Smtp__Password` in the
environment (or `Rask:Mail:Smtp:Password` in user secrets). A callback — `AddRaskMail<AppDbContext>(o => …)` —
runs after the section and wins.

The connection is always encrypted unless you say otherwise: `Smtp:Security` defaults to `Auto`, which is implicit TLS
on port 465 and a **required** STARTTLS on any other port — a server that does not offer it is refused rather than sent
the password in the clear. `StartTls` and `SslOnConnect` name one; only `"Security": "None"` sends without TLS, for a
local relay.

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
    modelBuilder.AddRaskMail();   // maps the QueuedMail table
}
```

> **Worked example:** [tutorial chapter 5](tutorial/05-email.md) writes the body component and both of the
> lines above, then leaves you with the SMTP config and the migration.

Add a migration for the new table before running — `rask db add AddMail && rask db update`
(or `dotnet ef migrations add AddMail` directly). Then send from a handler, a render, a request or a job — nothing injected.
The body is a component built through its chain. Inside a component its name is in reach already; anywhere else
(a handler, a job, an endpoint) add `using static Shop.Markup;` below the file's `namespace` line — the class Rask
generates into your root namespace with every entry the app can build (RASK118 says so, and its quick-fix adds it):

```csharp
await Mail.Send(Mail.Message
    .To(user.Email, user.Name)
    .Subject("Welcome")
    .Body(WelcomeEmail.Name(user.Name)));                      // the chain, not new (RASK014)

await Mail.Send(reminder).In(24.Hours);                            // send later
```

### Zero-config in development

You don't need an SMTP server to develop. If `Smtp` is not set, `Rask.Mail` falls back to:

- **a pickup directory** — set `Rask:Mail:PickupDirectory` (say, `"sent-mail"`) and each message is written as
  an `.eml` file you can open in any mail client; or
- **logging** — with neither `Smtp` nor `PickupDirectory` set, each send is logged (`"would send email to …"`).

Switch to real delivery in production by adding a `Rask:Mail:Smtp` section — any key under it turns SMTP on,
so `Rask__Mail__Smtp__Host` in the environment is enough to start. Nothing else changes.

## How it works

- **`Mail.Message`** — a fluent builder: `To`/`AndTo`/`Cc`/`Bcc`/`ReplyTo`/`From`, `Subject`, `Body(component)` (or
  `Html(html)`), an optional `PlainText` alternative, and `Attach`. `Body(component)` renders the component to
  HTML **immediately** (`Component.ToHtml()`), so the built email holds only strings and bytes.
- **`IMail`** — writes one `QueuedMail` row (envelope + already-rendered body) through your
  `IDbContextFactory<TContext>`, defaulting the sender from `MailOptions.From` when the message didn't set one.
  Because the body is rendered at enqueue time, the stored row is self-contained — there's no component to
  reconstruct when it's sent.
- **`MailProcessor<TContext>`** — a hosted `BackgroundService` that polls on `PollInterval` for **due** messages
  (`RunAt <= now`, oldest first), hands each to the registered `IMailSender`, and stamps `ProcessedAt`. On
  failure it records the error, increments the attempt count, and pushes `RunAt` out by an **exponential
  backoff** (`BaseRetryDelay × 2^(attempts-1)`, capped at `MaxRetryDelay`), retrying until `MaxAttempts` — after
  which the message is left as a **dead letter** for inspection. A failing send never crashes the app. Sent
  messages are kept 30 days, then pruned by `QueuedMail`'s own `b.Prune(…)` (`Prune:QueuedMail`, daily at 03:00;
  `Rask:Jobs:Prune:QueuedMail:Keep` moves the month, `…:Off=true` keeps them). A dead letter is never pruned.
- **The tenant travels with the message.** In an app with [multi-tenancy](multi-tenancy.md), each row records
  the tenant in flight when it was queued, and the processor re-enters it before sending — so anything the
  send reads is scoped as the page that queued it was. A message queued by the host itself records none.
- **So does the user.** Each row records `Current.UserId` when it was queued, and a custom `IMailSender` reads the
  same value. **Upgrading adds that column:** `rask db add AddMailUser && rask db update`; the processor logs
  that line until you do.
- **Its key is a `Guid` Rask makes before the insert** — version 7, so the oldest is still sent first. A database
  from before that is rebuilt by its next migration (`rask db add RaskGuidKeys && rask db update`), an
  [exclusive one](deployment.md): it refuses to run while a mail is still queued (dead letters included — retry or
  delete them on the dashboard), and keeps the sent ones, each with the deterministic id of its `CreatedAt` and old
  number. See [docs/data.md](data.md#rasks-own-tables-re-keyed-from-store-numbers-to-guids).
- **`QueuedMail` has a read face**, like every Rask.Data entity: `QueuedMail.Where(m => m.ProcessedAt ==
  null).Count()` is the queue's depth, with no context of your own.
- **`IMailSender`** — the delivery seam. `AddRaskMail` picks `MailKitSender` (SMTP) when `Smtp` is set,
  else `PickupDirectoryMailSender`, else `LogMailSender`. Register your own `IMailSender` **before**
  `AddRaskMail` to send through a provider API instead.

## Shutdown, and the duplicate-send window

On `SIGTERM` the processor stops picking up **new** messages immediately, but the send already talking to
your SMTP server gets `MailOptions.ShutdownGracePeriod` (default **10s** — double the other pillars) to
finish rather than being cancelled mid-conversation.

That default is deliberate, and this is the one place where at-least-once has a visible cost:

> **A shutdown-interrupted send may already have been delivered.** Delivery and the row update are not one
> transaction. Cancel during the SMTP `DATA` phase and the client drops the connection to avoid protocol
> desync — but the server may already have accepted and queued the message. The row still reads unsent, so
> the next boot sends it again, and the recipient gets it twice.
>
> There is no local fix: the send is not idempotent and its outcome is genuinely unknown to us. The only two
> options are *duplicate* (leave the row pending) or *silent loss* (mark it sent optimistically). Rask
> chooses **duplicate** — a duplicate email is an annoyance, a lost transactional email is a bug.

What the grace period buys is that the send is no longer racing a token that fires at `SIGTERM`; it is racing
one that fires ten seconds later, which converts nearly every deploy-interrupted send into a completed one.
`rask.mail.interrupted` is the direct answer to *"did that deploy duplicate any mail?"* — a nonzero rate means
your grace period is shorter than your SMTP server's round trip.

An interrupted send does **not** count a failed attempt, so a redeploy never marches mail toward its dead
letter. `ShutdownGracePeriod` cannot exceed `HostOptions.ShutdownTimeout`; `TimeSpan.Zero` cancels immediately.

## Notes

- **Inside [`Db.Transaction`](domain.md#a-check-and-the-writes-it-guards-dbtransaction) a send is a row in the
  transaction.** Nothing is delivered before the commit, and a rollback leaves no mail behind. The mail table
  must be in the same database; otherwise `Mail.Send` throws rather than queue a mail for work that may roll back.
- **Server-side.** The processor is a hosted service and the store is your EF Core database — this is not a
  browser/WASM concern.
- **Running more than one instance is safe.** Each processor *leases* the batch it claims, so an email is
  sent by exactly one instance. See [running more than one instance](scaling.md#running-more-than-one-instance)
  — in particular, the lease bounds but does not eliminate a duplicate send. On SQLite you will still usually
  run one instance for the unrelated reason that it is single-writer; because `Mail.Send` writes while the
  processor may also be writing, use [`UseRaskSqlite`](sqlite.md) (WAL + a `busy_timeout`) on your context so a
  concurrent send waits for the write lock instead of failing with `SQLITE_BUSY`.
- **`Attempts` counts attempts *started*, not failures.** The claim increments it, so a send that takes the
  process down with it still counts toward `MaxAttempts`. An email delivered first time shows `Attempts = 1`.
- **Mail vs. jobs.** `Rask.Mail` is a self-contained queue — you don't need [`Rask.Jobs`](jobs.md). If you
  already run jobs and want email as one step of a larger job, send it inline from the job's handler via a
  custom `IMailSender`; otherwise `Mail.Send` is all you need.
