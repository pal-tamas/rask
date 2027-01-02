<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Dashboard

A built-in operator dashboard for the Rask One Person Framework batteries. Mounts at /_rask and shows the outbox, background jobs, queued mail, cache and stored files from the application's own database — queue depth, dead letters, the errors behind them, stored email previews, the recurring-job schedule, SQLite pragmas and backup status. A live log tail is built in, and becomes a searchable history when Rask.Logging is installed. Panels appear only for the batteries the app actually registered. Protected by an authorization policy that fails closed outside Development.

An operator's page at `/_rask` over the queues, mail, cache, files and log of the app, read straight from the app's own database: no exporter, no second datastore, no agent. A `RaskApp` has it on, for the administrator.

```csharp
using Rask.Dashboard;
using Rask.Dashboard.Panels;

// Backups the app takes by itself, one file a night.
public sealed class NightlyDumps : IDashboardBackupProbe
{
    public Task<BackupReplicationInfo?> Replication(CancellationToken ct) => Task.FromResult<BackupReplicationInfo?>(null);

    public Task<IReadOnlyList<BackupSnapshotInfo>> Snapshots(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<BackupSnapshotInfo>>(
        [
            .. new DirectoryInfo("/backups").EnumerateFiles().OrderByDescending(f => f.CreationTimeUtc)
                .Select(f => new BackupSnapshotInfo(f.Name, f.Length, f.CreationTimeUtc)),
        ]);
}

public static class DashboardWiring
{
    public static void Add(IServiceCollection services)
    {
        services.AddSingleton<IDashboardBackupProbe, NightlyDumps>();
        services.AddAuthorization(o => o.AddPolicy(RaskDashboardPolicies.Access, p => p.RequireRole("operations")));
    }
}
```

```json
{ "Rask": { "Ops": { "Actions": "All", "RefreshInterval": "00:00:05", "PageSize": 50 } } }
```

Every battery keeps its state in a table of your database, so the dashboard only reads them. A panel appears when its battery is registered and its table is in the model. A host wired by hand calls `services.AddRaskDashboard<AppDb>()` after the batteries and defines who may use it; a browser app's host mounts it with `app.MapRask<RaskDashboardShell>("/_rask/{**path}")` before `app.MapRaskSpa()`. The dashboard is its own application: it changes nothing of yours.

| Panel | Answers |
|---|---|
| Overview | Is anything wrong? A card for each queue and a banner when a dead letter exists |
| Queues: outbox, jobs, mail | Due, delayed, failed and processed; a row opens to its last error and stored payload |
| Events | Every event the app hears, who raises it, and the waiting, retrying and dead rows of a durable one |
| Cache, Storage | Keys, sizes and expiry; files and bytes held, by provider |
| Logs | A live tail, and a searchable history when [the log is kept](https://rask.sh/docs/logging/) |
| System | The SQLite settings, the database size, the recurring jobs and when each last ran, and the backup card |

Failed is the number that matters. Delivery is at least once with backoff, so a queue that retries itself to death still shows a healthy processed count: failed above zero is the alert.

## Who may open it

It shows job payloads, stored mail bodies, log lines and file names: treat `/_rask` as a view of your database. Every page carries the policy `RaskDashboardPolicies.Access`. A `RaskApp` with accounts defines it as the `admin` role, which the first account to register holds; a definition of your own, from any role or claim, wins. Without one it is open in Development with a warning, and denied to everyone elsewhere. `Rask:Ops:AllowAnonymousAccess` is honoured in Development only.

## What it may do

`Rask:Ops:Actions` chooses the tiers, `Safe` by default; a button of a tier that is off is hidden. The other settings are the table on this page.

| Tier | Actions |
|---|---|
| `Safe` | retry a dead letter or all of them; purge processed rows older than a cutoff (never outstanding work or dead letters); evict one cache key; take a snapshot now |
| `Destructive` | delete an outstanding row; cancel a pending job; flush the whole cache; run a recurring job now |

The Logs tail keeps `LogBufferSize` entries in memory, from `LogMinimumLevel` up, after your `Logging:LogLevel` filter. Lines can hold secrets, which is one more reason the policy fails closed. Panels re-read every `RefreshInterval` and stop after `MaxPollDuration` with a Resume button: every open tab competes with the processors for SQLite's write lock, so do not leave one on a wall display.

The system page shows a SQLite app its backups with nothing to register: whether Litestream is replicating, when a restore was last proven, and the newest snapshots. On PostgreSQL and SQL Server there is no file to copy, and the cards are hidden. An app that backs up in its own way registers an `IDashboardBackupProbe`, as below, and it wins.

## The common mistake

Defining the policy with a role the visitor does not hold. Development is open, so everything looks fine until the deployed app answers `403`. Open `/_rask` once on the deployed app as the administrator and as somebody else.

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Ops__Actions`.

| `Rask:Ops` | Default | |
|---|---|---|
| `Actions` | `Safe` | Which actions the dashboard offers. |
| `RefreshInterval` | `00:00:02` | How often an open panel re-reads its counts. Every open tab is a reader competing with the processors for SQLite's single write lock, so this is a real cost, not a free knob. Panels also stop polling after `MaxPollDuration`. |
| `MaxPollDuration` | `00:05:00` | How long a panel keeps polling before it parks and offers a Resume button. A dashboard left open on a wall display would otherwise poll forever. |
| `PageSize` | `25` | How many rows a queue panel shows per page. |
| `CaptureLogs` | `true` | Whether to capture logs for the log panel. |
| `LogBufferSize` | `500` | How many log entries the in-memory ring buffer holds. The buffer is bounded by count, not bytes, and is dropped entirely when the process restarts — it is a tail, not a log store. |
| `LogMinimumLevel` | `Information` | The lowest level the log panel captures. |
| `AllowAnonymousAccess` | `false` | Opens the dashboard to anyone, in Development only; anywhere else it is ignored, with a warning at the start. The dashboard shows job payloads, mails and log lines. Outside Development it asks the `RaskDashboard` policy, and with none defined lets nobody in. |

## Install

```sh
dotnet add package Rask.Dashboard
```

The whole guide: https://rask.sh/docs/dashboard/
