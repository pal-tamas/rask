<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Mail

Durable transactional email for a Rask app, queued on its own database — no broker, no Redis. Compose an email (a Rask component rendered to HTML is the body), call `Mail.Send(email)`, and a background `MailProcessor` delivers it over SMTP (MailKit) — at-least-once, with exponential-backoff retries and dead-lettering, as the tenant it was queued for. Zero-config in development: logs or writes `.eml` files when no SMTP server is set. Server-side; pairs with EF Core.

A mail is a class with a subject and a body, the body written like a page. Sending takes no time: the app's own database keeps it until the mail server has it.

```csharp
public sealed partial class WelcomeMail(string name) : Mail
{
    protected override string Subject => "Welcome";

    protected override Component Body() =>
        Div[
            H1[$"Welcome, {name}!"],
            P["Thanks for signing up."]
        ];
}
```

From a page, an endpoint or a job:

```csharp
await Mail.To("ada@example.com", "Ada").Send(new WelcomeMail("Ada"));
```

Mails go out a few seconds later. When the server refuses one or is down, it is tried again, ten times unless `Rask:Mail:MaxAttempts` says otherwise, and then stays on the dashboard. Sent inside `Db.Transaction`, a mail goes out only when the transaction commits.

| Write | For |
|---|---|
| `Mail.To(a).AndTo(b).Cc(c).Bcc(d)` | more readers |
| `.ReplyTo(address)`, `.From(address)` | another sender than the app's |
| `.Send(mail).In(24.Hours)`, `.At(moment)` | later |
| `override Attachments` | files, each an `EmailAttachment` |
| `override PlainText` | the same in plain text, for readers that show no HTML |

## The mail server

Without one nothing fails: a new app writes its mails to a folder, `mail-pickup`, where you open them. Say the server in the environment of the deployed app and the sender in `appsettings.json`:

```json
{
  "Rask": {
    "Mail": {
      "From": "hello@example.com",
      "Smtp": { "Host": "smtp.example.com", "User": "hello@example.com" }
    }
  }
}
```

```bash
Rask__Mail__Smtp__Password=…
```

A mail is drawn when it is sent to the queue, so what it shows is as of that moment, also with `.In(24.Hours)`. The connection to the server is encrypted, and one that offers no encryption is refused. To send through a provider's own interface, register an `IMailSender`.

## The common mistake

Taking "sent" for "arrived once". A server that drops the line at the last moment may have the mail and get it again. Do not count on a mail for what may happen only once; keep that in the database.

## `Message`

| | |
|---|---|
| `Message.To(string address, string? name)` | Begins a new email addressed to `address`. |
| `.AndTo(string address, string? name)` | Adds another `To` recipient. |
| `.Cc(string address, string? name)` | Adds a `Cc` recipient. |
| `.Bcc(string address, string? name)` | Adds a `Bcc` recipient. |
| `.ReplyTo(string address, string? name)` | Sets the `Reply-To` address. |
| `.From(string address, string? name)` | Overrides the sender for this message (otherwise `From` is used). |
| `.Subject(string subject)` | Sets the subject line. |
| `.Html(string html)` | Sets the HTML body from a raw HTML string. |
| `.PlainText(string text)` | Sets an optional `text/plain` alternative body. |
| `.Attach(string fileName, string contentType, byte[] content)` | Attaches a file. |

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Mail__PollInterval`.

| `Rask:Mail` | Default | |
|---|---|---|
| `From` |  | The default sender address, used when an `Message` doesn't set its own. Required. |
| `FromName` |  | An optional display name for the default sender. |
| `PickupDirectory` |  | A directory to write sent messages to as `.eml` files instead of contacting an SMTP server. Used when `Smtp` is not set — handy for local development and tests. |
| `PollInterval` | `00:00:05` | How often the processor polls the mail table for due messages. |
| `BatchSize` | `100` | How many messages to send per poll. |
| `LeaseDuration` | `00:05:00` | How long a claimed email stays invisible to other processor instances. |
| `MaxAttempts` | `10` | How many times to attempt a failing message before it is left as a dead letter (kept for inspection). |
| `BaseRetryDelay` | `00:00:30` | The base delay before the first retry; each further retry doubles it (capped at `MaxRetryDelay`). |
| `MaxRetryDelay` | `01:00:00` | The cap on the exponential retry backoff. |
| `ShutdownGracePeriod` | `00:00:10` | How long a message being sent may go on once the host is asked to stop; no new one is started. A message cut off may have been taken by the server already, and is then sent twice. At most `HostOptions.ShutdownTimeout`; `Zero` cancels at once. |

| `Rask:Mail:Smtp` | Default | |
|---|---|---|
| `Host` |  | The SMTP server host name. |
| `Port` | `587` | The SMTP server port. |
| `User` |  | The user name for SMTP authentication, or `null` to connect unauthenticated. |
| `Password` |  | The password for SMTP authentication. |
| `Security` | `Auto` | The transport security mode. |

## Install

```sh
dotnet add package Rask.Mail
```

The whole guide: https://rask.sh/docs/mail/
