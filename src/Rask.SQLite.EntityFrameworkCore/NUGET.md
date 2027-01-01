<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.SQLite.EntityFrameworkCore

The Entity Framework Core integration for Rask.SQLite: `UseRaskSqlite(...)`, a drop-in replacement for `UseSqlite` that also registers a `ConnectionOpened` interceptor applying the production pragma set (WAL, `synchronous=NORMAL`, `foreign_keys=ON`, a `busy_timeout`, `mmap_size`, `journal_size_limit`) to every connection the context opens, and full-text search on SQLite FTS5 for Rask.Data's `HasFullTextSearch` — migrations create the index and its sync triggers, and `Search(text)` translates to a ranked query; `UseRaskFullTextSearch()` adds that search alone to a plain `UseSqlite`, such as a browser app's; and JSON path indexes for Rask.Data's `HasJsonIndex`. Split out from Rask.SQLite so apps that only need the raw `Microsoft.Data.Sqlite` path (or run on mobile/AOT) don't pull in Entity Framework Core.

SQLite as the database of one server: a drop-in for `UseSqlite` that gives every connection the settings a web app needs, and makes text, moments and Guids compare as they do on SQL Server. A `RaskApp` does it for you.

```csharp
using Microsoft.EntityFrameworkCore;
using Rask.SQLite;

public sealed class NotesDb(DbContextOptions<NotesDb> options) : DbContext(options)
{
    public DbSet<Note> Notes => Set<Note>();
}

public sealed class Note
{
    public int Id { get; set; }

    public string Text { get; set; } = "";
}

public static class NotesWiring
{
    public static void Add(IServiceCollection services) =>
        services.AddDbContextFactory<NotesDb>((sp, o) => o.UseRaskSqlite(sp, p =>
        {
            p.BusyTimeout = TimeSpan.FromSeconds(10);
            p.Retry.Enabled = true;
        }));
}
```

```json
{ "Rask": { "ConnectionStrings": { "App": "Data Source=/data/app.db" }, "Sqlite": { "StrictTables": true } } }
```

`UseRaskSqlite` turns on write-ahead logging, foreign keys and a wait for the write lock on every connection the context opens. The settings are the table on this page, read from `Rask:Sqlite`; a callback runs after the section and wins. The file is the one named by `Rask:ConnectionStrings:App`, and `rask deploy` points the key at its volume. A host wired by hand with no key stops with its name.

## Tables that refuse the wrong type

SQLite lets the text `"lots"` into an `INTEGER` column. With `Rask:Sqlite:StrictTables` a table is created `STRICT` and the database refuses the write; a `RaskApp` and every scaffolded app have it on. It applies to tables created from then on. A column may use only `INT`, `INTEGER`, `REAL`, `TEXT`, `BLOB` or `ANY`: `HasColumnType("VARCHAR(50)")` is refused with the column named.

## One writer

Readers go on while a write runs, but writes take turns. A save that finds the lock held waits `BusyTimeout`, then fails with "database is locked". `Retry.Enabled` waits without holding a thread instead. Waiting does not make two people agree: two who open a row and save overwrite one another, and the `Version` of an aggregate is what makes the second save fail.

## How it compares

`UseRaskSqlite` registers these on every connection and creates the columns to use them:

| Collation | Compares |
|---|---|
| `RASK_TEXT` | text in the app's language, case aside and accents kept apart, in `=`, `IN`, `GROUP BY`, a unique index and `OrderBy` |
| `RASK_MOMENT` | two `DateTimeOffset` values by the instant: `10:00+01:00` equals `09:00+00:00` |
| `RASK_SEARCH` | case, accents, kana and width aside, for `x.Loosely()` in a query |
| `EF_DECIMAL` | a decimal by its number |

Keys and typed ids are `BINARY`, so an id compares byte for byte. A Guid is stored as lower-case text, the form `Guid.ToString()` writes, so a key and the column that points to it are equal in a join. A filter on a value inside a `ToJson()` column reads every row unless it is indexed: declare the path with `builder.HasJsonIndex(o => o.Meta.Status)` and a migration creates the index. Another provider refuses to start a context that declares one.

## Where the file lives

On the local disk of the machine that runs the app, one instance: the container's layer, a bind mount or a volume. Not on NFS, SMB or an Azure Files share, where write-ahead logging corrupts the file.

## When it is not enough

One writer and one machine are the limits. Move to `UseRaskPostgres` or `UseRaskSqlServer` and the aggregates and queries follow ([Databases and migrations](https://rask.sh/docs/migrations/)); [Litestream and snapshots](https://rask.sh/docs/sqlite-backups/) stay behind. A migration that changes a column rebuilds the table, so back the file up first. A WebAssembly app opens SQLite in its tab with a plain `UseSqlite("Data Source=app.db")` and `UseRaskFullTextSearch()`, and must not be published with `-p:WasmBuildNative=false`. Code with no EF Core is on [SQLite without EF Core](https://rask.sh/docs/sqlite-raw/).

## The common mistake

Opening the same file a second way, with a plain `UseSqlite` or a tool of your own. That connection has foreign keys off and no wait for the lock, and it fails or deletes without a complaint. The `sqlite3` shell also does not know `RASK_TEXT`: read the data through the app.

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Litestream__ExecutablePath`.

| `Rask:Litestream` | Default | |
|---|---|---|
| `ExecutablePath` | `"litestream"` | Path to the `litestream` executable. Set an absolute path to use a specific binary (e.g. `/usr/local/bin/litestream`). |
| `DatabasePath` |  | The SQLite database file to replicate — the same `Data Source` path your app opens. |
| `ReplicaUrl` |  | The replica URL Litestream streams to, e.g. `s3://bucket/db`, `gcs://bucket/db`, `abs://container/db`, or `file:///var/backups/db`. Required unless `ConfigPath` is set (which supplies databases and replicas itself). |
| `ConfigPath` |  | An optional path to a full `litestream.yml` config file. When set, the supervisor uses `-config` and ignores `DatabasePath`/`ReplicaUrl` for replication — use this for multiple databases or advanced replica settings (retention, sync interval, …). |
| `RestoreOnStartup` | `true` | Whether `RestoreSqliteFromLitestream` restores the database from its replica when the local file is missing (a fresh container/host). Restore never overwrites an existing local database. |
| `ShutdownGracePeriod` | `00:00:10` | How long `litestream` may take to copy the last writes as the app stops, before it is killed. |
| `RestartDelay` | `00:00:05` | The initial delay before restarting `litestream replicate` after it exits or crashes unexpectedly. Backs off exponentially up to one minute across consecutive failures. Set to `Zero` to retry immediately. |

| `Rask:Litestream:Verification` | Default | |
|---|---|---|
| `Enabled` | `false` | Whether the background verification service runs. `ISqliteBackupVerifier` is registered either way, so an operator endpoint can run a pass on demand without scheduling one. |
| `Interval` | `1.00:00:00` | How often the background service verifies. Every pass costs one restore's worth of egress, so this is a daily audit, not a liveness probe — liveness is `IsReplicating`, which is free. |
| `VerifyOnStartup` | `false` | Whether to verify once at startup, before the first `Interval` elapses. |
| `ReplicationGrace` | `00:00:10` | How long to wait after writing the sentinel before the first restore attempt, giving replication time to ship it. Sized so the common case costs exactly one restore rather than a failed attempt followed by a retry. |
| `PollInterval` | `00:00:15` | How long to wait between restore attempts once the sentinel has not arrived. **Every attempt is another restore, and another download**, so keep it coarse. |
| `Timeout` | `00:02:00` | The total budget for one verification pass, measured from the sentinel write. Exhausting it reports `Inconclusive` — "the sentinel had not shipped yet" — never a failure: replication lag is not a broken backup, and paging someone for it is how a verification job gets turned off. |
| `TempDirectory` |  | Where the restored copy is written. Never beside the live database: a stray `-wal`/`-shm` next to the real file is a hazard, and the whole directory is deleted after every pass. |

| `Rask:Snapshots` | Default | |
|---|---|---|
| `DatabasePath` |  | The SQLite database file to snapshot — the same `Data Source` path your app opens. |
| `DestinationDirectory` |  | The directory the default store writes snapshots to, created when it is missing. Required unless you register your own `ISqliteSnapshotStore`, for example one for object storage. |
| `Interval` | `06:00:00` | How often to take a snapshot. Must be positive. |
| `Retain` | `7` | How many of the most recent snapshots to keep; older ones are pruned. Must be at least 1. |
| `SnapshotOnStartup` | `false` | Whether to take one snapshot immediately at startup rather than waiting a full interval. |
| `BusyTimeout` | `00:00:30` | How long the backup connection waits on a locked database before giving up. |

| `Rask:Sqlite` | Default | |
|---|---|---|
| `StrictTables` | `false` | Whether migrations emit `STRICT` tables, so a column's declared type is enforced by SQLite rather than merely suggested. |
| `JournalMode` | `Wal` | `journal_mode`. |
| `Synchronous` | `Normal` | `synchronous`. |
| `ForeignKeys` | `true` | `foreign_keys` enforcement. |
| `BusyTimeout` | `00:00:05` | `busy_timeout` — how long a connection waits on a locked database before throwing `SQLITE_BUSY`. This is the single most effective setting against spurious "database is locked" errors under concurrent writers. |
| `CacheSize` | `2000` | `cache_size` — the per-connection page cache. Follows SQLite's sign convention: a **positive** value is a number of pages, a **negative** value is kibibytes. |
| `MmapSize` | `134217728` | `mmap_size` in bytes — memory-mapped I/O window. |
| `JournalSizeLimit` | `67108864` | `journal_size_limit` in bytes — caps how large the WAL is allowed to grow before being truncated at a checkpoint. |
| `TempStore` |  | `temp_store`. Set to `Memory` as a common performance extra if your temp objects fit in RAM. |
| `TrustedSchema` | `false` | `trusted_schema` — whether the schema may invoke functions that are not marked innocuous from views, triggers, index expressions and `CHECK` constraints. Turn it on only for a legacy schema that genuinely needs such a function. |
| `CellSizeCheck` | `true` | `cell_size_check` — verify b-tree cell sizes as pages are read. |
| `AnalysisLimit` | `400` | `analysis_limit` — the ceiling on how many index rows `PRAGMA optimize` samples per index. `0` means no limit, which on a large table can take a long time. |

| `Rask:Sqlite:Retry` | Default | |
|---|---|---|
| `Enabled` | `false` | Whether contended writes are retried by the execution strategy. |
| `Timeout` | `00:00:05` | How long to keep retrying a contended write lock before giving up and surfacing `SQLITE_BUSY`. |
| `PollInterval` | `00:00:00.0010000` | The constant wait between retries — the "fair interval". Keep it small: a uniform interval treats every waiter equally and minimises tail latency. |

## Install

```sh
dotnet add package Rask.SQLite.EntityFrameworkCore
```

The whole guide: https://rask.sh/docs/sqlite/
