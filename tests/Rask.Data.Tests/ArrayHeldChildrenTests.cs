using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Rask.Data.Tests.Arrays;

namespace Rask.Data.Tests;

/// <summary>
/// Children an aggregate declares as a read-only collection initialised to <c>[]</c>, <c>Array.Empty</c> or an
/// array — a fixed-size collection EF Core cannot add to — load, refill, add and remove like any other.
/// </summary>
public sealed class ArrayHeldChildrenTests : IAsyncLifetime
{
    private const int Acme = 7;

    private static readonly Guid Initech = Guid.CreateVersion7();

    private readonly InMemorySqlite _sqlite = new();
    private readonly InMemorySqlite _handWired = new();
    private ServiceProvider _app;

    // The model surface pointed at this class's app for the test's flow alone (Db.Use): a constructor runs in the flow
    // its test does, which InitializeAsync, being async, does not hand on.
    private readonly IDisposable _db;

    public ArrayHeldChildrenTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskEvents();
        services.AddRaskData<RaskDbContext>();
        services.AddDbContextFactory<RaskDbContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));
        services.AddDbContextFactory<HandWiredFlatbedContext>((sp, o) => o
            .UseSqlite(_handWired.ConnectionString)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = await OpenAsync();
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
        _handWired.Dispose();
    }

    [Fact]
    public async Task A_flatbed_with_rows_declared_empty_loads_them_and_their_readings_by_id()
    {
        var issued = await IssueAsync((1, 12.5m, [100, 101]), (2, 3.25m, []));

        Flatbed? found;
        using (TenantInFlight.Use(Acme))
        {
            found = await Flatbed.Find(issued.Id, cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.NotNull(found);
        Assert.Equal(["1:12.5:100,101", "2:3.25:"], Describe(found));
    }

    [Fact]
    public async Task A_flatbed_found_refilled_and_saved_syncs_its_rows_and_readings()
    {
        var issued = await IssueAsync((1, 12.5m, [100, 101]), (2, 3.25m, [5]), (3, 2m, []));

        using (TenantInFlight.Use(Acme))
        {
            var flatbed = await Flatbed.Find(issued.Id, cancellationToken: TestContext.Current.CancellationToken);
            flatbed!.Fill([(1, 12.5m, [101, 102]), (2, 4m, [5]), (4, 1m, [7])]);
            await flatbed.Save(cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal(["1:12.5:101,102", "2:4:5", "4:1:7"], await StoredAsync(issued.Id));
    }

    [Fact]
    public async Task A_flatbed_refilled_in_place_syncs_its_rows_and_readings()
    {
        var issued = await IssueAsync((1, 12.5m, [100]), (2, 3.25m, []));

        using (TenantInFlight.Use(Acme))
        {
            await Flatbed.Update(issued.Id, s => s.Fill([(2, 3.25m, [9]), (3, 1m, [])]),
                cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal(["2:3.25:9", "3:1:"], await StoredAsync(issued.Id));
    }

    [Fact]
    public async Task A_query_including_the_rows_loads_them_tracked_and_untracked()
    {
        var issued = await IssueAsync((1, 12.5m, [100]), (2, 3.25m, [200, 201]));
        await using var context = await OpenAsync();

        Flatbed tracked;
        Flatbed untracked;
        using (TenantInFlight.Use(Acme))
        {
            tracked = await context.Set<Flatbed>().Include(s => s.Packings).ThenInclude(f => f.Readings)
                .SingleAsync(s => s.Id == issued.Id, TestContext.Current.CancellationToken);
            untracked = await context.Set<Flatbed>().AsNoTracking()
                .Include(s => s.Packings).ThenInclude(f => f.Readings)
                .SingleAsync(s => s.Id == issued.Id, TestContext.Current.CancellationToken);
        }

        Assert.Equal(["1:12.5:100", "2:3.25:200,201"], Describe(tracked));
        Assert.Equal(["1:12.5:100", "2:3.25:200,201"], Describe(untracked));
    }

    [Fact]
    public async Task A_tote_of_guid_tenants_loads_adds_and_removes_items_keyed_by_the_store()
    {
        var tote = Tote.Packed("C-1", "bolt", "nut");
        using (TenantInFlight.Use(Initech))
        {
            await tote.Save(cancellationToken: TestContext.Current.CancellationToken);

            var found = await Tote.Find(tote.Id, cancellationToken: TestContext.Current.CancellationToken);
            found!.Remove("nut");
            found.Add("washer");
            found.Items.Single(i => i.Name == "bolt").Tag("steel");
            await found.Save(cancellationToken: TestContext.Current.CancellationToken);

            await Tote.Update(tote.Id, c => c.Add("screw"), cancellationToken: TestContext.Current.CancellationToken);
        }

        Tote? stored;
        using (TenantInFlight.Use(Initech))
        {
            stored = await Tote.Find(tote.Id, cancellationToken: TestContext.Current.CancellationToken);
        }

        Assert.Equal(
            ["bolt:new,steel", "screw:new", "washer:new"],
            stored!.Items.Select(Tagged).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_context_wired_by_hand_loads_rows_declared_empty()
    {
        var factory = _app.GetRequiredService<IDbContextFactory<HandWiredFlatbedContext>>();
        await using (var schema = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
        {
            await schema.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        }

        Flatbed loaded;
        using (TenantInFlight.Use(Acme))
        {
            await using (var writer = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken))
            {
                await Flatbed.Issue("H-1", (1, 2m, [10, 11])).Save(db: writer, cancellationToken: TestContext.Current.CancellationToken);
                await writer.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using var reader = await factory.CreateDbContextAsync(TestContext.Current.CancellationToken);
            loaded = await reader.Set<Flatbed>().Include(t => t.Packings).ThenInclude(f => f.Readings)
                .SingleAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(["1:2:10,11"], Describe(loaded));
    }

    private static async Task<Flatbed> IssueAsync(params (int, decimal, int[])[] rows)
    {
        using (TenantInFlight.Use(Acme))
        {
            var flatbed = Flatbed.Issue("S-1", rows);
            await flatbed.Save(cancellationToken: TestContext.Current.CancellationToken);
            return flatbed;
        }
    }

    private async Task<List<string>> StoredAsync(int flatbedId)
    {
        using (TenantInFlight.Use(Acme))
        {
            var flatbed = await Flatbed.Find(flatbedId, cancellationToken: TestContext.Current.CancellationToken);
            return Describe(flatbed!);
        }
    }

    private static List<string> Describe(Flatbed flatbed) => [.. flatbed.Packings.OrderBy(static f => f.StandNo).Select(Described)];

    // Methods of their own, so no LINQ lambda nests in another (a LINQ lambda nested in another costs the square of the models in scope: https://github.com/dotnet/roslyn/issues/86684).
    private static string Described(FlatbedFill fill) =>
        FormattableString.Invariant($"{fill.StandNo}:{fill.Quantity:0.###}:") + string.Join(',', fill.Readings.Select(static r => r.Litres).Order());

    private static string Tagged(ToteItem item) =>
        item.Name + ":" + string.Join(',', item.Tags.Select(static t => t.Text).Order(StringComparer.Ordinal));

    private async Task<RaskDbContext> OpenAsync() =>
        await _app.GetRequiredService<IDbContextFactory<RaskDbContext>>()
            .CreateDbContextAsync(TestContext.Current.CancellationToken);
}
