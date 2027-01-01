<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Server

The ASP.NET host for Rask, a full-stack .NET web framework, with every battery: database (SQLite or SQL Server, and PostgreSQL with the Rask.Postgres package, picked by Rask:Database:Provider), mediator and query cache, accounts, background jobs, transactional email, cache, file storage, outbox, operator dashboard, durable logs, Web Push, SQLite snapshots and continuous backup. Renders Rask components with live updates over a WebSocket. RaskApp.Create(args).Run<App>() is the whole Program.cs, and RaskApp.Create(args).Serve() the whole server of a WebAssembly client; app.Configure(c => c.Jobs.Off()) is how an app does without one. Depends on Rask, the shared core.

The app's database. Which one it is stands in `appsettings.json`, its tables come from your classes, and a pending migration is applied as the app starts.

```bash
rask db add AddProducts     # writes the migration from what changed in the classes
dotnet run                  # applies it, then starts
```

```json
{
  "Rask": {
    "Database": { "Provider": "postgres" },
    "ConnectionStrings": { "App": "Host=db;Database=shop;Username=shop" }
  }
}
```

## Changing the model

Change the class, then write the migration and commit it with the code. The next start applies it, in development and on the server. An app whose model has no migration for its last change does not start, and says so.

A deploy starts the new release beside the old one. So a column you delete is kept, unused, until the migration after: `rask db add` writes both halves in turn.

## Moving data

A step in the migration's `Up`, `b.Data(async () => …)`, runs once, after the tables have changed, over the app's own aggregates. Write it so that a second run does no harm.

## Which database

| `Rask:Database:Provider` | Needs |
|---|---|
| `sqlite`, or nothing said | nothing in development: the file is `app.db`. Anywhere else, `Rask:ConnectionStrings:App` |
| `postgres`, 18 or newer | `dotnet add package Rask.Postgres` and `Rask:ConnectionStrings:App` |
| `sqlserver` | `Rask:ConnectionStrings:App` |

A password belongs in a [secret](https://rask.sh/docs/secrets/), not in this file. The code is the same on all three.

A required column you take out of the class stays in the table until the next migration, so that the old version goes on working while the new one starts. That next one needs a deploy of its own. With no migration at all the app starts and logs a warning: `rask db add Init`.

## The common mistake

Editing a migration that has run somewhere. The database has it already and will not run it again: add another one.

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Postgres__StatementTimeout`.

| `Rask:Postgres` | Default | |
|---|---|---|
| `StatementTimeout` | `00:00:30` | Cancels any single statement running longer than this (PostgreSQL `statement_timeout`). `Zero` leaves the server's own setting alone — PostgreSQL's default is no limit, so a runaway query runs until the client disconnects. |
| `LockTimeout` | `00:00:10` | How long a statement waits for a lock before failing (PostgreSQL `lock_timeout`). Keep it below `StatementTimeout`, or a statement behind a lock is reported as a slow one. |
| `IdleInTransactionSessionTimeout` | `00:01:00` | Ends a session that holds a transaction open without doing work for this long (PostgreSQL `idle_in_transaction_session_timeout`): it keeps its locks, and dead rows cannot be cleaned up behind it. |

| `Rask:Postgres:Retry` | Default | |
|---|---|---|
| `Enabled` | `true` | Whether transient failures are retried. |
| `MaxCount` | `6` | How many times a failed operation is retried before the error surfaces. |
| `MaxDelay` | `00:00:30` | The ceiling on the exponential backoff between retries. |

| `Rask:SqlServer` | Default | |
|---|---|---|
| `CommandTimeout` | `00:00:30` | How long the client waits for a command before giving up. |
| `LockTimeout` | `00:00:10` | How long a statement waits for a lock before failing (`SET LOCK_TIMEOUT`). `Zero` leaves the server default — wait indefinitely — alone. |
| `AbortOnError` | `true` | Whether to `SET XACT_ABORT ON`, so a run-time error rolls the whole transaction back rather than leaving it open and doomed. |
| `SplitQueries` | `false` | Whether a query that includes several collections runs as one statement per collection rather than one joined statement. |
| `CompatibilityLevel` |  | The compatibility level EF Core generates SQL for — `170` for SQL Server 2025, `160` for 2022. |

| `Rask:SqlServer:Retry` | Default | |
|---|---|---|
| `Enabled` | `true` | Whether transient failures are retried. |
| `MaxCount` | `6` | How many times a failed operation is retried before the error surfaces. |
| `MaxDelay` | `00:00:30` | The ceiling on the exponential backoff between retries. |

More guides of this package:

- [Program.cs and HTTP endpoints](https://rask.sh/docs/http-endpoints/)
- [Beside an app you have](https://rask.sh/docs/beside-an-app/)
- [Configuration](https://rask.sh/docs/configuration/)
- [Observability](https://rask.sh/docs/observability/)
- [Scaling](https://rask.sh/docs/scaling/)
- [Database backups](https://rask.sh/docs/database-backups/)

## Install

```sh
dotnet add package Rask.Server
```

The whole guide: https://rask.sh/docs/migrations/
