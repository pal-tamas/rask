using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace Rask.Caching.Tests;

/// <summary>
///     Expired entries are pruned by <c>CacheEntry</c>'s own <c>b.Prune(…)</c>: every row past its expiry, every five
///     minutes — what the purger's sweep deleted before, on the same cadence, now a batch at a time.
/// </summary>
public sealed class CacheRetentionTests
{
    private static byte[] Bytes(string s) => Encoding.UTF8.GetBytes(s);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_prune_deletes_expired_entries_and_keeps_fresh_ones()
    {
        await using var harness = new CacheHarness();
        await harness.Distributed.SetAsync("keep", Bytes("v"), new DistributedCacheEntryOptions(), Ct);
        await harness.Distributed.SetAsync("drop", Bytes("v"),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) }, Ct);
        harness.Clock.Advance(TimeSpan.FromMinutes(6));

        await BatteryPrune.Run(harness.Services, "CacheEntry", Ct);

        await using var db = harness.NewContext();
        Assert.Equal(["keep"], await db.Set<CacheEntry>().Select(e => e.Key).ToListAsync(Ct));
    }

    [Fact]
    public async Task The_prune_runs_every_five_minutes_and_keeps_nothing_past_its_expiry()
    {
        await using var harness = new CacheHarness();

        await BatteryPrune.Schedule(harness.Services, Ct);

        var prune = BatteryPrune.Of(harness.Services, "CacheEntry");
        Assert.Equal(("every 5m", (TimeSpan?)null), (prune.Schedule!.ToString(), prune.Keep));
    }

    [Fact]
    public async Task Configuration_moves_the_prune_to_another_interval()
    {
        await using var harness = new CacheHarness(jobs: o => o.Prune["CacheEntry"].Every = TimeSpan.FromMinutes(1));

        await BatteryPrune.Schedule(harness.Services, Ct);

        Assert.Equal("every 1m", BatteryPrune.Of(harness.Services, "CacheEntry").Schedule!.ToString());
    }
}
