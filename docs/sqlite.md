# SQLite production pragmas (`Rask.SQLite`)

> **In practice:** [Tutorial Ch 8](tutorial/08-production-sqlite.md) · recipe [turn on production SQLite](recipes.md#turn-on-production-sqlite) · [cheat sheet](cheatsheet.md).

SQLite's stock configuration is tuned for a single embedded process, not a web app. Out of the box a
connection uses the rollback journal (not WAL), does **not** enforce foreign keys, has **no**
`busy_timeout`, and fsyncs on every commit — so the moment two requests write at once you get
`database is locked`, and a bad delete silently orphans rows. The fix is well understood: apply a tuned
pragma set to every connection. **`Rask.SQLite`** does exactly that, applied to every connection you
open, so you get correct, concurrent, production-ready SQLite by default.


## Why one server, no PaaS

Tuned like this, SQLite is a real production database, not a test double — and that changes the shape of
what one person has to run. The database is a **file on the same box as the app**: no separate database
tier to provision and pay for, no network hop on every query, no connection pool to a remote server to
size. Reads don't block the writer (WAL), writes wait politely instead of failing (`busy_timeout`), and
[continuous backup](#continuous-backup-with-litestream) streams the file off-box so durability doesn't
depend on that one machine. The result is the One Person Framework payoff: **one server runs the whole
product** — app, data, and background work — with nothing to rent or wire together. See
[the doctrine](one-person-framework.md) for the bigger picture, and
[Limitations & when to outgrow SQLite](#limitations--when-to-outgrow-sqlite) for the honest edges.

> Two packages: **`Rask.SQLite`** is the pragma engine — it depends only on `Microsoft.Data.Sqlite`, is
> reflection-free, and so works under trimming/AOT.
> **`Rask.SQLite.EntityFrameworkCore`** adds the one-line `UseRaskSqlite(...)` for EF Core (and pulls in
> `Microsoft.EntityFrameworkCore.Sqlite`, plus `Rask.Data` for the model-level declarations it translates).
> `Rask.SQLite` needs none of the rest of Rask.

## Install & wire it up

### Raw ADO.NET — `Rask.SQLite`

```bash
dotnet add package Rask.SQLite
```

```csharp
builder.Services.AddRaskSqlite();

// inject ISqlite, then:
await using var connection = await factory.CreateOpenAsync(ct);   // pragmas already applied
```

### Entity Framework Core — `Rask.SQLite.EntityFrameworkCore`

> Included in [`Rask.Server`](../README.md) — nothing to install.

`UseRaskSqlite` is a drop-in replacement for `UseSqlite` — it configures the provider *and* registers
the pragma interceptor:

```csharp
builder.Services.AddDbContextFactory<AppDb>((sp, o) => o.UseRaskSqlite(sp));
```

Both read the connection string from `Rask:ConnectionStrings:App` — which is why `UseRaskSqlite` takes the
service provider — and the pragma settings below from `Rask:Sqlite`:

```jsonc
// appsettings.json
{
  "Rask": {
    "ConnectionStrings": {
      "App": "Data Source=app.db"
    }
  }
}
```

A missing connection string is an error naming the key to set (`Rask:ConnectionStrings:App`, or
`Rask__ConnectionStrings__App` in the environment), never a file quietly opened wherever the process happens
to be running.

## The defaults

The defaults are the battle-tested production set for a web-facing SQLite database:

| Pragma | Default | Why |
|--------|---------|-----|
| `journal_mode` | `WAL` | readers don't block the writer — the big concurrency win |
| `synchronous` | `NORMAL` | the safe, fast pairing with WAL |
| `foreign_keys` | `ON` | SQLite leaves referential integrity **off** otherwise |
| `busy_timeout` | `5000` ms | wait out a write lock instead of throwing `database is locked` |
| `cache_size` | `2000` pages (~8 MB) | fewer disk reads per connection |
| `mmap_size` | `128 MiB` | memory-mapped I/O |
| `journal_size_limit` | `64 MiB` | cap WAL growth |
| `temp_store` | *unset* | left on disk by default; opt in with `SqliteTempStore.Memory` |
| `trusted_schema` | `OFF` | a schema can carry function calls in views, triggers, index expressions and `CHECK` constraints; `OFF` allows only functions marked innocuous |
| `cell_size_check` | `ON` | catches a corrupt b-tree page as it is read, instead of letting the damage reach your results |
| `analysis_limit` | `400` | bounds `PRAGMA optimize` to a few milliseconds per index |

Override any of them in `Rask:Sqlite`:

```jsonc
{
  "Rask": {
    "Sqlite": {
      "BusyTimeout": "00:00:10",
      "CacheSize": -20000,
      "TempStore": "Memory"
    }
  }
}
```

A callback runs after the section, so it wins — and it is where you set one to `null` to leave SQLite's own
default (`AddRaskSqlite(p => …)` takes the same callback):

```csharp
o.UseRaskSqlite(sp, p =>
{
    p.BusyTimeout = 10.Seconds;
    p.CacheSize = -20_000;              // negative ⇒ KiB, so 20 MB
    p.TempStore = SqliteTempStore.Memory;
    p.MmapSize = null;                  // leave SQLite's default
});
```

## Keeping the query planner honest — `PRAGMA optimize`

SQLite picks between indexes using statistics in `sqlite_stat1`, and **nothing updates that table on
its own**. A table that was small when it was last analysed — or was never analysed at all — keeps
handing the planner stale numbers, and it starts choosing badly. The classic symptom is a query that
was instant in development crawling in production against real data.

SQLite's own guidance is to run `PRAGMA optimize` before closing a long-lived connection, or
periodically in a long-running process. Rask's EF Core interceptor does it on `ConnectionClosing`,
which for a pooled connection means every return to the pool. It is cheap and self-limiting: it
analyses only what looks stale, bounded by `analysis_limit`, and does nothing when nothing has
changed. It is also best-effort — a connection being torn down must never fail because of an
optimisation — so errors from it are swallowed.

Raw ADO.NET users can call it directly:

```csharp
SqlitePragmas.Optimize(connection);
```

Set `AnalysisLimit = null` to switch the whole thing off, or `0` for no sampling limit (which on a
large table can take a long time).

## STRICT tables — making the store enforce your types

SQLite is dynamically typed. A column's type is an *affinity*, a preference, not a rule: the text
`"lots"` stores happily in an `INTEGER` column, and comes back later as a cast error, a mis-ordered
index, or a silently wrong result. EF Core's model keeps your C# honest, but nothing stops a direct
`INSERT`, an admin tool, a migration script or a legacy row from putting anything anywhere.

[STRICT tables](https://sqlite.org/stricttables.html) (SQLite 3.37+) close that off — the write is
rejected at the source instead. EF Core has no support for them, so Rask supplies a migrations SQL
generator:

```jsonc
{
  "Rask": {
    "Sqlite": {
      "StrictTables": true
    }
  }
}
```

(or `o.UseRaskSqlite(sp, o => o.StrictTables = true)` in code)

```sql
CREATE TABLE "Products" (
    "Id"    INTEGER NOT NULL CONSTRAINT "PK_Products" PRIMARY KEY AUTOINCREMENT,
    "Price" TEXT NOT NULL,
    "Name"  TEXT NOT NULL
) STRICT;
```

```text
sqlite> INSERT INTO Products (Price, Name) VALUES (9.95, 'ok');      -- fine
sqlite> UPDATE Products SET Id = 'lots';
Runtime error: cannot store TEXT value in INTEGER column Products.Id
```

**What it costs.** Every column must declare one of exactly six types — `INT`, `INTEGER`, `REAL`,
`TEXT`, `BLOB`, `ANY`. EF Core's default SQLite types are all in that set, so a normal model needs no
changes; an explicit `HasColumnType("VARCHAR(50)")` does. Rask checks this while generating the DDL and
names the table and column at fault, rather than leaving you with SQLite's own message, which names
only the type. Use `ANY` to exempt a single column.

**It is off by default, and on for new apps.** Strictness is a property of a table, decided when the
table is created — so turning it on affects tables created from then on, needs no migration, and
converting an existing table means rebuilding it. `rask new` therefore scaffolds it on in
`appsettings.json`, and a `RaskApp` defaults it on, where it is free; an existing database is the case where you have to weigh it.

`decimal` is unaffected: it is `TEXT` in SQLite, which STRICT allows, and it still orders through the
[invariant collation](data-access.md#does-sqlite-support-decimal).

## Text in the app's language

The app's culture decides how its text compares — `AddRask(culture: "hu")`, a `RaskApp`'s `c.Cultures`, a browser
app's `UseCulture`; English when it names none ([Data](data.md#app-wide-model-rules-one-iraskmodel)). Through
`UseRaskSqlite(...)` nothing more is said, and the database compares as the language does — case aside, accents kept
apart, in its alphabet — so the app's tests on SQLite mean what they would on SQL Server or PostgreSQL:

- every connection registers the collating sequence `RASK_TEXT` (`SqliteCollations.TextOrder`): the language compared
  through .NET's `CompareInfo`, ignoring case, kana and width and never accents;
- every text column of the model is created `COLLATE "RASK_TEXT"`, so `=`, `IN`, a unique index, `GROUP BY`,
  `DISTINCT` and a bare `ORDER BY` compare by it — `"csaba"` finds `Csaba`, a unique index refuses `CSABA` beside it,
  and `OrderBy(d => d.Name)` puts `Cukor` before `Csaba` in Hungarian;
- **an identifier is binary**: a primary, alternate or foreign key column of text, the tenant column and every typed
  id's column are created `COLLATE "BINARY"` — by type, never by name — so an id compares byte for byte, as on every
  other database; a bare `string` holding an id is text in the language;
- a collation does not reach a function, and EF Core writes `Contains` as `instr(…) > 0` and `StartsWith`/`EndsWith`
  as `LIKE` — which SQLite folds for ASCII alone. So the connection replaces `instr` and `like` with the culture's
  (SQLite lets an application redefine both): `Contains("árv")` finds `Árvíztűrő`, `EF.Functions.Like` keeps its
  `%`, `_` and `ESCAPE`, and `IndexOf` still counts characters from 1 as SQLite does. STRICT tables take the collation
  like any other.

**An existing database** gets the collations through its next migration (`dotnet ef migrations add`), which EF Core
writes as a rebuild of each table — SQLite cannot change a column's collation in place, so it copies the rows into a
new table and swaps it in. Back the file up first. A Guid an older build wrote in upper case is lowered by the first
migration after Rask kept every Guid as lower-case text ([one Guid text](#one-guid-text)).

What it costs. Each comparison is a managed callback, as `EF_DECIMAL`'s is, and a `LIKE` pattern cannot use an index
(it could not under SQLite's own `LIKE` either). The collation's name is in the schema: a tool that opens the file
without registering it — the `sqlite3` shell, a viewer — answers `no such collation sequence: RASK_TEXT` for those
columns. Rask's own connections always register it — `UseRaskSqlite` on a server, and `UseRaskFullTextSearch()` on a
browser app's plain `UseSqlite(BrowserSqlite.ConnectionString(…))`, which reads the language the browser host started
with, so every Rask SQLite compares alike (the invariant decimal order and `end - start` come with it there too). A
`UseSqlite` with neither leaves the columns as they are.

A search beside that order, [`x.Loosely()`](data.md#app-wide-model-rules-one-iraskmodel), compares case and accents
aside under a second collation every Rask connection registers, `RASK_SEARCH` (the invariant culture, ignoring case,
accents, kana and width — SQL Server's `Latin1_General_100_CI_AI`). It is written into the query alone, never the
schema, and `Contains`/`StartsWith`/`EndsWith` on it become `rask_search(text, value, how)`, a function registered with
it. A plain `UseSqlite` refuses `x.Loosely()` with the reason rather than comparing as the column does.

## Moments that compare as SQL Server does

EF Core stores a `DateTimeOffset` as text with its offset and then refuses to order or compare it: text order is not
time order across offsets. Through `UseRaskSqlite(...)` every `DateTimeOffset` column is created
`COLLATE "RASK_MOMENT"` (`SqliteCollations.MomentOrder`), registered on every connection: two values compare by their
UTC instant, so `OrderBy`, `=`, `<`, `Min`/`Max`, `GROUP BY` and a unique index answer as SQL Server's
`datetimeoffset` does — `10:00+01:00` equals `09:00+00:00`. The stored text is EF Core's own, every tick and the offset
kept; a property with a converter of the app's own keeps its column. Like `RASK_TEXT`, the name is in the schema, a
tool without it answers `no such collation sequence: RASK_MOMENT`, and a plain `UseSqlite` leaves the columns as they
are. What each database keeps of a date: [Dates and moments](data.md#dates-and-moments-what-each-database-keeps).

## One Guid text

SQLite has no Guid type, so a `Guid` is `TEXT` — and EF Core writes it in **upper** case while .NET, PostgreSQL's
`uuid::text` and every JSON writer use lower case. Rask keeps every Guid on SQLite as **one** text, lower case, the 36
characters of `Guid.ToString()`: a plain `Guid` and `Guid?`, a typed id over a Guid (`record struct OrderId(Guid Value)`),
a value object holding one, and Rask's own tables (jobs, outbox, auth, storage, cache, `logs.db`). So a key and the
column that refers to it compare equal in a join, a foreign key, a `Contains`, a `NOT EXISTS` and a raw `FromSql`, and
a version-7 id still sorts by the time it was made. Every parameter and literal is sent the same way, a `Guid` handed
to `FromSql($"… {id}")` or `ExecuteSql` included. SQL Server's `uniqueidentifier` and PostgreSQL's `uuid` are binary
and unchanged.

It holds in every Rask context — a `RaskDbContext`, a read face, and a plain `DbContext` on `UseRaskSqlite` holding a
battery's tables. A plain `DbContext` on a plain `UseSqlite` keeps EF Core's upper case.

**An existing database** written in upper case is lowered once by its **next migration**: `rask db add` (or
`dotnet ef migrations add`) writes one exclusive step, `UPDATE t SET c = lower(c) WHERE c <> lower(c)` for each Guid
column, with the foreign keys deferred to its commit — the snapshot then records each column as lower-case text, so it
never runs again. Until it is added, the app's start stops at the pending model change instead of missing rows by
their id. SQL Server and PostgreSQL apps get no such migration. Rask's own `logs.db` is lowered by its own schema
upgrade on the first write after the upgrade (about 0.7 s for 100,000 entries; its search index is untouched).

## Full-text search — FTS5 through EF Core

SQLite ships a real full-text engine, [FTS5](https://sqlite.org/fts5.html) — compiled into the SQLite build
Rask uses on the server **and** in the browser — but EF Core has no support for it at all. Rask adds it:
declare the index on the model, and search it from LINQ, ranked, word-aware and diacritic-insensitive.

```csharp
builder.HasFullTextSearch(p => new { p.Title, p.Body });   // in the entity's configuration

var page = await Post.Search(query).Take(20);   // best match first
```

`UseRaskSqlite(...)` registers the migration SQL that builds the FTS5 index and the triggers keeping it
current, the query translation and the `highlight`/`snippet` functions — inert until an entity declares an
index, and composing with `STRICT` tables and non-overlapping ranges. A plain `UseSqlite`, such as a browser
app's, adds search alone with `UseRaskFullTextSearch()`. The same declaration also works on PostgreSQL.

What the user can type, highlighting matches, the tokenizers, how the index stays current and what it costs:
**[Full-text search](full-text-search.md)**.

## Indexing a value inside a JSON column

EF Core maps an owned type with `ToJson()` to one JSON column and translates a filter on a value inside it — but
SQLite answers that filter by reading every row, because nothing indexes the value. `HasJsonIndex` does:

```csharp
builder.OwnsOne(o => o.Meta, meta => { meta.ToJson(); meta.OwnsOne(m => m.Address); });
builder.HasJsonIndex(o => o.Meta.Status)            // "Meta" ->> 'Status'
       .HasJsonIndex(o => o.Meta.Address.City);     // "Meta" ->> '$.Address.City'

var open = await db.Orders.Where(o => o.Meta.Status == "open").ToListAsync();   // SEARCH … USING INDEX
```

SQLite uses an expression index only for the **same** expression, so the index is written exactly the way EF writes
the filter — and EF spells a top-level value (`'Status'`) differently from a nested one (`'$.Address.City'`); the
tests pin the query plan of EF's own SQL, not the DDL. Like the rest of this page, it arrives through a migration:
adding, changing or removing a declaration is a migration of its own, and a migration that rebuilds the table
rebuilds the index with it. The index is named as Rask names one — `ix_`, the table, the column, then the path in
snake case, its steps joined by `.` (`ix_orders_meta_status`, `ix_orders_meta_address.city`) — and cut to 63 bytes
like every other name; a table built under the older `IX_Orders_Meta.Status` gets the new name with its next
migration. A path that does not lead through a `ToJson()` navigation to a value is an error when
the migration is built, naming the path. SQLite only for now — on another provider `AddRaskData` refuses to boot a
context that declares one, rather than let the filter scan without saying so.

## How long between two dates

EF Core's SQLite provider cannot translate `end - start` between two dates, so `UseRaskSqlite(...)` does:
`OrderBy(n => n.EndDate - n.StartDate)`, `Where(n => n.EndDate - n.StartDate > 90.Minutes)` and
`(n.EndDate - n.StartDate).TotalHours` run in the database, as whole microseconds from
`unixepoch(x, 'subsec')`. EF Core stores a date as text and SQLite reads three fractional digits of it, so the
length is exact to the millisecond; a `DateTimeOffset`'s stored offset is read, so lengths are measured in UTC. The
same query runs on SQL Server and PostgreSQL: [How long between two dates, in a query](data.md#how-long-between-two-dates-in-a-query).

## Why it hooks connection-open (not startup)

Only `journal_mode=WAL` persists in the database file header. Every other pragma
(`foreign_keys`, `busy_timeout`, `synchronous`, `cache_size`, …) is **per connection** and does not
survive the connection closing. Because `Microsoft.Data.Sqlite` **pools** connections, a reused
connection is a fresh open with the stock per-connection defaults — so the pragmas must be re-applied
on *every* open. `Rask.SQLite` does exactly that: an EF Core `ConnectionOpened` interceptor
(`RaskSqliteConnectionInterceptor`) and, for raw ADO.NET, a `StateChange` hook on the factory's
connections. Running them once at startup would silently lose them on the next pooled connection.

## Transactions: `BEGIN IMMEDIATE` + a non-blocking, fair-interval retry

The other half of the concurrency story is *how* you take the write lock. A deferred `BEGIN`
becomes a reader on its first `SELECT` and only upgrades to a writer on its first write — so two
read-then-write transactions can each hold a read lock and then dead-lock trying to upgrade. That
`SQLITE_BUSY` is **unretryable**: SQLite doesn't even invoke the busy handler, because retrying can
never win. `BEGIN IMMEDIATE` takes the write lock up front, turning that dead-lock into a plain,
waitable lock wait.

The established fix is to wait on that lock with a busy handler that **yields instead of blocking**,
retrying at a **constant 1 ms interval** (not exponential backoff, which has far worse tail latency).

On .NET the *mode* half is already handled for you. Microsoft.Data.Sqlite composes its begin statement as
`IsolationLevel == Serializable && !deferred ? "BEGIN IMMEDIATE;" : "BEGIN;"`, and ADO.NET's default
isolation is `Serializable` — so a transaction opened through the driver, or through EF Core (which asks
for `Unspecified`, normalised to `Serializable`), **already takes the write lock up front**. Many
SQLite drivers default to a deferred begin and have to be told otherwise; this one does not, so nothing in
Rask has to ask for the mode. What `Rask.SQLite` adds is the other half — the
*waiting*: a busy handler that frees the thread instead of blocking it.

### Raw ADO.NET — genuinely non-blocking

`InImmediateTransaction` runs your work inside a `BEGIN IMMEDIATE` transaction and
acquires the write lock through the raw `sqlite3` handle with the native busy handler off — so the
only waiting is an `await Task.Delay` at the fair interval, which **frees the thread** rather than
blocking it inside native code. It commits when your callback returns and rolls back if it throws:

```csharp
await factory.InImmediateTransaction(async (connection, ct) =>
{
    await using var cmd = connection.CreateCommand();
    cmd.CommandText = "INSERT INTO WriteLogs (Note) VALUES ($note);";
    cmd.Parameters.AddWithValue("$note", note);
    await cmd.ExecuteNonQueryAsync(ct);
});
```

Tune the retry in `Rask:Sqlite:Retry` (defaults: 5 s timeout, 1 ms interval):

```jsonc
{
  "Rask": {
    "Sqlite": {
      "Retry": {
        "Timeout": "00:00:10",
        "PollInterval": "00:00:00.001"
      }
    }
  }
}
```

or in code, which wins over the section:

```csharp
builder.Services.AddRaskSqlite(o => o.Retry.Timeout = 10.Seconds);
```

For a transaction you drive yourself, `connection.BeginImmediate()` gives you a `SqliteTransaction`
that took the write lock up front. It spells out at the call site what `BeginTransaction()` already does
by default — the value is that it says so, and cannot quietly become deferred if someone passes an
isolation level later. Its wait blocks the thread inside Microsoft.Data.Sqlite, so use
`InImmediateTransaction` when you want the non-blocking retry.

Because the lock is taken through the pooled native handle, the path is defensive about connection
reuse: it clears a leaked transaction before **every** `BEGIN IMMEDIATE` attempt, and never hands a
mid-transaction handle back to the pool. Before every attempt rather than once, because a transaction can
appear between passes as well as arrive with the handle — an extended `SQLITE_BUSY` (`BUSY_SNAPSHOT`,
`BUSY_RECOVERY`, which the primary result code hides) can leave `BEGIN`'s own transaction open, and
retrying `BEGIN` inside it fails with the non-retryable "cannot start a transaction within a transaction".
Both rollbacks — the one before each attempt and the one that cleans up on the way out — go through the
same retry, so a rollback blocked by a still-active statement costs a pass instead of poisoning the next
lease. If a statement genuinely fails it throws a `SqliteException` carrying the extended result code, the
autocommit state on entry to the attempt and the attempt number, so a rare failure is attributable rather
than an opaque `SQLite Error 1: 'not an error'` — and so a failure on the hundredth pass reads differently
from one on the first.

**Your callback can run more than once.** SQLite may roll a transaction back *on its own* when a
contended `COMMIT` is answered with `SQLITE_BUSY` — `sqlite3_get_autocommit` is the only way to find
out, and the transaction is simply gone. Retrying the `COMMIT` alone would then meet "cannot commit - no
transaction is active", so the whole transaction is run again from `BEGIN` instead, because everything
the callback wrote went with the rollback. Re-running stops at the same `Timeout`, measured from entry,
after which the loss is surfaced as a `SqliteException` with SQLite's own `SQLITE_ABORT_ROLLBACK`. So:

- Build the callback's commands from state it is **handed**, not state it consumes, so a second pass
  writes the same rows.
- Keep side effects that must not repeat — sending mail, calling a service, incrementing a counter in
  memory — **outside** the transaction.
- Do not issue `COMMIT`, `ROLLBACK` or `END` inside the callback. If the transaction ends while the
  callback is running, whether its writes were kept or discarded cannot be told apart, so that case is
  reported rather than retried.

### Entity Framework Core — opt-in retry strategy

Set `Retry.Enabled` to register a fair-interval execution strategy so `SaveChanges` and queries retry on
`SQLITE_BUSY`/`SQLITE_LOCKED` — `"Rask": { "Sqlite": { "Retry": { "Enabled": true } } }` in
`appsettings.json`, or in code:

```csharp
o.UseRaskSqlite(sp, o => o.Retry.Enabled = true);
```

Enabling it turns SQLite's native busy handler off (`busy_timeout=0`) and lowers
Microsoft.Data.Sqlite's own command timeout so the async strategy owns the waiting. Two caveats:

- EF Core issues every command through Microsoft.Data.Sqlite, whose busy-retry is synchronous, so a
  contended attempt can block a thread for up to ~1 s before the fair-interval strategy takes over.
  The raw path above has no such floor.
- **You do not have to ask for `IMMEDIATE` here.** Every transaction EF Core opens on SQLite is already
  `BEGIN IMMEDIATE` — the implicit `SaveChanges` one and `Database.BeginTransaction[Async]()` alike (see
  [above](#transactions-begin-immediate--a-non-blocking-fair-interval-retry)). So the lock-upgrade
  dead-lock does not arise on the EF path and there is nothing to wrap. The one deferred trapdoor is
  asking for it: `BeginTransaction(IsolationLevel.ReadUncommitted)`, or Microsoft.Data.Sqlite's
  `deferred: true` overload. All of this is pinned by `RaskSqliteTransactionModeTests` so a driver change
  cannot quietly invalidate it.

> **The read-then-write hazard on the EF path is a different one.** The usual pattern reads *outside* any
> transaction — query, mutate the tracked entity, `SaveChanges` — so there is no read lock to upgrade, but
> equally no protection against another writer having changed the row in between. That is a **lost
> update**, not `SQLITE_BUSY`, and the fix is a concurrency token (`IsConcurrencyToken()` / `[Timestamp]`),
> not a transaction mode. Reading *inside* `Database.BeginTransaction()` closes the window instead, and
> costs you the write lock for the duration of the read.

## Load-test numbers

Everything above is a claim. This section is the evidence: a load harness
(`tests/Rask.Benchmarks.Sqlite`) drives sustained concurrent load against a real database file and
reports throughput, tail latency and error counts. Numbers below are one machine (Apple M4, .NET 10, SSD),
15s per level. Your absolute numbers will differ; the *relationships* are the point, and they are all measured
in the same process on the same box in the same run.

> **How to read these.** The harness is closed-loop — each virtual user (VU) keeps one operation in flight —
> so latency is service time under N concurrent clients. Reproduce any row with
> `dotnet run -c Release --project tests/Rask.Benchmarks.Sqlite -- all`.

### Writes: who waits, and how badly

One `INSERT` per operation, all four write paths against one WAL database.

| VUs | path | ops/s | p50 | p99 | **max** |
|----:|------|------:|----:|----:|--------:|
| 1 | `InImmediateTransaction` | 74,145 | 0.01 ms | 0.02 ms | 30 ms |
| 1 | `BEGIN IMMEDIATE` + `busy_timeout` | 93,800 | 0.01 ms | 0.02 ms | 32 ms |
| 32 | `InImmediateTransaction` | 68,958 | 0.01 ms | 16 ms | **174 ms** |
| 32 | `BEGIN IMMEDIATE` + `busy_timeout` | 18,186 | 0.03 ms | 0.05 ms | **15,937 ms** |
| 128 | `InImmediateTransaction` | 43,441 | 0.01 ms | 68 ms | **408 ms** |
| 128 | `BEGIN IMMEDIATE` + `busy_timeout` | 16,772 | 0.03 ms | 0.68 ms | **15,837 ms** |

Two honest results here, and neither is "the new thing wins everywhere":

- **Uncontended, the native path is faster** (94k vs 74k ops/s). Taking the lock through the raw handle and
  running a managed retry loop is not free. If you have exactly one writer, you are paying ~21% for
  insurance.
- **Contended, the native path's *median* still looks great** — its p50 and p99 beat the non-blocking path,
  because most writers take the lock immediately. The distribution is **bimodal**: the ones that don't get
  stuck behind a thread-blocking wait for nearly **16 seconds**. The non-blocking path trades a worse p99 for
  a worst case that stays bounded (174 ms at 32 VUs, 408 ms at 128) — a **~92× better max** — while also
  sustaining ~3.8× its throughput at 32 VUs.

That is the trade the fair-interval retry actually makes: **not more throughput, a bounded tail** — plus the
freed thread, which a database-only benchmark cannot show but a web server feels (see
`SqliteConcurrencyStressTests`, where 400 writers complete on an 8-thread pool). If your p99 matters more
than your p99.9 and you never starve threads, `busy_timeout` alone is defensible. If a 15-second request is
unacceptable, it is not.

### Readers really do not block the writer

The headline WAL claim, with the control it needs — the same reads in `DELETE` (rollback-journal) mode, which
is what SQLite does if you don't set `journal_mode`:

| readers | journal | writer? | ops/s | p99 |
|--------:|---------|---------|------:|----:|
| 32 | WAL | no | 535,877 | 0.34 ms |
| 32 | WAL | **yes** | **283,936** | **1.17 ms** |
| 32 | DELETE | **yes** | **2,989** | **236 ms** |
| 128 | WAL | no | 460,200 | 4.39 ms |
| 128 | WAL | **yes** | **393,744** | **4.91 ms** |
| 128 | DELETE | **yes** | **2,553** | **1,039 ms** |

With WAL, a writer hammering the same file costs readers ~47% of throughput at 32 readers (and only ~14% at
128), leaving p99 near the idle baseline. Without it, the same readers collapse to **~1%** of their WAL
throughput with a p99 two to three orders of magnitude worse — readers and the writer take turns excluding
each other. This one pragma is worth **~95×** on read throughput under a concurrent writer at 32 readers,
and **~154×** at 128.

### Realistic web traffic: ~90% reads, 10% writes

10,000 seeded rows, a list page (`ORDER BY created_at DESC LIMIT 20`) plus a row fetch for reads, an insert
for writes:

| VUs | path | ops/s | p50 | p99 |
|----:|------|------:|----:|----:|
| 32 | raw ADO | **99,054** | 0.02 ms | 10 ms |
| 32 | EF Core | **26,273** | 0.09 ms | 0.86 ms |
| 128 | raw ADO | 52,765 | 0.09 ms | 65 ms |
| 128 | EF Core | 32,610 | 0.19 ms | 151 ms |

**One process, one file, one disk: ~99k operations/second of realistic mixed traffic at a p99 of 10 ms**, or
~26k/second through EF Core. For scale, that is far past what a single application server will ask of it —
which is the point: SQLite is not the bottleneck you should be designing around.

> One caveat reported rather than buried: the EF mixed arm can rarely throw `SQLITE_BUSY` from
> `SqliteConnection.Close()` — i.e. from *disposing* the `DbContext`, after the work has committed. **This is
> not lock contention, and `busy_timeout` cannot fix it.** When Microsoft.Data.Sqlite returns a pooled
> connection it runs `Deactivate()`, which *un-registers EF Core's built-in helper functions* (`ef_add`,
> `regexp`, the `EF_DECIMAL` collation, …) via `sqlite3_create_function(name, null)`. SQLite refuses that with
> `SQLITE_BUSY` — *"unable to delete/modify user-function due to active statements"* — if any prepared
> statement is still active on the connection, which happens when a reader was GC-collected but its statement
> finalizer has not run yet (`Close()` only finalizes commands it still holds a live reference to). Heavy
> concurrent read/write churn plus a gen2 GC at the wrong instant is what surfaces it. It is an upstream
> Microsoft.Data.Sqlite pool-return behaviour, present for any EF Core SQLite app that registers functions —
> not specific to Rask, and the raw ADO path (no EF functions) shows nothing equivalent. If it bites you,
> `Pooling=False` on the connection string removes it (no pooled return means no `Deactivate`), at the cost of
> re-applying the pragmas on every open. Full deterministic reproduction and analysis are in the harness
> [baselines README](../tests/Rask.Benchmarks.Sqlite/Baselines/README.md).

### Under a sustained soak

32 VUs of mixed traffic for 90 seconds, sampled per 10-second window:

- **The WAL sawtooths and stays small.** It peaked at ~24 MiB against a ~27 MiB database, and latency stayed
  flat. SQLite auto-checkpoints at ~1,000 pages (~4 MB), so `journal_size_limit`'s 64 MiB cap **never
  engages** in a healthy database. It is insurance, not a working limit.
- **A single leaked read transaction is what actually kills you.** Hold one `BEGIN; SELECT …;` open for the
  run and the WAL grows to **3.16 GB in 90 seconds** — against a 0.5 MiB database. A reader pins the WAL's
  oldest needed frame, checkpointing cannot reclaim, and **`journal_size_limit` does not stop it**: that
  limit truncates the WAL *after* a checkpoint, so it cannot cap growth while a checkpoint can't run. This is
  correct SQLite behaviour, and the reason a long-running report or a forgotten transaction is a disk-space
  incident. It truncates back the moment the reader commits.

### One database file, or several?

Rask maps the [cache](cache.md), the [job queue](jobs.md), [mail](mail.md) and your own tables into one
`DbContext`, so they share one file. SQLite's write lock is per *file*, so the obvious worry is that the
cache purge sweep and the job-claim batch take the lock a request needs. The alternative is to give the
cache and the queue their own files. This measures what that is worth.

Both arms carry **identical** background churn on their own threads — cache writes, the purge sweep,
enqueues, and a 100-row claim batch — while app writers do the same `INSERT` as `raw-nonblocking` above.
The only difference is whether the churn lands in the app's file or beside it. `idle` runs the batteries at
their shipped defaults (`PollInterval` 5s, `SweepInterval` 5min, so the sweep never fires in the window);
`busy` is ~500 cache writes/s and ~500 enqueues/s with the sweep compressed to 2s so it is actually
observed. 60s per level, same machine as above.

**Read the `idle` pair first — it is the control.** Those two arms differ only in topology under almost no
churn, so the gap between them *is* the noise floor, and nothing smaller than it counts as a result.

| VUs | arm | ops/s | p99 | p99.9 | max |
|----:|-----|------:|----:|------:|----:|
| 1 | one-file-idle | 78,314 | 0.03 ms | 0.70 ms | 57.70 ms |
| 1 | split-idle | 77,660 | 0.03 ms | 0.72 ms | 111.03 ms |
| 1 | one-file-busy | 70,356 | 0.03 ms | 0.87 ms | 402.73 ms |
| 1 | split-busy | 68,030 | 0.03 ms | 0.79 ms | 380.04 ms |
| 8 | one-file-idle | 67,757 | 1.22 ms | 22.43 ms | 182.79 ms |
| 8 | split-idle | 72,215 | 1.29 ms | 20.51 ms | 133.75 ms |
| 8 | one-file-busy | 43,003 | 2.71 ms | 28.76 ms | 1,338 ms |
| 8 | split-busy | 48,468 | 2.29 ms | 26.32 ms | 1,870 ms |
| 32 | one-file-idle | 62,518 | 17.64 ms | 52.36 ms | 205.98 ms |
| 32 | split-idle | 68,445 | 16.16 ms | 47.11 ms | 297.31 ms |
| 32 | one-file-busy | 65,133 | 16.60 ms | 47.84 ms | 429.80 ms |
| 32 | split-busy | 66,268 | 16.66 ms | 46.86 ms | 147.43 ms |

**The split does not pay for itself here.** The control pair disagrees by up to 9.5% on throughput and by
~2× on max, and *every* `busy` difference sits at or below that floor — 3.3% the wrong way at 1 VU, 12.7%
in favour at 8, 1.7% in favour at 32, with the max column contradicting itself between levels. There is no
effect to report, only variance.

**The interesting number is the one both arms share.** At 8 VUs the churn costs throughput either way —
67,757 → 43,003 on one file, 72,215 → 48,468 on three. If that cost were the shared write lock, splitting
the file would have recovered it; splitting the file recovered nothing. So it is not lock contention. It is
the writes themselves: the same disk, the same page cache, the same fsync budget. **Splitting the file does
not split the disk.**

Two honest limits on this. The harness is closed-loop, and its writers reach ~70k inserts/s — far above any
real app — so the batteries are only ~1.4% of the write volume here, where in a real app the ratio inverts.
That is exactly why the shared-cost decomposition above is the load-bearing result and the per-arm deltas
are not: the decomposition holds whatever the ratio, because the split arm shares no lock at all and still
paid the same price. And the app file's WAL cannot be read as evidence either way — at these write rates the
app alone pins it at the 64 MiB `journal_size_limit` (`split-busy` @ 8 VUs does exactly that, with nothing
but app writes in the file).

What splitting *does* change is size, and that is arithmetic rather than a discovery: the cache table has to
live somewhere, and on one file it lives in the file you replicate. The app database measured 170.5 MiB
against 101.7 MiB on the idle pair — a ~69 MiB cache table sitting inside the thing Litestream ships and
`rask db backup` copies. If you split, split for that, for per-file pragmas (a lost cache is a cache miss,
so it can afford `synchronous=Off`), or to be able to delete a cache file without touching business data.
Not for latency.

One table can never move: the [outbox](outbox.md) writes on the same `DbContext` as the business change so
the two commit together, which is the entire guarantee.

Reproduce with `dotnet run -c Release --project tests/Rask.Benchmarks.Sqlite -- split --vus 1,8,32
--duration 60`.

## Continuous backup with Litestream

WAL mode (now on by default) is exactly what [Litestream](https://litestream.io) needs to
continuously replicate a SQLite database to object storage. The companion package
**`Rask.SQLite.Litestream`** supervises the Litestream sidecar from inside your app — no separate
container to orchestrate:

> Included in [`Rask.Server`](../README.md) — nothing to install.

```csharp
builder.Services.AddRaskSqliteLitestream();

builder.Services.AddDbContextFactory<AppDb>((sp, o) => o.UseRaskSqlite(sp));

var app = builder.Build();

// Restore from the replica BEFORE opening the DB — a no-op if the file already exists locally.
await app.Services.RestoreSqliteFromLitestream();

// ... EnsureCreated / migrate / seed ...
app.Run();
```

```jsonc
// appsettings.json
{
  "Rask": {
    "ConnectionStrings": {
      "App": "Data Source=/data/app.db"
    },
    "Litestream": {
      "ReplicaUrl": "s3://my-bucket/app"     // or gcs://, abs:// (Azure Blob), file:///backups/app
      // "ExecutablePath": "/usr/local/bin/litestream"   // if it isn't on PATH
    }
  }
}
```

The database it replicates defaults to the file behind `Rask:ConnectionStrings:App`; set
`Rask:Litestream:DatabasePath` only to replicate a different one. Where the replica lives is usually the
deployment's decision rather than the repository's, so it tends to arrive as `Rask__Litestream__ReplicaUrl`
in the environment. A callback — `AddRaskSqliteLitestream(o => …)` — runs after the section and wins.

`AddRaskSqliteLitestream` registers a hosted `BackgroundService` that runs `litestream replicate` for
the lifetime of the process and stops it on shutdown — sending a graceful interrupt so the last WAL
frames flush before a force-kill (`ShutdownGracePeriod`, default 10s) — one rung of
[the shutdown ladder](deployment.md#the-shutdown-ladder), which it must fit inside or the host stops
waiting for it. The `litestream` binary is
driven through [CliWrap](https://github.com/Tyrrrz/CliWrap); a backup failure is logged at `Critical`
but never crashes the app it protects. Point `ConfigPath` at a full `litestream.yml` for multiple
databases or custom retention.

### Checking that backups are running — and that they restore

A `Critical` log line tells you when replication broke; nothing tells you it's *healthy*. Resolve the
`LitestreamStatus` singleton to read that directly:

```csharp
app.MapGet("/health/backup", (LitestreamStatus status) => new { status.Current, status.Verification });
```

| Property | Meaning |
| --- | --- |
| `IsReplicating` | `true` while `litestream replicate` is running. Continuous backup only protects you while this is true. |
| `LastStartedAt` / `LastExitedAt` | When the current (or most recent) run started and ended, UTC. |
| `RestartCount` | How many times replication has been restarted. Above zero means backups were interrupted; **climbing means they're flapping**. |
| `LastExitCode` | The exit code of the most recent run — `null` if it never launched. |
| `LastError` | Why the most recent run failed to launch, if it did. |

A clean shutdown isn't a failure: it clears `IsReplicating` without counting a restart.

#### "Running" is not "restorable"

Every field in that table is a fact about the **local child process**. A replica silently writing to the
wrong prefix, a bucket whose credentials were rotated to read-only, a `-config` file pointing at a
database nobody writes to any more — all of them keep `IsReplicating` true and `RestartCount` flat, and
all of them are discovered at the one moment that matters, which is the restore.

Verification proves the round trip instead of assuming it: write a sentinel into the live database, wait
for replication to carry it, restore the replica **to a temporary path**, and check the sentinel came
back.

```jsonc
{
  "Rask": {
    "Litestream": {
      "ReplicaUrl": "s3://my-bucket/app",
      "Verification": {
        "Enabled": true,              // off by default — see the cost note
        "Interval": "1.00:00:00"      // a daily audit, not a health poll
      }
    }
  }
}
```

`status.Verification` is `null` until a pass has run — which means *nobody has checked*, not *the backup
is fine* — and then reports:

| Property | Meaning |
| --- | --- |
| `Outcome` | `Verified`, `Inconclusive`, `Failed`, or `Skipped`. |
| `LastVerifiedAt` | When the backup was last **proven restorable**. **This is the field to alert on.** |
| `LastAttemptedAt` | When the most recent pass finished, whatever it concluded. |
| `ReplicationLag` | How long the sentinel took to reach the replica on the last good pass. Creeping towards `Timeout` is your early warning. |
| `LastError` | Why the last pass was inconclusive or failed. |

Three outcomes, not two, and the distinction is the whole point: **`Inconclusive` means the sentinel had
not shipped yet** — replication lag, not a broken backup. Paging on that is how a verification job gets
switched off, so alert on a `LastVerifiedAt` that stops moving instead. `Failed` is the real alert: the
restore itself failed, or it came back without the sentinel.

> **A verification pass costs a restore.** On S3/GCS/Azure that is a real download and a real egress
> bill, which is why it is opt-in, defaults to daily, and must not be wired to an endpoint anything can
> poll. `ISqliteBackupVerifier` is registered whether or not the schedule is on, so you can also trigger
> a pass by hand — from an admin action, or after a deploy that changed the replica configuration.

The sentinel is one upserted row in a `__rask_backup_probe` table (the same row every time, so a database
probed daily for a year is one row heavier), written through the non-blocking busy-retry so it waits out
a busy writer without holding a thread. The restored copy goes to a temp directory that is deleted on
every path, never beside the live database, so a stray `-wal`/`-shm` can't be mistaken for the real thing.

In `-config` mode with several databases there is no single one to probe: set `DatabasePath` to pick one,
or verification reports `Skipped` — the same choice `RestoreSqliteFromLitestream` already makes.

There is an end-to-end check of all of this against a real object store in
[`scripts/verify-litestream-minio.sh`](../scripts/verify-litestream-minio.sh): it runs MinIO in Docker,
replicates to it, verifies, and then destroys the replica to demonstrate `IsReplicating` staying `true`
while verification reports `Failed`.

### The litestream binary is fetched for you

An app that **references `Rask.SQLite.Litestream` itself** gets the `litestream` binary dropped next to it,
so there's nothing to install — the default `ExecutablePath` finds it automatically. The binary for the
target runtime (Linux x64/arm64/armv7, macOS x64/arm64, Windows x64/arm64) is fetched once into a per-user
cache (`~/.rask/litestream/<version>/<rid>`), **SHA-256-verified** against a pinned checksum, and reused by
later builds without touching the network.

An app that only has the package **through `Rask.Server`** — every server app, SQL Server and PostgreSQL ones
included — fetches nothing. A scaffolded app runs litestream from its container image (the template
`Dockerfile` copies it in), and an app that never sets `Rask:Litestream:ReplicaUrl` never runs it at all.

The binary runs beside the **published** app, so a release host that is down never fails a plain build: the
first fetch is asked again on 5xx and timeouts (seven attempts, 90 seconds of pauses), and if it still
fails the build carries on with a warning. `dotnet publish` is where it is required, and fails naming the
cache to seed. On CI, keep that cache between runs —
[Caching the build's tools in CI](deployment.md#caching-the-builds-tools-in-ci).

Knobs (in your project or with `-p:`):

| Property | Purpose |
|---|---|
| `RaskLitestreamDownload` | Unset: decided as above. `true` bundles the binary for any app (a `Rask.Server` app that runs litestream outside a container); `false` never fetches (air-gapped builds — provide your own binary via `ExecutablePath`). |
| `RaskLitestreamVersion` | Pin a different litestream version (also set `RaskLitestreamSha256`). |
| `RaskLitestreamSha256` | The expected checksum when you override the version. |
| `RaskLitestreamReleaseBaseUrl` | Where releases are downloaded from — a mirror. The checksum is checked either way. |
| `RaskLitestreamCacheRoot` | Where fetched binaries are cached (`~/.rask/litestream`). |

> Building on a platform litestream doesn't ship (or with the download off)? Install `litestream`
> yourself and point `ExecutablePath` at it — a bundled binary next to the app always wins, otherwise a
> bare `"litestream"` falls back to `PATH`.

### Deploying on Azure App Service Linux (and other ephemeral containers)

**Prefer a single-instance host you control** — a VPS or one container you stop before you start its
replacement (`rask deploy`, Docker, a systemd unit). **On Azure App Service, prefer a server database**
(Azure SQL, PostgreSQL). SQLite + Litestream can run there, but measured on a B3 Linux plan it loses
acknowledged writes on an ordinary restart, and nothing fails to tell you so. What was measured, with a
client writing one row every 200 ms:

| Event while writing | Acknowledged writes lost |
| --- | --- |
| `az webapp restart` (with or without `WEBSITE_DISABLE_OVERLAPPED_RECYCLING=1`) | 43–68 (9–15 s of writes) |
| `az webapp stop`, then `start`, defaults | 2 |
| `az webapp stop`, then `start`, `WEBSITES_CONTAINER_STOP_TIME_LIMIT=60` | 0 |
| stop, zip deploy, start, with the same limit | 0 |

Why:

- **A restart overlaps two containers.** App Service starts the new container, waits for its warm-up
  probe, and only then stops the old one. The new one restores from the replica when it boots while the
  old one is still serving and writing; everything the old one acknowledges after that restore is gone.
  An app-setting change, a deploy slot swap and a plain deploy restart the same way, and so does a
  **platform-initiated recycle** (host maintenance, a crash-loop restart) — which is outside your
  control entirely. `WEBSITE_DISABLE_OVERLAPPED_RECYCLING` changes nothing on Linux.
- **The platform's default stop grace is 5 seconds.** `LitestreamOptions.ShutdownGracePeriod` defaults
  to 10 seconds, so with the defaults the container is killed before Litestream's final flush can finish.
  Set the two consistently: `WEBSITES_CONTAINER_STOP_TIME_LIMIT` (seconds) must be longer than
  `ShutdownGracePeriod`, plus whatever the app's other hosted services need to stop — for example
  `WEBSITES_CONTAINER_STOP_TIME_LIMIT=60` with the 10-second default. With `ServicesStopConcurrently`
  (what the scaffold sets, so the pillars' grace periods overlap rather than sum), Litestream stops
  alongside a job that is still finishing inside *its* grace, so the very last rows such a job writes may
  not reach the replica.

So the only planned change that is safe is **stop, then start** (`az webapp stop`, deploy or change
settings, `az webapp start`) — with the downtime that implies (about 85 s measured). If you run it there
anyway:

- **Keep the database on local disk, not the mounted share.** App Service Linux mounts `/home` over a
  network filesystem (Azure Files/CIFS, mounted `nobrl`, so byte-range locks never reach the server)
  when `WEBSITES_ENABLE_APP_SERVICE_STORAGE` is on. SQLite WAL needs real filesystem locking + shared
  memory and **does not work over a network share** — you get `disk I/O error` / corruption, and a
  durable write is ~100× slower there. Put the DB on a local path (e.g. `/tmp/rask/app.db`; Rask
  creates the missing directory) and let Litestream replicate it to durable storage.
- **Replicate to Azure Blob** with an `abs://container/path` replica URL (Litestream reads the Azure
  credentials from environment variables).
- **Run a single instance.** Litestream assumes one writer — set scale-out to 1. Two instances writing
  their own local databases would diverge the replica.
- **Enable Always On** so the app isn't unloaded when idle. On every cold start the local disk is empty,
  and `RestoreSqliteFromLitestream()` pulls the latest replica back before the app opens the database.
- **Set `WEBSITES_CONTAINER_STOP_TIME_LIMIT`** above `ShutdownGracePeriod`, as above, and make every
  planned change a stop, then a start — never `restart`, a slot swap, or a deploy into a running app.

The same constraints apply to any platform that can run the old and the new container at once
(Kubernetes rolling updates, Container Apps revisions, Fly.io's default deploy): local-disk DB +
`abs://`/`s3://` replica + a single writer + restore-on-boot is only safe when the old process has
stopped, and flushed, before the new one restores.

## Scheduled snapshots

Litestream is continuous streaming replication to object storage. Sometimes you want the other kind of
backup: a **periodic, consistent full copy** you can grab without a sidecar or object storage — "give me
last night's database." The **`Rask.SQLite.Snapshots`** package does exactly that, using SQLite's
**Online Backup API** (never an unsafe `File.Copy` of a live WAL database):

> Included in [`Rask.Server`](../README.md) — nothing to install, and **always on** with a SQLite database: there is no
> `c.Snapshots.Off()`. On PostgreSQL or SQL Server there is no file to copy, so none is taken and the dashboard lists
> Snapshots as **not configured**.

```csharp
builder.Services.AddRaskSqliteSnapshots();
```

```jsonc
// appsettings.json
{
  "Rask": {
    "Snapshots": {
      "DestinationDirectory": "/backups",
      "Interval": "06:00:00",
      "Retain": 14,                 // keep the 14 newest, prune the rest
      "SnapshotOnStartup": true     // also snapshot at boot
    }
  }
}
```

It snapshots the database behind `Rask:ConnectionStrings:App` unless `DatabasePath` names another, and a
callback — `AddRaskSqliteSnapshots(o => …)` — runs after the section and wins.

Each snapshot is a complete standalone database (`app-20260714-030000000.db`). Need one on demand — say,
right before a risky migration? Inject `ISqliteSnapshotter` and `await snapshotter.Snapshot(ct)`.
To send snapshots to object storage instead of a local directory, register your own
`ISqliteSnapshotStore` before `AddRaskSqliteSnapshots` (then `DestinationDirectory` isn't required).

To show what you've actually captured, `await store.List(ct)` returns each snapshot's name, size and
timestamp, newest first — scoped to the same search pattern retention prunes by, so what you can see is what
the store manages. A custom store inherits a default that returns an empty list, so override it if yours can
enumerate: callers can't tell "no snapshots yet" from "this store doesn't list".

**Snapshots vs Litestream — use one, or both:** Litestream is continuous (near-zero data loss, point-in-time
restore) but needs object storage and a sidecar binary; snapshots are periodic, self-contained, need
nothing external, and are trivial to copy or archive. They complement each other — streaming for DR, plus
a retained snapshot history for "restore last Tuesday."

## In a Docker container

All three packages run in a container — with the same care the platform sections above call for:

- **Put the database on a writable local layer or a named volume, never a network mount.** The
  container's own filesystem, a Docker **named volume**, or a bind mount to local disk all give WAL the
  real file locking it needs. An NFS/CIFS-backed volume does not — keep the DB off those.
- **Mount a volume for snapshots** (`DestinationDirectory`) — otherwise the backups live in the
  container's ephemeral layer and vanish on `docker rm`. Or register an object-storage
  `ISqliteSnapshotStore` and skip the volume. `Rask.SQLite` + `Rask.SQLite.Snapshots` need no extra
  binary, so they work on minimal/distroless .NET images (the bundled `e_sqlite3` native lib covers
  Debian/Ubuntu **and** Alpine/musl).
- **Litestream needs its binary in the image.** `COPY` it into your Dockerfile (or copy from the
  official `litestream/litestream` image in a multi-stage build) and set `ExecutablePath` if it isn't on
  `PATH`. Restore-on-boot then rehydrates the DB when a fresh container starts.
- **Single writer.** Don't scale the service to multiple replicas writing the same database
  (`docker compose --scale`, K8s `replicas > 1`) — run one instance.

## SQLite in the browser? (WASM)

SQLite runs in the browser — `Microsoft.Data.Sqlite` and EF Core on top of it, in the tab, with no server
involved. What does **not** belong there is `Rask.SQLite` itself: that package is a **server-side**
one, and deliberately so. Its whole value is the production pragma set — WAL,
`busy_timeout`, `synchronous` — which tames **concurrent** access to a file database. A browser app has
one connection and no concurrency to tame, so those pragmas buy it nothing.

Two things that used to make this impractical no longer do. Linking the native `e_sqlite3` takes no work:
the patched SQLitePCLRaw bundle this repo already pins resolves to a native package that ships the
`browser-wasm` asset and adds the `NativeFileReference` itself. And the database living in memory — lost
on every reload — is what [`Rask.SQLite.Browser`](#rasksqlitebrowser--keeping-a-browser-database) exists
to fix.

For client-side storage in a Rask WASM app, reach for what the browser already gives you and Rask
already wraps:

- **Key/value** — `LocalStorage` / `SessionStorage` from [`Rask.Web`](web-apis.md) (~5 MB), or `IIndexedDb`
  (hundreds of MB, async) in `Rask.Core.Browser`. See [browser-apis.md](browser-apis.md).
- **A real client-side SQL database, in C#** — [`Rask.SQLite.Browser`](#rasksqlitebrowser--keeping-a-browser-database),
  below. Same `Microsoft.Data.Sqlite`, same EF Core, persisted across reloads.
- **A real client-side SQL database, in JavaScript** — the
  [`sqlite-wasm`](https://sqlite.org/wasm/) + OPFS stack in a Web Worker. A different engine, purpose-built
  for the browser, and still the only way to get SQLite reading and writing OPFS pages directly (which
  needs a Worker — see [Where OPFS fits](#where-opfs-fits)). Reach for it if
  the client-side database is the point of the app rather than a local cache of one.

For a **server** app, none of this changes the advice: keep SQLite behind the server and let the client
talk to it through an API. The browser database is for apps that must
work offline or own their data locally — not a way to avoid having a server.

> **It does run, though.** EF Core + `Microsoft.Data.Sqlite` work in the browser — native relink and all —
> and everything above about *pragmas* still holds, but "it can't work" would be too strong. Two
> constraints if you try it: trimming has to leave EF Core whole, and the native build needs
> `NoWarn=WASM0001` for the varargs `sqlite3_config` natives, which this repo's warnings-as-errors would
> otherwise turn into a failed build. A trimmed publish works with EF Core's three assemblies rooted — Rask's own
> need nothing, since Rask.Data and Rask.SQLite.EntityFrameworkCore are trim-safe and the trim analyzer checks them
> on every build:
>
> ```xml
> <PublishTrimmed>true</PublishTrimmed>
> <!-- EF Core's own warnings, about the assemblies rooted below: IL2026 is EF marking the DbContext
>      constructor [RequiresUnreferencedCode], IL2104 the trim warnings inside EF's assemblies. -->
> <NoWarn>$(NoWarn);IL2026;IL2104;WASM0001</NoWarn>
> ...
> <TrimmerRootAssembly Include="Microsoft.EntityFrameworkCore"/>
> <TrimmerRootAssembly Include="Microsoft.EntityFrameworkCore.Relational"/>
> <TrimmerRootAssembly Include="Microsoft.EntityFrameworkCore.Sqlite"/>
> ```
>
> That is exactly what the rask.sh notes demo publishes (`src/Rask.Site.DataDemo/Rask.Site.DataDemo.csproj`).
> The stack costs about 2 MB brotli of assemblies on top of the app, plus the native SQLite — EF Core and its
> relational layer are most of it — so a separate small WASM app, loaded only where it is used, is worth
> considering. `PublishTrimmed=false` works too, at a much larger download.
>
> What that does *not* solve is durability: a database in the runtime's in-memory filesystem is gone on
> reload, which is the right trade for a scratch sandbox and the wrong one for an app.
> **[`Rask.SQLite.Browser`](#rasksqlitebrowser--keeping-a-browser-database) is the answer to that**, and it
> ships today.

### `Rask.SQLite.Browser` — keeping a browser database

The in-memory filesystem is the whole problem, and it is solvable without changing where the database
lives. `Rask.SQLite.Browser` restores the file from IndexedDB before anything opens it, writes it back on
an interval and on page-hide through SQLite's Online Backup API (never a file copy of a database something
might be writing), and elects a single owner tab with a Web Lock:

```csharp
builder.Services.AddRaskBrowserSqlite("app");
builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlite(BrowserSqlite.ConnectionString("app")));
```

Everything above that line — including [`AddRaskJobs<AppDbContext>()`](jobs.md) — is then the same code you
would write on a server. So is [`AddRaskData<AppDbContext>()`](data.md#wiring-when-rask-is-not-hosting): with `AddRaskQuery()`
beside it, a save refreshes the page's queries about what it wrote, exactly as in a server session. That includes [full-text search](full-text-search.md#in-the-browser): add
`.UseRaskFullTextSearch()` after the `UseSqlite`, and `Search(text)` runs on FTS5 in the tab.

Three limits, stated plainly because each one is a silent failure rather than an error:

- **The durability window is the snapshot interval, not the page-hide flush.** The browser does not wait
  for a `pagehide` handler, so a force-closed or crashed tab loses whatever changed since the last tick.
  Shorten the interval if that matters; each tick copies the whole database, so the cost scales with its
  size rather than with how much changed.
- **Snapshots live in IndexedDB, and IndexedDB is evictable.** Under storage pressure a browser may
  discard them, and the database would come back empty on the next load with nothing to indicate why. The
  owning tab therefore asks for the origin to be exempted (`navigator.storage.persist()`) at startup, and
  logs a refusal rather than failing. Chromium decides from engagement heuristics without prompting;
  **Firefox prompts**, and this is asked during boot rather than from a click — so an app that would
  rather pick its moment sets `o.RequestPersistentStorage = false` and calls
  `await Navigator.Storage.Persist()` (`using Rask.Web;`) from a user-gesture handler instead.
- **One tab owns the database.** Every tab has its own copy of the in-memory filesystem, so two owners
  would mean two divergent databases and a last-writer-wins overwrite. The others run with their own empty,
  unpersisted database — which, left unexplained, looks exactly like the user's data having been deleted.
  Inject `BrowserSqliteOwnership` and say so:

  ```csharp
  protected override async Task OnMount() => _isOwner = await ownership.Resolved;
  // ownership.IsOwner is null while the election is in flight, so "deciding" and
  // "not the owner" stay distinguishable and the banner never flashes during a normal boot.
  ```

  When the owner closes, `await ownership.Available` completes in the waiting tab so you can offer a
  reload. **Reloading is what takes it over** — a waiting tab already opened its own empty database at
  boot, so the file cannot be swapped under its live connections, and a tab that started persisting its
  empty database would overwrite the previous owner's good snapshot. Proxying a non-owner's writes to the
  owner is not implemented.
- **The two build settings above are not optional**: EF Core left whole by the trimmer (its three assemblies
  rooted as above, or `PublishTrimmed=false`), and publishing *without*
  `-p:WasmBuildNative=false` — otherwise SQLite is not linked in and the app boots normally, then fails on
  every database call.

Use `journal_mode=DELETE` rather than WAL here. That is not a WAL workaround: a browser database has one
connection and no reader-while-writer concurrency to protect, and DELETE leaves the file consistent after
every commit — which is exactly what makes its bytes safe to snapshot and ship somewhere else.

#### Where OPFS fits

The [Origin Private File System](browser-apis.md) will make the *flush* incremental:
because it takes ranged writes, a snapshot can write only the 4 KB ranges that changed instead of the whole
file, which is what makes a short interval affordable for a large database. It is a pluggable backend
behind the same `AddRaskBrowserSqlite` call, not a different API. What it will *not* do any time soon is
move the live database onto OPFS: that needs `createSyncAccessHandle`, which exists only inside a Worker,
and Rask boots the .NET runtime on the main thread. So the database stays in the in-memory filesystem, and
restore-at-boot stays a rehydrate — from a different source, and a faster flush.

## Limitations & when to outgrow SQLite

SQLite is a genuine production database for a single-server app — but it isn't a client-server database,
and being honest about the boundaries is part of the pitch. Each of these is demonstrated by a test in
[`tests/Rask.SQLite.Limitations.Tests`](../tests/Rask.SQLite.Limitations.Tests) so the behavior is pinned,
not just asserted in prose.

- **One writer at a time.** A write transaction holds the database's single write lock; WAL lets readers
  keep reading *during* a write, but writes serialize. That's plenty for the vast majority of apps — but a
  very write-heavy or highly-concurrent-write workload eventually hits this ceiling. A second
  `BEGIN IMMEDIATE` while another is open gets `SQLITE_BUSY` (which the [transaction helpers](#transactions-begin-immediate--a-non-blocking-fair-interval-retry)
  above wait out); there is no `SELECT … FOR UPDATE SKIP LOCKED`.
- **One machine.** The database is a local file — you cannot scale *writes* across servers. Litestream is
  continuous backup / disaster-recovery + read-replica restore, **not** multi-primary replication. Needing
  several app servers that all write, or managed HA failover, is the boundary.
- **Local disk only.** Never put the database on a network filesystem (NFS/CIFS/SMB) — SQLite's file
  locking is unreliable there and can corrupt the file, and WAL needs real shared memory. Use local disk or
  a single-attach block/named volume, one writer process.
- **Dynamic typing** *(fixable)*. SQLite uses *type affinity*, not strict types: it will happily store
  the text `"lots"` in an `INTEGER` column. EF Core's model gives you type safety in C#, but the store
  itself won't enforce it if something writes to it directly — unless you turn on
  [STRICT tables](#strict-tables--making-the-store-enforce-your-types), which `rask new` does for you.
- **No native `decimal` or `DateTimeOffset`.** Storage classes are `INTEGER`/`REAL`/`TEXT`/`BLOB`/`NULL`
  only. To preserve precision, **EF Core stores a `decimal` as `TEXT`** (not `REAL`, which would round —
  `0.1 + 0.2 ≠ 0.3`), in a culture-invariant format — `19.95`, never `19,95`, whatever the server's
  locale. Arithmetic, comparisons and `Sum`/`Average`/`Min`/`Max` translate through managed helpers EF
  registers on the connection; ordering translates to `ORDER BY "x" COLLATE EF_DECIMAL`. **EF's own
  `EF_DECIMAL` parses that invariant text under `CurrentCulture`**, so on `de-DE` it mis-sorts and on
  `en-HU` it throws inside a native callback and kills the process — [`UseRaskSqlite` replaces it with an
  invariant one](data-access.md#does-sqlite-support-decimal), changing nothing in the file. Correct is
  not free, though: each comparison is a managed callback, so sorting 100k decimals costs ~156 ms and
  125 MB against ~4.5 ms and 768 B for an indexed `INTEGER` column — [index the collation, or count
  minor units](data-access.md#does-sqlite-support-decimal). The text also keeps every digit it was given, where a
  server's `decimal(p, s)` rounds to its scale and refuses a number too large for it, so `UseRaskSqlite` holds a
  column with a declared precision (`HasPrecision(18, 2)`, a value object's `Scale`) the same way: `1.005m` is
  stored `1.01m` (half away from zero, as SQL Server and PostgreSQL round), and a number with more whole digits
  than `p - s` fails the save with a `DbUpdateException`, as the servers' saves do.
  EF Core likewise maps `DateTime`/`DateOnly`/`TimeOnly`/`Guid` to `TEXT` —
  mind text-sort ordering ([a Guid is one lower-case text](#one-guid-text), so a version-7 id still sorts by time).
- **Limited `ALTER TABLE`.** SQLite can add/rename/drop columns but not, say, change a column's type or
  constraints in place — EF Core migrations rebuild the table (create → copy → drop → rename) for those,
  which is slower and briefly locks the table.
- **No exclusion constraints.** There is no `EXCLUDE … WITH &&`, and a `UNIQUE` index cannot express
  "these two ranges must not overlap" — it only stops *identical* rows. Rask closes this one:
  [`NoOverlap`](data.md#non-overlapping-ranges) declares the rule on the model and the
  migration emits the trigger pair that enforces it, re-emitting it after the table rebuilds above (which
  would otherwise drop it along with the original table).
- **No server-side surface.** It's an in-process library, not a server: no network endpoint, no
  users/roles/`GRANT`, no stored procedures, no `LISTEN/NOTIFY`. Access control and connection management
  are the app's job.

**Outgrowing it is cheap.** Moving to a client-server database when you genuinely need multi-writer
scale-out or managed HA is a provider + connection-string change you make yourself: the
[`Rask.Data`](data.md) aggregates, [`Rask.Cqrs`](cqrs.md) handlers and generated slices are
provider-agnostic, so swap `UseRaskSqlite` for `UseRaskPostgres` ([`Rask.Postgres`](data.md#postgresql)) or
`UseRaskSqlServer` ([`Rask.SqlServer`](data.md#sql-server)), both included in `Rask.Server`, and they follow.
SQLite stays the default the framework wires. What you leave behind is everything on this page that treats the
database as a *file* — Litestream, snapshots, `rask db backup` — and you are off the framework's happy
path. See **[Scaling](scaling.md)** for where the wall actually is and what running more than one instance
costs. SQLite gets you far enough that most single-person products never make the switch.

## Testing

The pragmas are easy to assert against a real database file — open a connection through the factory
or the EF interceptor and read them back:

```csharp
using var cmd = connection.CreateCommand();
cmd.CommandText = "PRAGMA journal_mode;";
Assert.Equal("wal", cmd.ExecuteScalar());
```

See `tests/Rask.SQLite.Tests` for the unit + integration coverage, and
`tests/Rask.SQLite.Tests/SqliteConcurrencyStressTests.cs` for the concurrent-writes check (and `tests/Rask.SQLite.Limitations.Tests` for what SQLite cannot do).

> **Careful with `SqliteConnection.ClearAllPools()`.** It is process-global and disposes the underlying
> `sqlite3` handle of connections that are *currently leased and in use*, not just idle ones — so calling
> it while writes are in flight can throw `ObjectDisposedException` from a live connection on another
> thread. In tests, keep pool-clearing teardown from running in parallel with connection-using tests (the
> SQLite test assemblies set `[assembly: CollectionBehavior(DisableTestParallelization = true)]` for this);
> in app code, do not call it on a reset/health-check path that overlaps request handling.

For load rather than correctness, `tests/Rask.Benchmarks.Sqlite` drives sustained concurrent traffic and
reports throughput, tail latency and error counts (the numbers in
[Load-test numbers](#load-test-numbers) above). Its `check` mode is a regression gate over invariants and
same-run ratios — never absolute milliseconds, which are unusable on shared hardware:

```bash
scripts/run-sqlite-load-local.sh          # the gate; run it for any change under src/Rask.SQLite*
```

