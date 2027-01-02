<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.SQLite

Applies a tuned production SQLite pragma set — WAL journal, `synchronous=NORMAL`, `foreign_keys=ON`, a `busy_timeout`, a shared `mmap_size` and a capped `journal_size_limit` — to every SQLite connection, so a .NET app gets correct, concurrent, production-ready SQLite by default instead of the locking-prone stock configuration. Register `AddRaskSqlite(...)` and open connections through the injected `ISqlite`; the pragmas are re-applied on every pooled connection open (the per-connection ones must be), not once at startup, and every pragma is overridable. Depends only on Microsoft.Data.Sqlite — reflection-free, so it is fine under trimming/AOT and on mobile. For Entity Framework Core's one-line `UseRaskSqlite(...)`, add the companion package Rask.SQLite.EntityFrameworkCore.

Connections to the app's SQLite file for code that does not use EF Core: every one has the production settings applied, and a write waits for the lock without holding a thread.

```csharp
using Rask.SQLite;

public sealed class NoteWriter(ISqlite sqlite)
{
    public Task Add(string note) => sqlite.InImmediateTransaction(async (connection, ct) =>
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO Notes (Text) VALUES ($text);";
        command.Parameters.AddWithValue("$text", note);
        await command.ExecuteNonQueryAsync(ct);
    });
}
```

`services.AddRaskSqlite()` registers it. It opens the file named by `Rask:ConnectionStrings:App` and reads `Rask:Sqlite` as [UseRaskSqlite](https://rask.sh/docs/sqlite/) does. `CreateOpenAsync` hands over an open connection with the settings applied, and so does `Create` once you open it.

`InImmediateTransaction` takes the write lock first, runs your work, commits when it returns and rolls back when it throws. When another writer holds the lock it asks again every `Retry.PollInterval` up to `Retry.Timeout`, and a thread is free meanwhile. Your work may run more than once, so keep a mail or a call outside it. `SqlitePragmas.Optimize(connection)` refreshes the planner's statistics: call it before you close a long-lived connection.

## The common mistake

Opening a connection of your own with `new SqliteConnection(...)` beside the factory. It has the driver's defaults: foreign keys off and no wait for a lock. Take every connection from `ISqlite`.

## `ISqlite`

| | |
|---|---|
| `.Create()` | Creates a **closed** connection with the pragmas pre-wired to apply as soon as it opens (via its `StateChange` event, so pooled reopens re-apply the per-connection pragmas). Open it yourself with `Open()`/`OpenAsync()`. |
| `.CreateOpenAsync()` | Asynchronously creates and opens a connection (pragmas applied) and returns it. |
| `.InImmediateTransaction(Func<SqliteConnection, CancellationToken, Task<T>> work)` | Opens a connection and runs `work` in a transaction that took the write lock first. It commits when `work` returns, rolls back when it throws, and closes the connection either way. |
| `.InImmediateTransaction(Func<SqliteConnection, CancellationToken, Task> work)` | The result-less overload of `InImmediateTransaction`. |

## Install

```sh
dotnet add package Rask.SQLite
```

The whole guide: https://rask.sh/docs/sqlite-raw/
