# Rask.Mail

**Durable transactional email** for a Rask app — queued on the app's own database and delivered off the
request thread, with no broker or Redis.

- Write an email as a `partial` class deriving **`Mail`**: a subject and a `Body()` built from the chain like a
  component's render, rendered to HTML when it is sent.
- Call **`Mail.To(address).Send(new WelcomeMail(user))`** and it persists one `QueuedMail` row; a background **`MailProcessor`**
  delivers it over SMTP — **at-least-once**, with **exponential-backoff** retries up to `MaxAttempts` (then
  left as a dead letter for inspection).
- **Delayed** send with `Mail.To(address).Send(mail).In(24.Hours)` or `.At(moment)`.
- **Zero-config in development** — with no SMTP configured, mail is logged; point `Rask:Mail:PickupDirectory` at a folder
  to write `.eml` files instead. Production sends over SMTP via [MailKit](https://github.com/jstedfast/MailKit).

## Use

```csharp
public sealed partial class WelcomeMail(User user) : Mail
{
    protected override string Subject => "Welcome";

    protected override Component Body() =>
        Div[H1[$"Welcome, {user.Name}!"], P["Thanks for signing up."]];
}

// Program.cs
builder.Services.AddRaskMail<AppDbContext>();   // reads Rask:Mail

builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite("Data Source=app.db"));

// AppDbContext.OnModelCreating:  modelBuilder.AddRaskMail();
// then:  rask db add AddMail && rask db update
```

```jsonc
// appsettings.json — the SMTP password goes in the environment: Rask__Mail__Smtp__Password
{
  "Rask": {
    "Mail": {
      "From": "hello@example.com",
      "Smtp": { "Host": "smtp.example.com", "Port": 587, "User": "…" }
    }
  }
}
```

Any `Rask:Mail:Smtp` key turns SMTP delivery on. A callback — `AddRaskMail<AppDbContext>(o => …)` — runs
after the section and wins.

```csharp
// send from a handler, a render, a request or a job — nothing injected. Markup is written in a component, a test
// or a mail, so the body lives in the mail class; the envelope takes AndTo/Cc/Bcc/ReplyTo/From before Send.
await Mail.To(user.Email, user.Name).Send(new WelcomeMail(user));

await Mail.To(user.Email).Send(new ReminderMail(user)).In(24.Hours);

await Mail.Send(Mail.Message.To(user.Email).Subject("Hi").PlainText("…"));   // no markup: HTML or plain text
```

Register your context as an `IDbContextFactory<AppDbContext>`. Several instances is safe: each processor
**leases** the work it claims. On SQLite you will still usually run one, because SQLite is
single-writer, so the processor claims work by polling and writing. Use
[`UseRaskSqlite`](https://www.nuget.org/packages/Rask.SQLite) (WAL + a `busy_timeout`) so a concurrent send
waits for the write lock instead of failing.

In a multi-tenant app each message records the tenant it was queued in, and the processor re-enters it
before sending; the user travels the same way. `QueuedMail.Where(…)` queries the queue with no context of your own.

Part of [Rask](https://www.nuget.org/packages/Rask.Server) — the .NET One Person Framework.
