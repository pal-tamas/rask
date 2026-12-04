using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Cqrs;

namespace Rask.Data.Tests;

/// <summary>A supplier every shop may buy from: shared, and named by the fuels it supplies.</summary>
public sealed class SharedSupplier : Aggregate<Guid>, ISharedBy<GuidShop>
{
    private SharedSupplier() { }

    public string Name { get; private set; } = "";

    public static SharedSupplier Named(string name) => new() { Id = Guid.NewGuid(), Name = name };
}

/// <summary>A fuel every shop may sell: one row, shared by the shops that use it.</summary>
public sealed class SharedFuel : Aggregate<Guid>, ISharedBy<GuidShop>, IDeletable
{
    public const string InUse = "The fuel is still sold.";

    private SharedFuel() { }

    public string Name { get; private set; } = "";

    public BelongsTo<SharedSupplier>? Supplier { get; private set; }

    public static SharedFuel Named(string name, SharedSupplier? supplier = null) =>
        new() { Id = Guid.NewGuid(), Name = name, Supplier = supplier };

    public static void Configure(EntityTypeBuilder<SharedFuel> builder) => builder.WhenReferenced(InUse);
}

/// <summary>A shop's sale of a shared fuel.</summary>
public sealed class FuelSale : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private FuelSale() { }

    public Guid? TenantId { get; private set; }

    public BelongsTo<SharedFuel> Fuel { get; private set; }

    public static FuelSale Of(SharedFuel fuel) => new() { Id = Guid.NewGuid(), Fuel = fuel };
}

/// <summary>A shop's delivery of a shared fuel, naming it by a plain key, as the bulk writer writes it.</summary>
public sealed class FuelDelivery : Aggregate<Guid>, IBelongsTo<GuidShop>
{
    private FuelDelivery() { }

    public Guid? TenantId { get; private set; }

    public Guid SharedFuelId { get; private set; }

    public static FuelDelivery Of(SharedFuel fuel) => new() { Id = Guid.NewGuid(), SharedFuelId = fuel.Id };

    public static void Configure(EntityTypeBuilder<FuelDelivery> builder) =>
        builder.HasOne<SharedFuel>().WithMany().HasForeignKey(d => d.SharedFuelId);
}

/// <summary>
/// <see cref="ISharedBy{TTenant}" />: one row for every tenant, each reading the rows it uses — recorded by the save that
/// first names one, by <c>BulkInsert</c>, by an administrator's <c>ShareWith</c> — and every row read with no tenant or
/// across them; written by an administrator, or by a loader's <c>FindOrCreate</c>.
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
        Assert.Equal("shared_fuel_sharings", sharing.GetTableName());
        Assert.Equal(["TenantId", "SharedFuelId"], sharing.FindPrimaryKey()!.Properties.Select(static p => p.Name));
        Assert.Null(fuel.FindProperty(Columns.TenantId));
        Assert.Contains(fuel.GetDeclaredQueryFilters(), static f => f.Key == "Tenant");
    }

    [Fact]
    public async Task A_tenant_reads_the_shared_rows_it_named_and_no_other_tenant_does()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();

        using (TenantInFlight.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["diesel"], await SharedFuel.Select(static f => f.Name));
            Assert.Equal(["diesel"], await database.Context.Set<SharedFuel>().Select(static f => f.Name).ToListAsync(Token));
        }

        using (TenantInFlight.Use(Globex))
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
        using (TenantInFlight.Across())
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

        using (TenantInFlight.Use(Acme))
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

        using (AsAdmin())
        using (TenantInFlight.Use(Acme))
        {
            await SharedFuel.Named("hydrogen").Save(cancellationToken: Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["hydrogen"], await SharedFuel.Select(static f => f.Name));
        }
    }

    [Fact]
    public async Task A_shared_row_is_made_by_an_administrator_and_nobody_else()
    {
        await using var database = await StartDatabaseAsync();

        var refused = await Record.ExceptionAsync(async () => await SharedFuel.Named("kerosene").Save(cancellationToken: Token));

        Assert.IsType<ForbiddenException>(refused);
    }

    [Fact]
    public async Task A_shared_row_a_tenant_uses_is_not_deleted()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();
        using (TenantInFlight.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        Exception? refused;
        using (AsAdmin())
        {
            refused = await Record.ExceptionAsync(async () => await SharedFuel.Delete(diesel.Id, cancellationToken: Token));
        }

        Assert.Equal(SharedFuel.InUse, Assert.Single(Assert.IsType<RaskValidationException>(refused).Failures).Message);
        Assert.Equal(2, await SharedFuel.Count(cancellationToken: Token));
        Assert.Equal(1, await SharingRowsAsync(database));
    }

    [Fact]
    public async Task A_shared_row_only_its_uses_hold_is_deleted_with_them()
    {
        await using var database = await StartDatabaseAsync();
        var hydrogen = SharedFuel.Named("hydrogen");
        using (AsAdmin())
        {
            using (TenantInFlight.Use(Acme))
            {
                await hydrogen.Save(cancellationToken: Token);
            }

            await hydrogen.ShareWith(GuidShop.Open(Globex, "globex"), Token);
        }

        var shared = await SharingRowsAsync(database);
        using (AsAdmin())
        {
            await SharedFuel.Delete(hydrogen.Id, cancellationToken: Token);
        }

        Assert.Equal(2, shared);
        Assert.Equal(0, await SharedFuel.Count(cancellationToken: Token));
        Assert.Equal(0, await SharingRowsAsync(database));
    }

    [Fact]
    public async Task An_administrator_shares_a_row_with_a_tenant_and_takes_it_back()
    {
        await using var database = await StartDatabaseAsync();
        var (_, petrol) = await SeedFuelsAsync();
        var acme = GuidShop.Open(Acme, "acme");

        using (AsAdmin())
        {
            await petrol.ShareWith(acme, Token);
            await petrol.ShareWith(acme, Token);
        }

        List<string> shared;
        using (TenantInFlight.Use(Acme))
        {
            shared = await SharedFuel.Select(static f => f.Name);
        }

        using (AsAdmin())
        {
            await petrol.StopSharingWith(acme, Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["petrol"], shared);
            Assert.Empty(await SharedFuel.Select(static f => f.Name));
        }
    }

    [Fact]
    public async Task Sharing_by_hand_is_refused_to_anybody_but_an_administrator()
    {
        await using var database = await StartDatabaseAsync();
        var (_, petrol) = await SeedFuelsAsync();

        var refused = await Record.ExceptionAsync(() => petrol.ShareWith(GuidShop.Open(Acme, "acme"), Token));

        Assert.IsType<ForbiddenException>(refused);
    }

    [Fact]
    public async Task A_tenant_goes_on_using_a_row_its_rows_still_name()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();
        using (TenantInFlight.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        Exception? refused;
        using (AsAdmin())
        {
            refused = await Record.ExceptionAsync(() => diesel.StopSharingWith(GuidShop.Open(Acme, "acme"), Token));
        }

        Assert.IsType<RaskValidationException>(refused);
        Assert.Equal(1, await SharingRowsAsync(database));
    }

    [Fact]
    public async Task A_loader_finds_a_row_another_tenant_uses_and_makes_a_new_one_with_no_role()
    {
        await using var database = await StartDatabaseAsync();
        var (diesel, _) = await SeedFuelsAsync();
        using (TenantInFlight.Use(Acme))
        {
            await FuelSale.Of(diesel).Save(cancellationToken: Token);
        }

        SharedFuel found;
        using (TenantInFlight.Use(Globex))
        {
            found = await SharedFuel.FindOrCreate(f => f.Name == "diesel", () => SharedFuel.Named("diesel"), Token);
            await SharedFuel.FindOrCreate(f => f.Name == "lpg", () => SharedFuel.Named("lpg"), Token);
        }

        Assert.Equal(diesel.Id, found.Id);
        Assert.Equal(3, await SharedFuel.Count(cancellationToken: Token));
        using (TenantInFlight.Use(Globex))
        {
            Assert.Equal(["lpg"], await SharedFuel.Select(static f => f.Name));
        }
    }

    [Fact]
    public async Task Using_a_shared_row_uses_the_shared_rows_it_names()
    {
        await using var database = await StartDatabaseAsync();
        var supplier = SharedSupplier.Named("mol");
        var fuel = SharedFuel.Named("biodiesel", supplier);
        using (AsAdmin())
        {
            await supplier.Save(cancellationToken: Token);
            await fuel.Save(cancellationToken: Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            await FuelSale.Of(fuel).Save(cancellationToken: Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["mol"], await SharedSupplier.Select(static s => s.Name));
        }
    }

    [Fact]
    public async Task A_bulk_insert_of_a_tenants_rows_records_the_shared_rows_they_name()
    {
        await using var database = await StartDatabaseAsync();
        var (_, petrol) = await SeedFuelsAsync();

        using (TenantInFlight.Use(Acme))
        {
            await database.Context.BulkInsert([FuelDelivery.Of(petrol)], static o => o.SkipChangeTracking = true, Token);
        }

        using (TenantInFlight.Use(Acme))
        {
            Assert.Equal(["petrol"], await SharedFuel.Select(static f => f.Name));
        }
    }

    private static IDisposable AsAdmin() =>
        Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "admin")], "test")));

    private static async Task<(SharedFuel Diesel, SharedFuel Petrol)> SeedFuelsAsync()
    {
        var diesel = SharedFuel.Named("diesel");
        var petrol = SharedFuel.Named("petrol");
        using (AsAdmin())
        {
            await diesel.Save(cancellationToken: Token);
            await petrol.Save(cancellationToken: Token);
        }

        return (diesel, petrol);
    }

    private static Task<int> SharingRowsAsync(TestDatabase database) =>
        database.Context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM shared_fuel_sharings").SingleAsync(Token);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
