# Cache

## Trim / AOT

Values are stored as JSON. An untrimmed app serializes them with reflection and needs nothing. A trimmed or
AOT app registers its source-generated `JsonSerializerContext` **once**, and every call site stays exactly as
it is:

```csharp
builder.Services.AddRaskCache<AppDbContext>(o => o.Json = AppJson.Default);

[JsonSerializable(typeof(List<Rate>))]
internal sealed partial class AppJson : JsonSerializerContext;
```

A type the context does not list fails on first use with the attribute to add —
`[JsonSerializable(typeof(Rate))]` — rather than with a trim warning at every call site.

The `IDistributedCache` (`byte[]`) surface is fully trim-safe.

## If you already run Redis

`ICache` works over any `IDistributedCache`, for an app that already has one or whose database should not carry the
cache's traffic:

```csharp
builder.Services.AddStackExchangeRedisCache(o => o.Configuration = "localhost:6379");
builder.Services.AddRaskCache();   // no <AppDbContext> — the store is Redis
```

That is the whole change. `Cache.Remember` and the rest behave identically, because the typed layer only
ever talks to `IDistributedCache`; nothing about your calling code moves.

The package is
[`Microsoft.Extensions.Caching.StackExchangeRedis`](https://www.nuget.org/packages/Microsoft.Extensions.Caching.StackExchangeRedis).

Of `CacheOptions`, only `Json` applies to this overload. The default expirations — `DefaultSlidingExpiration` and
`DefaultLifetime` — are implemented by the database-backed store, which it does not register. Expiry
is Redis's own business: configure it there, or say it per call with `.For(…)` and `.Sliding(…)`. Using the `<AppDbContext>` overload with a Redis store registered
would still work, but it keeps needing the `CacheEntry` table (and its prune) and a
migration for it — which is exactly what this overload removes.
