<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Logging

A durable, queryable log store for ASP.NET Core apps built with Rask — kept in a SQLite file of its own, or in the application's PostgreSQL or SQL Server database through EF Core, with no agent and no hosted log service. Registers a standard `ILoggerProvider`, so it captures exactly what every other sink sees, buffers entries through a bounded channel that never blocks the caller, and writes them in batches on a background service. Retention is enforced by age and by row count, swept in short pages so locks are never held for long. Pairs with Rask.Dashboard, whose Logs page reads the store. Server-side.

The app's log, kept where you can search it: thirty days of it, on the dashboard and in code. What you write with an `ILogger` is there tomorrow, after a restart too.

```csharp
using Microsoft.Extensions.Logging;
using Rask.Logging;

var page = await Logs.Search(new LogQuery { MinimumLevel = LogLevel.Warning, Search = "payment" });
foreach (var entry in page.Entries)
{
    Console.WriteLine($"{entry.Category}: {entry.Message}");
}

await Logs.Trim().OlderThan(7.Days);
```

Nothing to turn on. On SQLite it is a file of its own, `Rask:ConnectionStrings:Logs`, made at the first line; on PostgreSQL and SQL Server a table of the app's database, which comes with its migrations. What a line was written within, `logger.BeginScope("order {Order}", id)`, is kept beside it and can be searched for.

## Less noise

`Logging:LogLevel` in `appsettings.json` decides first, for every place a line goes to; `Rask:Logs` can only keep less of what is left. The usual line is `"Microsoft.EntityFrameworkCore.Database.Command": "Warning"`: without it every query is a line.

## The common mistake

A password or a token in a message or in a scope. The log keeps it for thirty days, and whoever may open the dashboard reads it.

## `Logs`

| | |
|---|---|
| `Logs.Search(LogQuery query)` | One page of entries matching `query`, newest first. |
| `Logs.Categories()` | The distinct categories currently stored, ordered, for a filter dropdown. |
| `Logs.Count()` | How many entries the store currently holds. |
| `Logs.Trim()` | Enforces retention: `await Logs.Trim().OlderThan(30.Days)`, `.KeepingNewest(100_000)`, or both. Nothing is removed until it is awaited, and a `Trim()` with neither step removes nothing. |
| `Logs.Clear()` | Deletes every stored entry. |

## `LogQuery`

| | |
|---|---|
| `.MinimumLevel` | Only entries at or above this level. |
| `.Category` | Only entries whose category contains this substring (case-insensitive). |
| `.Search` | Only entries whose message or exception contains this substring (case-insensitive). |
| `.ScopeKey` | Only entries captured under a scope with this key, e.g. `RequestId`. Combine with `ScopeValue` to pin one request; on its own it finds every entry that carried the key. |
| `.ScopeValue` | Only entries whose `ScopeKey` holds this value. Ignored unless `ScopeKey` is set — a value without a key would match the same string appearing under any key, which is a different (and much less useful) question. |
| `.From` | Only entries logged at or after this instant. |
| `.To` | Only entries logged at or before this instant. |
| `.Page` | The 1-based page number. Values below 1 are treated as 1. |
| `.PageSize` | How many entries a page holds. Default 50. |

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Logs__MinimumLevel`.

| `Rask:Logs` | Default | |
|---|---|---|
| `MinimumLevel` | `Information` | The lowest level captured. This is a **floor, not an override**. The logging pipeline applies your `Logging:LogLevel` configuration first, so an entry filtered there never reaches the store however low this is set. |
| `Retention` | `30.00:00:00` | How long entries are kept. `Zero` keeps them forever (bounded only by `MaxRows`). |
| `MaxRows` | `100000` | The hard cap on stored entries — the newest `MaxRows` survive a sweep. `0` means no cap. Age alone doesn't bound the disk: a log storm can fill it well inside the retention window. This is the backstop, and the reason the defaults set both. |
| `FlushInterval` | `00:00:01` | How often the writer drains the buffer to disk. It is also the worst-case delay before a logged line is queryable. |
| `BatchSize` | `500` | How many entries go into one insert transaction. |
| `QueueCapacity` | `10000` | How many entries the in-memory buffer holds between flushes. When it is full, further entries are **dropped** and counted on `rask.logs.dropped` — logging must never become backpressure on a request. |
| `SweepInterval` | `01:00:00` | How often retention is enforced. |
| `ShutdownGracePeriod` | `00:00:05` | How long the writer spends draining the buffer on shutdown before giving up. The last lines before a crash are the ones most worth keeping, so this is not zero — but it also cannot stall a host that is trying to stop. |
| `CaptureScopes` | `true` | Whether what `ILogger.BeginScope` holds, a request id or a user id, is stored beside each entry. Turn it off when your scopes carry values you do not want kept. |
| `MaxScopeValues` | `16` | Upper bound on captured scope pairs per entry. |
| `MaxScopeValueLength` | `256` | Upper bound on each captured scope value, in characters. |
| `ExcludedCategories` |  | Additional logger categories to skip, matched as prefixes. A noisy category you never want on disk goes here; the store's own categories are always excluded regardless. |

## Install

```sh
dotnet add package Rask.Logging
```

The whole guide: https://rask.sh/docs/logging/
