using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Rask.Dashboard.Pages;
using Rask.Storage;
using Rask.Testing;

namespace Rask.Dashboard.Tests;

/// <summary>
/// The Storage tab reads the <c>StoredFile</c> table directly, the same way the cache page reads its entries — no
/// store is enumerated, so a bucket with a million objects costs one indexed query, not a listing.
/// </summary>
public sealed class StoragePageTests
{
    [Fact]
    public async Task Stats_count_files_bytes_and_public_ones_per_provider()
    {
        await using var h = new DashboardHarness(Batteries.Storage);
        var files = h.Get<IFiles>();
        await files.Save(new MemoryStream(new byte[100]), "a.bin", TestContext.Current.CancellationToken);
        await files.Save(new MemoryStream(new byte[50]), "b.bin", TestContext.Current.CancellationToken).Public();

        var stats = await h.Get<IStoragePanelReader>().Stats(CancellationToken.None);

        Assert.Equal(2, stats.Files);
        Assert.Equal(150, stats.Bytes);
        Assert.Equal(1, stats.Public);
        var usage = Assert.Single(stats.ByProvider);
        Assert.Equal(StorageProvider.Database, usage.Provider); // the default
        Assert.Equal(StorageProvider.Database, stats.ActiveProvider);
    }

    [Fact]
    public async Task An_empty_store_reports_zero_rather_than_failing()
    {
        // SUM over no rows is NULL in SQL; the per-provider grouping has to come back empty, not throw.
        await using var h = new DashboardHarness(Batteries.Storage);

        var stats = await h.Get<IStoragePanelReader>().Stats(CancellationToken.None);

        Assert.Equal(0, stats.Files);
        Assert.Equal(0, stats.Bytes);
        Assert.Empty(stats.ByProvider);
    }

    [Fact]
    public async Task Files_list_newest_first_and_filter_by_name()
    {
        await using var h = new DashboardHarness(Batteries.Storage);
        var files = h.Get<IFiles>();
        await files.Save(new MemoryStream("one"u8.ToArray()), "invoice-1.txt", TestContext.Current.CancellationToken);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await files.Save(new MemoryStream("two"u8.ToArray()), "photo.txt", TestContext.Current.CancellationToken);
        h.Clock.Advance(TimeSpan.FromMinutes(1));
        await files.Save(new MemoryStream("three"u8.ToArray()), "invoice-2.txt", TestContext.Current.CancellationToken);

        var reader = h.Get<IStoragePanelReader>();
        var (all, total) = await reader.Page(null, 0, 10, CancellationToken.None);
        var (matching, matched) = await reader.Page("invoice", 0, 10, CancellationToken.None);

        Assert.Equal(3, total);
        Assert.Equal(["invoice-2.txt", "photo.txt", "invoice-1.txt"], all.Select(r => r.Name));
        Assert.Equal(2, matched);
        Assert.All(matching, r => Assert.StartsWith("invoice", r.Name, StringComparison.Ordinal));
    }

    // Rows of one moment in no order of their own could stand on two pages, or on none.
    [Fact]
    public async Task Files_saved_at_one_moment_are_paged_by_their_key()
    {
        await using var h = new DashboardHarness(Batteries.Storage);
        await using (var db = h.NewContext())
        {
            foreach (var digit in "7294610583af")
            {
                var file = db.Entry(new StoredFile());
                file.Property(f => f.Id).CurrentValue = Guid.Parse(new string(digit, 32));
                file.State = EntityState.Added;
                await db.SaveChangesAsync(TestContext.Current.CancellationToken); // one at a time: a save of many writes them in the key's order
            }
        }

        var reader = h.Get<IStoragePanelReader>();
        var (first, _) = await reader.Page(null, 0, 6, CancellationToken.None);
        var (second, _) = await reader.Page(null, 6, 6, CancellationToken.None);
        var ids = first.Concat(second).Select(r => r.Id.ToString()).ToList();

        Assert.Equal(ids.OrderDescending(StringComparer.Ordinal), ids);
        Assert.Equal(12, ids.Distinct().Count());
    }

    [Fact]
    public async Task An_unregistered_store_is_not_available()
    {
        await using var h = new DashboardHarness(Batteries.Cache);

        Assert.False(h.Get<IStoragePanelReader>().IsAvailable);
    }

    [Fact]
    public async Task An_unmapped_store_is_not_available()
    {
        await using var h = new DashboardHarness(registered: Batteries.All, mapped: Batteries.Jobs);
        var storage = h.Get<IStoragePanelReader>();

        Assert.False(storage.IsAvailable);
        Assert.Equal(0, (await storage.Page(null, 0, 10, CancellationToken.None)).Total);
    }

    [Fact]
    public async Task The_page_lists_uploaded_names_as_text_and_says_disk_files_are_not_backed_up()
    {
        // A file name is text a stranger typed. The console shows it, so it has to arrive as text.
        await using var h = new DashboardHarness(Batteries.Storage, storage: o => o.Provider = StorageProvider.Disk);
        await h.Get<IFiles>().Save(new MemoryStream("x"u8.ToArray()), "report <img src=x onerror=alert(1)>.txt", TestContext.Current.CancellationToken);

        var page = Rendered.Render(ActivatorUtilities.CreateInstance<StoragePage>(h.Services), h.Services);
        page.Shows("report");
        var html = page.Html;

        Assert.Contains("report &lt;img", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<img src=x", html, StringComparison.Ordinal);
        Assert.Contains("Files on disk live on this host only", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Files_in_the_database_carry_no_disk_warning()
    {
        await using var h = new DashboardHarness(Batteries.Storage);
        await h.Get<IFiles>().Save(new MemoryStream("x"u8.ToArray()), "kept.txt", TestContext.Current.CancellationToken);

        var page = Rendered.Render(ActivatorUtilities.CreateInstance<StoragePage>(h.Services), h.Services);
        page.Shows("kept.txt");

        Assert.DoesNotContain("Files on disk live on this host only", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_the_battery_the_page_says_how_to_add_it()
    {
        await using var h = new DashboardHarness(Batteries.Cache);

        var page = Rendered.Render(ActivatorUtilities.CreateInstance<StoragePage>(h.Services), h.Services);
        // Waited on the call rather than the heading, whose apostrophe the page encodes.
        page.Shows("AddRaskStorage");
        var html = page.Html;

        Assert.Contains("modelBuilder.AddRaskStorage()", html, StringComparison.Ordinal);
    }
}
