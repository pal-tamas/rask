using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rask.Tests.Shared;

namespace Rask.Storage.Tests;

/// <summary>
///     An app that never called <c>MapRaskStorage()</c> is told so when it makes the first link that needs it, once — and an
///     app that makes none is told nothing.
/// </summary>
public sealed class UnmappedLinkTests : IAsyncDisposable
{
    private const string Told = "MapRaskStorage() was never called";

    private readonly InMemorySqlite _database = new();
    private readonly CapturingLoggerProvider _log = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"rask-storage-unmapped-{Guid.NewGuid():N}");
    private WebApplication? _app;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }

        await _database.DisposeAsync();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task An_app_that_makes_no_link_is_told_nothing_when_it_starts_or_stores_a_file()
    {
        var files = await StartAsync(map: false);

        await SavedAsync(files, isPublic: true);

        Assert.Equal(0, Warnings());
    }

    [Fact]
    public async Task The_first_link_of_an_app_that_mapped_no_routes_tells_it_and_the_next_ones_do_not()
    {
        var files = await StartAsync(map: false);
        var id = await SavedAsync(files, isPublic: true);

        _ = files.Url(id);
        var afterTheFirst = Warnings();
        _ = files.Url(id);
        _ = await files.Share(id, Token).For(TimeSpan.FromMinutes(5));

        Assert.Equal((1, 1), (afterTheFirst, Warnings()));
    }

    [Fact]
    public async Task A_temporary_link_tells_it_too()
    {
        var files = await StartAsync(map: false);
        var id = await SavedAsync(files, isPublic: false);

        _ = await files.Share(id, Token).For(TimeSpan.FromMinutes(5));

        Assert.Equal(1, Warnings());
    }

    [Fact]
    public async Task An_app_that_mapped_them_is_told_nothing()
    {
        var files = await StartAsync(map: true);
        var id = await SavedAsync(files, isPublic: true);

        _ = files.Url(id);
        _ = await files.Share(id, Token).For(TimeSpan.FromMinutes(5));

        Assert.Equal(0, Warnings());
    }

    private int Warnings() => _log.Messages.Count(static m => m.Contains(Told, StringComparison.Ordinal));

    private static async Task<Guid> SavedAsync(IFiles files, bool isPublic)
    {
        using var content = new MemoryStream(Samples.Png());
        var saving = files.Save(content, "logo.png");
        return (await (isPublic ? saving.Public() : saving)).Id;
    }

    private async Task<IFiles> StartAsync(bool map)
    {
        Directory.CreateDirectory(_root);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.WebHost.UseTestServer();
        builder.Logging.AddProvider(_log);
        builder.Services.AddRouting();
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddRaskStorage<StorageDbContext>(o =>
        {
            o.Disk.Root = Path.Combine(_root, "files");
            o.Provider = StorageProvider.Disk;
            o.DataVolume = Path.Combine(_root, "no-such-volume");
        });
        builder.Services.AddDbContextFactory<StorageDbContext>(o => o.UseSqlite(_database.ConnectionString));

        _app = builder.Build();
        if (map)
        {
            _app.MapRaskStorage();
        }

        await using (var db = await _app.Services.GetRequiredService<IDbContextFactory<StorageDbContext>>().CreateDbContextAsync(Token))
        {
            await db.Database.EnsureCreatedAsync(Token);
        }

        await _app.StartAsync(Token);
        return _app.Services.GetRequiredService<IFiles>();
    }
}
