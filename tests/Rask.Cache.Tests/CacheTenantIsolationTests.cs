using Microsoft.Extensions.DependencyInjection;
using Rask.Data;

namespace Rask.Caching.Tests;

/// <summary>
///     Two tenants never share a cache entry through the typed cache: not in Rask's own store, not in an app's own store
///     (Redis in practice), and not in the one load two callers that miss together share.
/// </summary>
public sealed class CacheTenantIsolationTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid Globex = Guid.NewGuid();

    public sealed record Board(string Tenant);

    [Fact]
    public async Task A_tenant_that_misses_while_another_tenant_loads_the_same_key_loads_its_own()
    {
        await using var harness = new CacheHarness();
        var acmeLoading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseAcme = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Board> acme;
        using (TenantInFlight.Use(Acme))
        {
            acme = harness.Cache.Remember("board", async () =>
            {
                acmeLoading.SetResult();
                await releaseAcme.Task;
                return new Board("acme");
            }, TestContext.Current.CancellationToken).AsTask();
        }

        await acmeLoading.Task;
        Board globex;
        using (TenantInFlight.Use(Globex))
        {
            globex = await harness.Cache.Remember("board", () => Task.FromResult(new Board("globex")), TestContext.Current.CancellationToken);
        }

        releaseAcme.SetResult();
        var acmeBoard = await acme;

        Assert.Equal(new Board("globex"), globex);
        Assert.Equal(new Board("acme"), acmeBoard);
    }

    [Fact]
    public async Task One_key_in_an_apps_own_store_holds_a_value_per_tenant()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDistributedMemoryCache();
        services.AddRaskCache();
        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<ICache>();

        using (TenantInFlight.Use(Acme))
        {
            await cache.Set("board", new Board("acme"), TestContext.Current.CancellationToken);
        }

        Board? acme;
        Board? globex;
        using (TenantInFlight.Use(Globex))
        {
            globex = await cache.Get<Board>("board", TestContext.Current.CancellationToken);
        }

        using (TenantInFlight.Use(Acme))
        {
            acme = await cache.Get<Board>("board", TestContext.Current.CancellationToken);
        }

        Assert.Null(globex);
        Assert.Equal(new Board("acme"), acme);
    }

    [Fact]
    public async Task Rasks_own_store_is_handed_the_key_once_scoped_never_twice()
    {
        await using var harness = new CacheHarness();
        using var inAcme = TenantInFlight.Use(Acme);

        await harness.Cache.Set("board", new Board("acme"), TestContext.Current.CancellationToken);
        var throughTheStore = await harness.Distributed.GetAsync("board", TestContext.Current.CancellationToken);

        Assert.NotNull(throughTheStore);
    }
}
