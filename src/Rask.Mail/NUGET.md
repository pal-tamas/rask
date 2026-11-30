# Rask.Mail

**Durable transactional email** for a Rask app — queued on the app's own database and delivered off the
request thread, with no broker or Redis.

- Compose with a fluent **`Email`** builder; the body is a **Rask component rendered to HTML**, so an email
  template is just another component.
- Call **`Mail.Send(email)`** and it persists one `QueuedMail` row; a background **`MailProcessor`**
  delivers it over SMTP — **at-least-once**, with **exponential-backoff** retries up to `MaxAttempts` (then
  left as a dead letter for inspection).
- **Delayed** send with `Mail.Send(email).In(24.Hours)` or `.At(moment)`.
- **Zero-config in development** — with no SMTP configured, mail is logged; point `Rask:Mail:PickupDirectory` at a folder
  to write `.eml` files instead. Production sends over SMTP via [MailKit](https://github.com/jstedfast/MailKit).

## Use

```csharp
public sealed partial class WelcomeEmail : Component
{
    public string Name { get; set; } = "";

    protected override Component? Render() =>
        Div[H1[$"Welcome, {Name}!"], P["Thanks for signing up."]];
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
// send from a handler, a render, a request or a job — nothing injected. The body is a component, built by its
// chain: bare inside a component, and anywhere else with `using static <Root>.Markup;` below the namespace line.
await Mail.Send(Email
    .To(user.Email, user.Name)
    .Subject("Welcome")
    .Body(WelcomeEmail.Name(user.Name)));   // the chain, not new (RASK014)

await Mail.Send(reminder).In(24.Hours);
```

Register your context as an `IDbContextFactory<AppDbContext>`. Several instances is safe: each processor
**leases** the work it claims. On SQLite you will still usually run one, because SQLite is
single-writer, so the processor claims work by polling and writing. Use
[`UseRaskSqlite`](https://www.nuget.org/packages/Rask.SQLite) (WAL + a `busy_timeout`) so a concurrent send
waits for the write lock instead of failing.

In a multi-tenant app each message records the tenant it was queued in, and the processor re-enters it
before sending; the user (`Current.UserId`) travels the same way. `QueuedMail.Where(…)` queries the queue with no context of your own.

Part of [Rask](https://www.nuget.org/packages/Rask.Server) — the .NET One Person Framework.
