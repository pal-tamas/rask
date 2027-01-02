<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.SQLite.Litestream

Supervises the Litestream sidecar from inside your .NET app: restores the SQLite database from its replica on startup (if the local file is missing) and continuously streams the write-ahead log to S3/GCS/Azure/file storage for the life of the process, via a hosted background service. Also verifies, on an opt-in schedule, that what has been replicated is actually restorable — a sentinel written locally, restored back out of the replica and checked — so you learn a backup has stopped working before the day you need it. Pairs with Rask.SQLite's WAL default, which Litestream requires. Register with `services.AddRaskSqliteLitestream(...)` and call `RestoreSqliteFromLitestream()` before opening the database. Requires the `litestream` binary on the host (or a path you configure).

Backup of the SQLite file while the app runs: Litestream copies it to object storage as it changes, and snapshots keep a whole copy on disk every few hours. A lost machine costs seconds of writes.

```csharp
using Rask.SQLite.Litestream;

public sealed class BackupHealth(LitestreamStatus status)
{
    // Replicating is not enough: the last pass must not have failed either.
    public bool Healthy =>
        status.Current.IsReplicating
        && status.Verification is not { Outcome: LitestreamVerificationOutcome.Failed };

    public DateTimeOffset? LastRestoreProven => status.Verification?.LastVerifiedAt;
}
```

```json
{
  "Rask": {
    "Litestream": {
      "ReplicaUrl": "s3://my-bucket/app",
      "Verification": { "Enabled": true, "Interval": "1.00:00:00" }
    },
    "Snapshots": { "Interval": "06:00:00", "Retain": 14 }
  }
}
```

Name a place for the copy and the app does the rest: `rask deploy --env "Rask:Litestream:ReplicaUrl=s3://my-bucket/app"`. The URL may also be `gcs://`, `abs://` (Azure Blob) or `file://`. A `RaskApp` starts Litestream only when it is set, and restores the file from the copy before anything opens it when the machine has none; a file that exists is never replaced. The settings are the tables on this page. A host wired by hand calls `AddRaskSqliteLitestream()` and, before the database is opened, `await app.Services.RestoreSqliteFromLitestream()`. The binary must be there: a scaffolded app copies it into its image, elsewhere set `ExecutablePath`.

## Running is not restorable

`LitestreamStatus.Current` says whether the process runs. It cannot see a copy that goes to the wrong prefix or credentials that turned read-only. With `Verification` on, a pass writes a marker row, restores the copy to a temporary folder and looks for the row. The outcome is on `LitestreamStatus.Verification`, which is `null` until a pass has run:

| Outcome | Means |
|---|---|
| `Verified` | the copy held the marker; `LastVerifiedAt` is when |
| `Inconclusive` | the marker had not arrived in time: lag, not a broken backup |
| `Failed` | the restore failed or lacked the marker: alert on this |
| `Skipped` | no single database to probe, or no file yet |

Every pass is a real download, so it runs daily. Alert on a `LastVerifiedAt` that stops moving.

## Snapshots

In a `RaskApp` with SQLite a consistent copy is taken every `Interval` and the newest `Retain` are kept, named `{database}-{yyyyMMdd-HHmmssfff}.db`, in a folder beside the database file. Each is a whole database you can open, move or hand to a colleague. Take one before a migration you doubt with `await snapshotter.Snapshot()` on an `ISqliteSnapshotter`. To send them to object storage, register your own `ISqliteSnapshotStore` and override `List`. A host wired by hand calls `AddRaskSqliteSnapshots()`. On PostgreSQL and SQL Server there is no file to copy: see [Database backups](https://rask.sh/docs/database-backups/).

## One machine writes

A platform whose new container boots on an empty disk and restores while the old one still serves loses what the old one writes after that: Azure App Service restarts, rolling updates on Kubernetes. Use a server database there. In Docker, keep the file on a named volume and run one replica.

## The common mistake

Trusting a backup nobody restored: turn `Verification` on, and watch `LastVerifiedAt`. And counting snapshots as a backup of the machine: they lie beside the database file, on the same disk, and are lost with it.

## Install

```sh
dotnet add package Rask.SQLite.Litestream
```

The whole guide: https://rask.sh/docs/sqlite-backups/
