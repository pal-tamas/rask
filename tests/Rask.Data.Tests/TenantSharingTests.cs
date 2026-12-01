using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>A fuel every shop may sell: one row, shared by the shops that use it.</summary>
public sealed class SharedFuel : Aggregate<Guid>, ISharedBy<GuidShop>, IDeletable
{
    private SharedFuel() { }

    public string Name { get; private set; } = "";

    public static SharedFuel Named(string name) => new() { Id = Guid.NewGuid(), Name = name };
}

/// <summary>A shop's sale of a shared fuel.</summary>
public sealed class FuelSale : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private FuelSale() { }

    public BelongsTo<SharedFuel> Fuel { get; private set; }

    public static FuelSale Of(SharedFuel fuel) => new() { Id = Guid.NewGuid(), Fuel = fuel };
}

/// <summary>
/// <see cref="ISharedBy{TTenant}" />: one row for every tenant, each reading the rows it uses — recorded by the save that
/// first names one — and every row read with no tenant or across them.
/// </summary>
public sealed class TenantSharingTests : IDisposable
{
    private static readonly Guid Acme = new("6e1a2b3c-1b0c-4a3e-9b1a-0000000000a1");
    private static readonly Guid Globex = new("6e1a2b3c-1b0c-4a3e-9b1a-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_shared_aggregate_has_a_sharing_table_keyed_by_tenant_and_row()
    {
        await using var database = await StartDatabaseAsync();

        var sharing = database.Context.Model.FindEntityType("SharedFuelSharing");
        var fuel = database.Context.Model.FindEntityType(typeof(SharedFuel))!;

        Assert.NotNull(sharing);
        Assert.Equal(["TenantId", "SharedFuelId"], sharing.FindPrimaryKey()!.Properties.Select(static p => p.Name));
        Assert.Null(fuel.FindProperty(Columns.TenantId));
        Assert.Contains(fuel.GetDeclaredQueryFilters(), static f => f.Key == "Tenant");
    }

    [Fact]
    public async Task A_tenant_reads_the_shared_rows_it_named_and_no_other_tenant_does()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();

        using (Tenant.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        using (Tenant.Use(Acme))
        {
            Assert.Equal(["diesel"], await SharedFuel.Select(static f => f.Name));
            Assert.Equal(["diesel"], await database.Context.Set<SharedFuel>().Select(static f => f.Name).ToListAsync(Token));
        }

        using (Tenant.Use(Globex))
        {
            Assert.Empty(await SharedFuel.Select(static f => f.Name));
        }
    }

    [Fact]
    public async Task Every_shared_row_is_read_across_tenants_and_with_no_tenant()
    {
        await using var database = await StartDatabaseAsync();
        await SeedFuelsAsync();

        var withNone = await SharedFuel.Count(cancellationToken: Token);
        int across;
        using (Tenant.Across())
        {
            across = await SharedFuel.Count(cancellationToken: Token);
        }

        Assert.Equal(2, withNone);
        Assert.Equal(2, across);
    }

    [Fact]
    public async Task A_use_is_recorded_once_however_many_saves_name_the_row()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();

        using (Tenant.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        Assert.Equal(1, await SharingRowsAsync(database));
    }

    [Fact]
    public async Task A_shared_row_made_in_a_tenant_is_that_tenants_at_once()
    {
        await using var database = await StartDatabaseAsync();

        using (Tenant.Use(Acme))
        {
            await SharedFuel.Named("hydrogen").Save(cancellationToken: Token);
        }

        using (Tenant.Use(Acme))
        {
            Assert.Equal(["hydrogen"], await SharedFuel.Select(static f => f.Name));
        }
    }

    [Fact]
    public async Task A_shared_row_a_tenant_uses_is_not_deleted()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();
        using (Tenant.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        var refused = await Record.ExceptionAsync(async () => await SharedFuel.Delete(diesel.Id, cancellationToken: Token));

        Assert.NotNull(refused);
        Assert.Equal(2, await SharedFuel.Count(cancellationToken: Token));
    }

    private static async Task<(SharedFuel Diesel, SharedFuel Petrol)> SeedFuelsAsync()
    {
        var diesel = SharedFuel.Named("diesel");
        var petrol = SharedFuel.Named("petrol");
        await diesel.Save(cancellationToken: Token);
        await petrol.Save(cancellationToken: Token);
        return (diesel, petrol);
    }

    private static Task<int> SharingRowsAsync(TestDatabase database) =>
        database.Context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"SharedFuelSharing\"").SingleAsync(Token);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
