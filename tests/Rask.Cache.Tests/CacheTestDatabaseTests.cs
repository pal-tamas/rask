using Microsoft.EntityFrameworkCore;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Caching.Tests;

/// <summary>An app's context, mapping the cache table as a RaskApp's does.</summary>
public sealed class ShelfContext(DbContextOptions<ShelfContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.AddRaskCache();
    }
}

/// <summary>A <c>TestDatabase</c> over a model that maps the cache table stands the cache in with its fake.</summary>
public sealed class CacheTestDatabaseTests : IDisposable
{
    private readonly InMemorySqlite _db = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _db.Dispose();

    [Fact]
    public async Task A_remember_with_no_host_is_served_by_the_database_s_cache_fake()
    {
        await using var database = await TestDatabase.Start<ShelfContext>(o => o.UseSqlite(_db.ConnectionString), cancellationToken: Ct);
        var loads = 0;

        await Cache.Remember("products", () => ++loads, Ct).For(10.Minutes);
        await Cache.Remember("products", () => ++loads, Ct).For(10.Minutes);

        database.Cache.Loaded("products").Once();
    }

    [Fact]
    public async Task A_model_without_the_cache_table_has_the_fake_as_well()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_db.ConnectionString), cancellationToken: Ct);

        await Cache.Forget("products", Ct);

        database.Cache.Forgotten("products").Once();
    }

    [Fact]
    public async Task The_real_battery_the_test_registers_keeps_the_value_in_its_table()
    {
        await using var database = await TestDatabase.Start<ShelfContext>(
            o => o.UseSqlite(_db.ConnectionString), services: static s => s.AddRaskCache<ShelfContext>(), cancellationToken: Ct);

        await Cache.Remember("products", static () => 3, Ct).For(10.Minutes);

        Assert.Equal(1, await database.Context.Set<CacheEntry>().CountAsync(Ct));
    }
}
