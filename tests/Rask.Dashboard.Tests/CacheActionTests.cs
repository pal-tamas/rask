using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Caching;
using Rask.Dashboard.Pages;
using Rask.Testing;
using Rask.Values;

namespace Rask.Dashboard.Tests;

/// <summary>
/// Cache actions are correctness-safe by nature — a miss is a recompute, not a lost fact — so what these
/// pin is scope: evicting one key must not take the others with it.
/// </summary>
public sealed class CacheActionTests
{
    [Fact]
    public async Task Evict_removes_exactly_one_key()
    {
        await using var h = new DashboardHarness(Batteries.Cache);
        await SeedAsync(h, "a", "b", "c");

        Assert.Equal(1, await h.Get<ICachePanelReader>().Evict("b", CancellationToken.None));

        await using var db = h.NewContext();

        Assert.Equal(["a", "c"], await db.Set<CacheEntry>().Select(e => e.Key).OrderBy(k => k).ToListAsync(cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Evicting_a_missing_key_reports_zero_rather_than_throwing()
    {
        await using var h = new DashboardHarness(Batteries.Cache);

        Assert.Equal(0, await h.Get<ICachePanelReader>().Evict("nope", CancellationToken.None));
    }

    [Fact]
    public async Task A_rows_menu_evicts_that_key_and_the_list_goes_on_without_it()
    {
        await using var h = new DashboardHarness(
            Batteries.Cache,
            extra: s => s.AddScoped<Rask.Core.Messaging.IToaster, Rask.Core.Messaging.Toaster>());
        await SeedAsync(h, "a", "b");
        var page = Rendered.Render(ActivatorUtilities.CreateInstance<CachePage>(h.Services), h.Services);
        page.Shows("Entries");

        await page.On("tbody [aria-label=\"Actions: b\"]").Click();
        await page.Click("Evict");

        Assert.Equal(["a"], page.FindAll("tbody tr td[title]").Select(cell => cell.TextContent.Trim()));
    }

    [Fact]
    public async Task Flush_drops_everything_and_reports_the_count()
    {
        await using var h = new DashboardHarness(Batteries.Cache);
        await SeedAsync(h, "a", "b", "c");

        Assert.Equal(3, await h.Get<ICachePanelReader>().Flush(CancellationToken.None));
        Assert.Equal(0, (await h.Get<ICachePanelReader>().Stats(CancellationToken.None)).Entries);
    }

    [Fact]
    public async Task Stats_report_entries_bytes_and_the_expired_backlog()
    {
        await using var h = new DashboardHarness(Batteries.Cache);
        var now = h.Clock.GetUtcNow().UtcDateTime;

        await using (var db = h.NewContext())
        {
            db.Set<CacheEntry>().AddRange(
                CacheEntry.For("fresh", new byte[10], Moment.Create(now.AddHours(1)), now),
                // Past its expiry but still a row: the purge sweep runs on its own schedule, and the gap
                // between "stops being served" and "actually deleted" is worth showing.
                CacheEntry.For("stale", new byte[5], Moment.Create(now.AddHours(-1)), now));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var stats = await h.Get<ICachePanelReader>().Stats(CancellationToken.None);

        Assert.Equal(2, stats.Entries);
        Assert.Equal(15, stats.Bytes);
        Assert.Equal(1, stats.Expired);
    }

    // Rows of one moment in no order of their own could stand on two pages, or on none.
    [Fact]
    public async Task Keys_that_expire_together_are_paged_by_their_name()
    {
        await using var h = new DashboardHarness(Batteries.Cache);
        await SeedAsync(h, "d", "a", "c", "b");
        var reader = h.Get<ICachePanelReader>();

        var (first, _) = await reader.Page(null, 0, 2, CancellationToken.None);
        var (second, _) = await reader.Page(null, 2, 2, CancellationToken.None);

        Assert.Equal(["a", "b", "c", "d"], first.Concat(second).Select(r => r.Key));
    }

    [Fact]
    public async Task An_empty_cache_reports_zero_bytes_rather_than_failing()
    {
        // SUM over no rows is NULL in SQL; a plain Sum() would throw on the nullable-to-long conversion.
        await using var h = new DashboardHarness(Batteries.Cache);

        Assert.Equal(0, (await h.Get<ICachePanelReader>().Stats(CancellationToken.None)).Bytes);
    }

    [Fact]
    public async Task Actions_on_an_unmapped_cache_are_no_ops()
    {
        await using var h = new DashboardHarness(registered: Batteries.All, mapped: Batteries.Jobs);
        var cache = h.Get<ICachePanelReader>();

        Assert.False(cache.IsAvailable);
        Assert.Equal(0, await cache.Evict("a", CancellationToken.None));
        Assert.Equal(0, await cache.Flush(CancellationToken.None));
    }

    private static async Task SeedAsync(DashboardHarness harness, params string[] keys)
    {
        var now = harness.Clock.GetUtcNow().UtcDateTime;
        await using var db = harness.NewContext();
        db.Set<CacheEntry>().AddRange(
            keys.Select(k => CacheEntry.For(k, [1, 2, 3], Moment.Create(now.AddHours(1)), now)));
        await db.SaveChangesAsync();
    }
}
