using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;

namespace Rask.Data.Tests;

/// <summary>
///     In a WebAssembly app, <c>AddRaskData</c> wires what a Rask server host would: the model surface points at the
///     app's context, and a save inside the page's work outdates the page's queries about what it wrote.
/// </summary>
[Collection(ProcessWideDbCollection.Name)]
public sealed class BrowserDataTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public BrowserDataTests() => Db.Reset();

    public void Dispose()
    {
        Db.Reset();
        _sqlite.Dispose();
    }

    [Fact]
    public void The_first_entry_into_the_pages_work_points_the_model_surface_at_the_apps_context()
    {
        var page = BrowserApp();

        page.GetRequiredService<ISessionWorkScope>().Enter(page)?.Dispose();

        Assert.True(Db.IsOn);
        Assert.True(ReadDb.IsOn);
    }

    [Fact]
    public async Task A_save_inside_the_pages_work_outdates_its_queries_about_that_aggregate_and_no_other()
    {
        var page = BrowserApp();
        await CreateSchemaAsync(page);
        using var rateCards = ListeningQuery.Reading(typeof(RateCard));
        using var unrelated = ListeningQuery.Reading(typeof(Ledger));

        using (page.GetRequiredService<ISessionWorkScope>().Enter(page))
        {
            await using var db = Db.CreateContext();
            db.Add(RateCard.For("HU"));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, rateCards.Outdates);
        Assert.Equal(0, unrelated.Outdates);
    }

    [Fact]
    public void The_server_build_of_AddRaskData_leaves_the_session_wiring_to_the_host()
    {
        var services = new ServiceCollection();

        services.AddRaskData<RaskDbContext>();

        // The Rask package's server half registers it; a second would enter every session's work twice.
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(ISessionWorkScope));
    }

    // The container a WASM app builds: one provider for the page, its scoped services resolved from the root.
    private IServiceProvider BrowserApp()
    {
        var services = new ServiceCollection();
        services.AddRaskData<RaskDbContext>();
        services.AddDbContextFactory<RaskDbContext>((sp, o) => o
            .UseSqlite(_sqlite.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(_sqlite.ConnectionString));
        services.AddRaskEvents();

        // What AddRaskData adds on its browser build.
        BrowserData.Add(services);
        return services.BuildServiceProvider();
    }

    private static async Task CreateSchemaAsync(IServiceProvider services)
    {
        await using var db = await services.GetRequiredService<IDbContextFactory<RaskDbContext>>().CreateDbContextAsync();
        await db.Database.EnsureCreatedAsync();
    }
}
