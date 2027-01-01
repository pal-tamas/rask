<!-- Written by scripts/docs/readme.cs from the guide of this package, the /// comment of its source. Edit that, not this file. -->
# Rask.Cache

A developer-facing cache for a Rask app, stored in its own database — no broker, no Redis. Implements the standard `IDistributedCache` (so it drops into ASP.NET session and output caching), plus a typed surface that reads as a sentence, with nothing injected: `Cache.Remember(key, load).For(10.Minutes)`. With a tenant in flight the key is scoped to it, so each tenant gets its own value under the same name. Entries carry absolute and sliding expirations; a recurring prune on Rask.Jobs clears expired rows. Server-side; pairs with EF Core and SQLite.

Keeps the answer to a question that is slow to ask: a report, a call to a service. The app's own database holds it: nothing to install or to run.

```csharp
var rates = await Cache.Remember("rates", Rates.Load).For(10.Minutes);

await Cache.Set("greeting", "hello").For(1.Hour);
var greeting = await Cache.Get<string>("greeting");
await Cache.Forget("greeting");

public static class Rates
{
    public static Task<Dictionary<string, decimal>> Load() =>
        Task.FromResult(new Dictionary<string, decimal> { ["EUR"] = 1m });
}
```

How long an answer is kept stands at the end of the line; without a word about it, 24 hours.

| Write | Kept |
|---|---|
| `.For(10.Minutes)` | that long from now |
| `.Sliding(20.Minutes)` | that long after it was last read |
| `.Until(midnight)` | until that moment |
| `.Forever()` | until `Cache.Forget(key)` |

Every tenant has its own answers under the same key. An answer that differs from user to user has the user in its key.

A list a page shows is better read through a query, which asks again by itself after a save. To keep what a part of a page draws, wrap it in [Cached](https://rask.sh/docs/cached-fragments/).

## A trimmed app

Values are kept as JSON. An app that is trimmed or compiled ahead of time names its serializer context once, in `o.Json = AppJson.Default`, and lists each kept type on it with `[JsonSerializable(typeof(…))]`.

## Redis, when you run it already

In a host assembled by hand, register the store and then `AddRaskCache()` with no context: `Cache.Remember` and the rest stay as they are, and the database gets no table for it. How long an entry without a lifetime is kept is then the store's to say.

## The common mistake

Taking it for a lock. Two readers who miss at the same moment may both ask, so what `Remember` runs must do no harm when it runs twice.

## `Cache`

| | |
|---|---|
| `Cache.Remember(string key, Func<Task<T>> load)` | The value under `key`, or what `load` returns, which is stored. |
| `Cache.Set(string key, T value)` | Stores `value` under `key`. |
| `Cache.Get(string key)` | The value stored under `key`, or `default` when there is none. |
| `Cache.Forget(string key)` | Removes `key`, so the next `Remember` loads it afresh. |

## Settings

In `appsettings.json`, or in the environment with `__` for each colon: `Rask__Cache__DefaultLifetime`.

| `Rask:Cache` | Default | |
|---|---|---|
| `DefaultSlidingExpiration` |  | Keeps an entry written with no lifetime for this long after it was last read, in place of `DefaultLifetime`. |
| `DefaultLifetime` | `1.00:00:00` | How long an entry written with no lifetime is kept. |

## Install

```sh
dotnet add package Rask.Cache
```

The whole guide: https://rask.sh/docs/cache/
