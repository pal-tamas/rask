using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Rask.Data.Tests.Excise;

namespace Rask.Data.Tests;

/// <summary>A context of its own, so the model EF caches under the rules is never another test's.</summary>
public sealed class TenantReferenceContext(DbContextOptions<TenantReferenceContext> options) : RaskDbContext(options);

/// <summary>
/// The tenant reference is the write model's — a foreign key a migration makes from a table that belongs to the app's
/// tenant. The read model, whose tenant is its read face, builds without it and reads as it did.
/// </summary>
public sealed class TenantReferencesReadModelTests : IAsyncLifetime
{
    private readonly SqliteConnection _keeper = new($"Data Source=rask-tenant-read-{Guid.NewGuid():N};Mode=Memory;Cache=Shared");
    private TestDatabase<TenantReferenceContext> _database;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        NameTheTenant();
        await _keeper.OpenAsync(Ct);
        _database = await TestDatabase.Start<TenantReferenceContext>(o => o.UseSqlite(_keeper.ConnectionString), cancellationToken: Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await _database.DisposeAsync();
        await _keeper.DisposeAsync();
        CurrentRows.Reset();
    }

    [Fact]
    public async Task A_read_face_query_and_a_write_both_run_under_tenant_references()
    {
        // Started in InitializeAsync, whose flow ends before the test runs: bound here for the model surface.
        using var bound = BindTheTest();
        _database.Context.Add(NumberShop.Open(7, "Acme"));
        await _database.Context.SaveChangesAsync(Ct);
        _database.Context.ChangeTracker.Clear();

        var shop = (await NumberShop.Find(7, Ct))!;
        shop.Rename("Acme Ltd");
        await shop.Save(cancellationToken: Ct);
        var read = await NumberShop.Where(s => s.Id == 7);

        Assert.Equal(["Acme Ltd"], read.Select(static s => s.Name));
    }

    [Fact]
    public async Task A_save_after_ef_core_built_the_model_again_since_the_read_writes_what_changed()
    {
        using var bound = BindTheTest();
        _database.Context.Add(NumberShop.Open(7, "Acme"));
        await _database.Context.SaveChangesAsync(Ct);
        var shop = (await NumberShop.Find(7, Ct))!;
        ForgetTheModel();

        shop.Rename("Acme Ltd");
        await shop.Save(cancellationToken: Ct);

        var read = await NumberShop.Where(s => s.Id == 7);
        Assert.Equal(["Acme Ltd"], read.Select(static s => s.Name));
    }

    [Fact]
    public void The_write_model_still_points_a_tenant_s_table_at_the_tenant()
    {
        var goods = _database.Context.Model.FindEntityType(typeof(TaxedGood))!;

        var reference = goods.FindAnnotation("Rask:TenantReference")?.Value as string;

        Assert.EndsWith("-> guid_shops(id)", reference, StringComparison.Ordinal);
    }

    // GuidShop is the app's tenant here, as the generated registration of the aggregate that derives TenantAggregate names it.
    // Registered for the calling flow alone (CurrentRows.Use): the model is built under it, and a model EF Core builds
    // again in the test's own flow must be built under it too, or the next test is handed one without the reference.
    private static void NameTheTenant() =>
        CurrentRows.Use(new CurrentRow<GuidShopRead, Guid>(
            CurrentRowKind.Tenant, typeof(GuidShop), static key => row => row.Id == key, static row => row.Id));

    // What InitializeAsync set up, for the test's flow, which InitializeAsync's does not reach.
    private IDisposable BindTheTest()
    {
        NameTheTenant();
        return _database.Bind();
    }

    // As EF Core's model cache does once the process's other context types fill it — one cache of bounded size for every
    // model of the process: it lets this context's model go, and the next context builds one again of the same shape.
    private void ForgetTheModel()
    {
        var cache = _database.Context.GetService<IMemoryCache>();
        var keys = _database.Context.GetService<IModelCacheKeyFactory>();
        cache.Remove(keys.Create(_database.Context, designTime: false));
        cache.Remove(keys.Create(_database.Context, designTime: true));
    }
}
