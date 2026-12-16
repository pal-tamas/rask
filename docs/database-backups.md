# Database backups

Every Rask app's database is backed up the same way from the outside — `rask db backup`, `rask db restore`, a backup
before a deploy migrates — and each database does it with what it has:

| | SQLite | SQL Server | PostgreSQL |
|---|---|---|---|
| On demand | `rask db backup [--remote]`: a consistent copy of the file (Online Backup API / `VACUUM INTO`), pulled down | `rask db backup --remote`: a `COPY_ONLY` full backup, sent to the destination | `rask db backup --remote`: a `pg_dump` of the app's database, sent to the destination |
| Continuous | [Litestream](sqlite.md#continuous-backup-with-litestream) (`Rask:Litestream:ReplicaUrl`) + [snapshots](sqlite.md) | `Rask:Backups`: a full backup a day, the log every 15 minutes, by the app's own schedule | the box's: the server archives its WAL (15 minutes at most), a base backup and a dump of each database every night, by cron |
| Set up | — | `Rask:Backups` and the staging mount | `rask db backup --remote --setup [--yes]`, once per app |
| Restore | `rask db restore <file> [--remote]` | `rask db restore --remote [--at <time>]`: restored beside the database, checked, swapped in; the replaced one kept | `rask db restore --remote [--at <time>]`: the base backup replayed through the archived WAL, restored beside the database, checked, swapped in; the replaced one kept |
| List | your files | `rask db backups --remote` | `rask db backups --remote`, with the archive's health |
| Verify | Litestream's [verification](sqlite.md) | `rask db verify-backup --remote`, or weekly with `Rask:Backups:VerifyEvery` | `rask db verify-backup --remote`, and every Sunday night by cron |
| Before a deploy migrates | — | a `COPY_ONLY` backup, then the migrations **rehearsed** on a throwaway copy | a checked `pre-deploy` dump, then the migrations **rehearsed** on a throwaway copy |

SQL Server's and PostgreSQL's follow. SQLite's is in [the CLI's backup section](cli.md#backup-and-restore) and
[SQLite in production](sqlite.md).

## SQL Server

SQL Server Express has no SQL Server Agent, so nothing on the server schedules a backup — and a box should need no cron.
The app takes its own: once `Rask:Backups:Destination` is set, it backs the database up **whole** every day and **the log**
every 15 minutes between, each `WITH CHECKSUM` (every page checked as it is written), compressed by the server where its
edition can (Express and Web cannot, so Rask gzips the file instead), and sends each off the box. A box that is lost
costs at most a quarter of an hour.

```json
// appsettings.Production.json — or the same keys as environment variables (Rask__Backups__Destination, …)
{
  "Rask": {
    "Backups": {
      "Destination": "https://youraccount.blob.core.windows.net/backups/shop",
      "Sas": "sv=2023-11-03&ss=b&srt=co&sp=c&se=2036-01-01T00:00:00Z&sig=…",
      "Heartbeat": "https://hc-ping.com/your-check"
    }
  }
}
```

| Key | Default | What it is |
|---|---|---|
| `Destination` | — (nothing scheduled) | An Azure Blob container URL, with an optional folder (`…/backups/shop`), or a directory (a mounted disk) |
| `Sas` | — | The SAS the box writes with: **create permission only** (`sp=c`) |
| `ReadSas` | — | The SAS a restore, a listing or a verification reads with (`sp=rl`). Never kept by the running app: given for the one command |
| `Heartbeat` | — | A URL pinged after every scheduled run that left nothing unsent — a backup that stops is noticed by its silence |
| `FullEvery` | `1.00:00:00` | How often a whole backup is taken |
| `LogEvery` | `00:15:00` | How often the log is backed up between them — the most a lost box can cost |
| `Retention` | `30.00:00:00` | How long backups are kept: applied by Rask on a directory; on Azure Blob, by the storage account's lifecycle rule |
| `VerifyEvery` | — (off) | How often the newest backup is restored into a throwaway database and checked; needs `ReadSas` kept by the app |
| `Staging` | `/var/opt/mssql/backup` | Where the server writes a backup and the app picks it up — one directory mounted into both containers |
| `ServerStaging` | `Staging` | The same directory as the **server** sees it, when it is mounted elsewhere there |

`Rask:ConnectionStrings:Backups` is the login a restore, a verification and a rehearsal copy use: they create and drop
databases, so it needs `dbcreator`. It defaults to the app's own, which may back up (`db_owner`) but usually not restore.

### The box can add backups, never read, change or delete them

The SAS the app holds may only **create** blobs. Every write says `If-None-Match: *`, so even a credential that could
would never write over a backup — and one that can only create is refused nothing it needs, while a box that is broken
into cannot read your data back out of the backups, nor delete them. Make one for the container (Azure CLI):

```bash
az storage container generate-sas --account-name youraccount --name backups \
  --permissions c --expiry 2036-01-01 --https-only --auth-mode key -o tsv          # the box's: Rask__Backups__Sas
az storage container generate-sas --account-name youraccount --name backups \
  --permissions rl --expiry 2027-01-01 --https-only --auth-mode key -o tsv         # yours, at restore time only
```

**Retention is the storage account's**, since a create-only credential cannot delete: add a lifecycle rule that deletes
blobs in the container 30 days after they were created (Storage account → Data management → Lifecycle management, or
`az storage account management-policy create`). Each backup is a blob of its own, under `{database}/{yyyy}/{MM}/`, named
`{database}_{full|log|copy}_{yyyyMMddTHHmmssZ}[_{label}].{bak|trn}[.gz]`.

A backup that fails to go stays on the box, in the staging directory, and goes with the next run — of either kind,
oldest first — so a log backup missing from the destination never silently breaks the chain after it.

### The staging directory

`BACKUP DATABASE` writes to the **server's** disk, so the server and the app share one directory: the server writes the
backup, the app sends it. On a box where SQL Server runs in a container beside the app:

```bash
# once, on the box: the directory, owned by the server's user (10001) and the app's group (1654, the .NET images' app)
install -d -o 10001 -g 1654 -m 2770 /srv/mssql/shop/backup
docker run … -v /srv/mssql/shop/backup:/var/opt/mssql/backup mcr.microsoft.com/mssql/server:2025-latest
```

and the app mounts it at the same path through `.rask/deploy.json`:

```json
{ "volumes": ["/srv/mssql/shop/backup:/var/opt/mssql/backup"] }
```

The set-group-id bit (`2770`) makes every file the server writes there the app's group's, so the app can read and
delete what it sends; nothing else on the box can.

### Taking, listing, restoring, verifying

```bash
rask db backup --remote                                   # a COPY_ONLY full backup now, sent to the destination
RASK_BACKUP_READ_SAS='sv=…&sp=rl&sig=…' rask db backups --remote          # what the destination holds
RASK_BACKUP_READ_SAS='…' rask db restore --remote                         # the newest backup
RASK_BACKUP_READ_SAS='…' rask db restore --remote --at 2026-12-03T09:15:00Z   # to a moment, through the log
RASK_BACKUP_READ_SAS='…' rask db verify-backup --remote                   # restore the newest into a throwaway, check it, drop it
```

They run the app's own commands **inside its running container** (`docker exec`), with its own connection string and
settings — your machine needs no production secret. The read SAS reaches the container through an owner-only env file,
never a command line.

A **restore** never writes over the database. It plans from the backups' names (the newest whole backup at or before
the moment, then every log backup up to the one holding it), says the plan and asks, downloads them, restores them as a
new database beside the app's — `STOPAT` the moment, on the server's own clock — checks it, and only then swaps it in:
the app's connections are cut and come back to the restored database, and **the database it replaced is kept** as
`{database}_before_{stamp}` until you drop it (`dotnet App.dll rask db drop-copy <name>` in the container). A restored
database that fails its check is dropped and nothing is swapped.

The **check** — after a restore, and all of `verify-backup` — counts every table's rows exactly (`COUNT_BIG`), runs
`DBCC CHECKCONSTRAINTS` (a row that breaks a foreign key) and `DBCC CHECKDB` (a page that fails its check). With
`Rask:Backups:VerifyEvery = 7.00:00:00` and the read SAS kept by the app, the schedule does it weekly and logs the
report.

Locally, the same commands are the app's own: `dotnet run -- rask db backup`, `dotnet run -- rask db backups`, ….

### Before a deploy migrates: a backup and a rehearsal

When the new image brings migrations, `rask deploy` — while the running version still serves — first takes a
`COPY_ONLY` backup labelled `pre-deploy` (sent off the box like any other), then **rehearses** the migrations: the
running app restores a fresh `COPY_ONLY` copy of the database as `{database}_rehearsal_{stamp}` on the same server, the
new image's `rask db migrate` runs against that copy, and the copy is dropped either way. The database itself is
migrated only once the migrations passed on the copy; a backup or a rehearsal that fails stops the deploy with nothing
of the running version touched.

```
  Backed up demo to https://…/backups/demo/2026/12/demo_copy_20261203T091542Z_pre-deploy.bak.
Rehearsing 20261203000000_AddThings on a fresh copy of demo's database…
  Rehearsed on demo_rehearsal_20261203091544: the migrations apply. Migrating demo itself.
```

The rehearsal points the new image at the copy by rewriting the database in `Rask__ConnectionStrings__App` — so the
deploy must be given it with `--env`, as a CI deploy is; without it the deploy says it is not rehearsing. A rollback past
a migration that rewrote rows (`rask deploy rollback --accept-rewritten-data`) restores from the `pre-deploy` backup
first: `rask db restore --remote --at <the deploy's start>`.

## PostgreSQL

On PostgreSQL **the box** takes the backups, not the app. Continuous protection is the server archiving its WAL, and the
WAL is the whole server's: one server holds every app's database, so no one app can own it. The tools have to be the
server's own version, and the app's image has none. So `rask db … --remote` asks the running app where its database is
(`rask db where` in the container: `provider=postgres server=pg-rask database=shop`, never a password). It then runs the
CLI's own `pg-backup.sh` as root on the box over ssh, one step a call, as `rask db rehearse` does. The tools run inside
the server's container (`docker exec`), and the host sends what they wrote off the box.

### Setting the box up

```bash
RASK_BACKUP_DESTINATION='https://youraccount.blob.core.windows.net/backups' \
RASK_BACKUP_SAS='sv=…&sp=c&sig=…' RASK_BACKUP_HEARTBEAT='https://hc-ping.com/your-check' \
  rask db backup --remote --setup --yes
```

Run it once per app, and again whenever you like: it changes only what is not right yet, and ends with the same checks
`rask db backups --remote` prints. It does this:

- **The server's archiving**, set with `ALTER SYSTEM`: `archive_mode = on`, `archive_library = basic_archive` (the
  server's own crash-safe archiver, no shell in the path), `basic_archive.archive_directory = /backup/wal` and
  `archive_timeout = 15min`, so a lost box costs at most a quarter of an hour, as on SQL Server. `wal_level`
  (`replica`) and `data_checksums` are checked, not changed. `archive_mode` takes effect only when the server starts,
  and every app on it reconnects then, so the restart happens only with `--yes`. Without it, setup says what is pending.
- **Settings in `/etc/rask/pg-backup-<server>.env`** (root, 0600): the destination, the create-only SAS, the heartbeat
  and the databases backed up (this app's is added). The secrets travel in an owner-only file copied with scp, which
  the box removes once read. They never appear on a command line.
- **The script and its schedule**: `/usr/local/lib/rask/pg-backup.sh` and `/etc/cron.d/rask-pg-backup`.

The server's container needs the box's backup directory mounted at `/backup`. Rask does not create the server, so add
the mount where the server is made (`install -d -o 999 -g 999 -m 750 /srv/postgres/backup`, then
`docker run … -v /srv/postgres/backup:/backup postgres:19.x`). Setup refuses a server without it.

### Cron, here and only here

Rask's apps back themselves up on SQL Server, and a box should need no cron. PostgreSQL is the documented exception:
what has to run on a schedule (sending the archived WAL, the nightly base backup) belongs to the server, and the server
is shared by every app on it. No app's process can own it, and a deploy or a crashed app must not stop it. So cron does,
the way `/etc/cron.d/rask-pg-backup` shows (host time):

| When | Step | What |
|---|---|---|
| every 5 minutes | `ship` | the archived WAL compressed, everything not sent yet sent oldest first, the box's copies pruned, the heartbeat pinged |
| 02:15 | `base` | a base backup of the whole server (`pg_basebackup`, tar, zstd on the server, the WAL it needs inside), checked with `pg_verifybackup` |
| 02:35 | `dump-all` | a `pg_dump -Fc` of every registered database, checked with `pg_restore --list`; a dump waits at most a minute for a lock, so a migration never queues behind it |
| Sunday 04:00 | `drill` | `verify` of every registered database |

### Where it goes

On the box, under `/srv/postgres/backup` (the server's `/backup`): `wal/`, `base/<stamp>/`, `dump/`, and `ship/` (the
compressed WAL waiting to go). At the destination the same container and the same rules as SQL Server's: create-only,
`If-None-Match: *`, oldest first, and one that cannot go stays on the box and goes with the next run. Files past
256 MiB are uploaded in blocks.

```
<db>/<yyyy>/<MM>/<db>_{full|copy}_<yyyyMMddTHHmmssZ>[_<label>].dump
postgres-<server>/base/<yyyy>/<MM>/<stamp>/{base.tar.zst, backup_manifest, base.json}
postgres-<server>/wal/<timeline+log>/<segment>.zst      postgres-<server>/wal/history/<timeline>.history.zst
```

**Retention**: the box keeps two days of its own (and everything not sent yet). On Azure Blob the storage account's
lifecycle rule deletes after 30 days, as for SQL Server; a directory destination is pruned after `RETENTION_DAYS` (30).
There is no encryption beyond the storage account's own, as on SQL Server: the box's SAS can add a backup but never read one.

**The heartbeat** is pinged only after a run that left nothing unsent **and** found the archiver well (its last attempt
did not fail, at most ten segments waiting). A backup that stops, or an archive that stops, is noticed by its silence.

### Taking, listing, restoring, verifying

```bash
rask db backup --remote                                          # a dump of the app's database now, sent
RASK_BACKUP_READ_SAS='sv=…&sp=rl&sig=…' rask db backups --remote # its dumps at the destination, and the archive's health
rask db restore --remote                                         # the newest archived moment
rask db restore --remote --at 2026-12-03T09:15:00Z               # to a moment, through the archived WAL
rask db verify-backup --remote                                   # the newest dump restored, checked, dropped
```

**`verify-backup`** restores the newest dump (the box's own, or the destination's when it is newer and the read SAS is
given) as `<db>_verify_<stamp>`. It uses the database's own owner and locale, and the app's role owns every object. It
counts every table's rows, refuses a constraint that no row was checked against (`NOT VALID`), runs `pg_amcheck
--heapallindexed` (every page and every index entry), then drops the copy whatever happened. For a database of a few GB
it takes about five minutes.

A **restore** never writes over the database, as on SQL Server. The WAL is the whole server's, so a moment is reached in a
throwaway server: `restore` says its plan first (the newest base backup on the box that ended before the moment, then
the archived WAL) and asks, unless `--yes`. It then closes the WAL written so far and waits until it is archived, so the
moment just past is in it. The base backup is unpacked beside the backups, and the archived WAL linked beside it. A
container of the server's own image, with no network and no archiving, replays it up to the moment (`recovery_target_time`,
on the server's clock), or to its end without `--at`. The app's database is taken out of that server (`pg_dump |
pg_restore`) into `<db>_restore_<stamp>` beside it, with the database's owner, locale, grants and settings. It gets the
same check as `verify-backup`, and only then is it swapped in. Connections to the database are closed, its sessions
ended, and both renames are one transaction. The app reconnects to the restored one, and **the database it replaced is
kept** as `<db>_before_<stamp>`. Drop that one on the box when you no longer need it: `sudo
/usr/local/lib/rask/pg-backup.sh <server> drop-copy <db> <db>_before_<stamp>`. A restore that fails its check is
dropped, and nothing is swapped. The throwaway server and its files are removed whatever happened.

The restore reads **the box's own** base backups and WAL: two days of them (`KEEP_DAYS`). An older moment, or a box that
is gone, restores from the destination by hand: its `postgres-<server>/base/…` and `postgres-<server>/wal/…` are the same
files, compressed. A restore needs room beside the backups for the whole server's databases, and room for the restored
copy beside the database. It refuses a database name or a moment that is not plainly one before anything runs. The only
names it drops or renames are `<db>_<rehearsal|verify|restore|before>_<14 digits>`, and `<db>` itself only once its copy
checked.

### Before a deploy migrates

The same two steps as SQL Server's, done by the box. The running app answers where its database is. The box then takes a
`pg_dump` labelled `pre-deploy`, checked with `pg_restore --list` and sent like any other. Then it makes a fresh copy,
`<db>_rehearsal_<stamp>`, beside the database (`pg_dump | pg_restore`, owned by the app's role). The new image's `rask db
migrate` runs against that copy, and the copy is dropped either way. Production is migrated only once the migrations
passed on the copy. A dump, a copy or a rehearsal that fails stops the deploy, with nothing of the running version touched,
and so does a box not set up for backups yet (`rask db backup --remote --setup`).
