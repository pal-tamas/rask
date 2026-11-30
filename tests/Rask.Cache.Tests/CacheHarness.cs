using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Rask.Background;
using Rask.Cqrs;
using Rask.Data;
using Rask.Tests.Shared;

namespace Rask.Caching.Tests;

public sealed class CacheDbContext(DbContextOptions<CacheDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.AddRaskCache();
}

/// <summary>Builds a real-SQLite service provider, its database in memory and its own, wired for the cache, with a controllable clock.</summary>
public sealed class CacheHarness : IAsyncDisposable
{
    private readonly ServiceProvider _provider;
    private readonly InMemorySqlite _database = new();
    private readonly IDisposable _ambient;

    public CacheHarness(Action<CacheOptions>? configure = null, DateTimeOffset? start = null, Action<JobsOptions>? jobs = null)
    {
        Clock = new ManualClock(start);
        _ambient = AmbientClock.Use(Clock); // the prune reads Clock.Now, as every b.Prune(…) does

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(Clock); // registered first so AddRaskCache' TryAddSingleton keeps it
        services.AddRaskCqrs();
        services.AddRaskData<CacheDbContext>();
        services.AddRaskCache<CacheDbContext>(configure);
        services.AddRaskJobs<CacheDbContext>(jobs);
        services.AddDbContextFactory<CacheDbContext>(o => o.UseSqlite(_database.ConnectionString));

        _provider = services.BuildServiceProvider();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public ManualClock Clock { get; }

    public IDistributedCache Distributed => _provider.GetRequiredService<IDistributedCache>();

    public ICache Cache => _provider.GetRequiredService<ICache>();

    public IServiceProvider Services => _provider;

    public CacheDbContext NewContext() =>
        _provider.GetRequiredService<IDbContextFactory<CacheDbContext>>().CreateDbContext();

    public async Task<int> CountEntriesAsync()
    {
        await using var db = NewContext();
        return await db.Set<CacheEntry>().CountAsync();
    }

    public async Task WaitUntilAsync(Func<Task<bool>> condition, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(10));
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("Condition not met in time.");
            }

            await Task.Delay(20);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _database.DisposeAsync();
        _ambient.Dispose();
    }
}
