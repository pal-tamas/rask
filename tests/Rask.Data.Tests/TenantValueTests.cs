using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.DependencyInjection;
using Rask.Cqrs;

namespace Rask.Data.Tests;

/// <summary>
///     <see cref="PerTenant{TAggregate}" />: each tenant's own reference on a row every tenant shares — kept on the
///     tenant's sharing row, read and written for the tenant in flight only, queried through it, and a save that changes
///     nothing else the tenant's own write.
/// </summary>
public sealed class TenantValueTests : IDisposable
{
    private static readonly Guid Acme = new("8e1a2b3c-1b0c-4a3e-9b1a-0000000000a1");
    private static readonly Guid Globex = new("8e1a2b3c-1b0c-4a3e-9b1a-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task The_value_is_a_column_of_the_sharing_table_and_none_of_the_shared_rows_own()
    {
        await using var database = await StartDatabaseAsync();

        var sharing = database.Context.Model.FindEntityType("StockSharing")!;
        var stock = database.Context.Model.FindEntityType(typeof(Stock))!;

        Assert.NotNull(sharing.FindProperty("AisleId"));
        Assert.NotNull(sharing.FindProperty("MakerId"));
        Assert.Null(stock.FindProperty("AisleId"));
        Assert.Contains(sharing.GetForeignKeys(), static k => k.PrincipalEntityType.ClrType == typeof(Aisle) && k.DeleteBehavior == DeleteBehavior.NoAction);
    }

    [Fact]
    public void Rasks_differ_creates_the_sharing_table_with_the_tenants_values_beside_its_key()
    {
        // UseRaskSqlite, UseRaskSqlServer and UseRaskPostgres create a schema through Rask's differ, which fills each new
        // sharing table by the shared row's half of its key — not by a PerTenant's column next to it.
        using var context = new RaskDbContext(
            OptionsLayout.LikeAddDbContext<RaskDbContext>().UseSqlite(_sqlite.ConnectionString).WithRaskDiffer().Options);

        var model = context.GetService<IDesignTimeModel>().Model;
        var table = model.FindEntityType("StockSharing")!;
        var stored = StoreObjectIdentifier.Table(table.GetTableName()!, table.GetSchema());
        string Column(string property) => table.FindProperty(property)!.GetColumnName(stored)!;

        var operations = context.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());

        var sharing = Assert.Single(operations.OfType<CreateTableOperation>(), t => t.Name == table.GetTableName());
        Assert.Equal([Column("TenantId"), Column("StockId")], sharing.PrimaryKey!.Columns);
        Assert.Contains(sharing.Columns, c => c.Name == Column("AisleId") && c.IsNullable);
    }

    [Fact]
    public async Task Each_tenant_keeps_its_own_value_and_reads_no_other_tenants()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var mine = await AisleInAsync(Acme, "A1");
        var theirs = await AisleInAsync(Globex, "G7");

        using (TenantInFlight.Use(Acme))
        {
            await Stock.Place(stock.Id, mine.Id, Token);
        }

        using (TenantInFlight.Use(Globex))
        {
            await Stock.Place(stock.Id, theirs.Id, Token);
        }

        Assert.Equal(mine.Id, (await FindInAsync(Acme, stock.Id)).Aisle?.Id);
        Assert.Equal(theirs.Id, (await FindInAsync(Globex, stock.Id)).Aisle?.Id);
    }

    [Fact]
    public async Task A_tenant_with_no_value_reads_none_and_so_does_a_read_across_the_tenants()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var mine = await AisleInAsync(Acme, "A1");
        using (TenantInFlight.Use(Acme))
        {
            await Stock.Place(stock.Id, mine.Id, Token);
        }

        Stock? across;
        using (TenantInFlight.Across())
        {
            across = await Stock.Find(stock.Id, Token);
        }

        Assert.Null((await FindInAsync(Globex, stock.Id)).Aisle);
        Assert.Null(across!.Aisle);
    }

    [Fact]
    public async Task The_read_face_filters_orders_and_navigates_by_the_tenants_own_value()
    {
        await using var database = await StartDatabaseAsync();
        var oats = await SharedStockAsync("oats");
        var rye = await SharedStockAsync("rye");
        var first = await AisleInAsync(Acme, "A1");
        var second = await AisleInAsync(Acme, "A2");
        using (TenantInFlight.Use(Acme))
        {
            await Stock.Place(oats.Id, second.Id, Token);
            await Stock.Place(rye.Id, first.Id, Token);
        }

        List<string> filed, ordered, aisles, included;
        List<int> grouped;
        using (TenantInFlight.Use(Acme))
        {
            filed = await Stock.Where(s => s.AisleId == first.Id).Select(static s => s.Name);
            ordered = await Stock.Where(static s => s.AisleId != null).OrderBy(static s => s.Aisle!.Name).Select(static s => s.Name);
            aisles = await Stock.Where(static s => s.Name == "oats").Select(static s => s.Aisle!.Name);
            included = [.. (await Stock.Include(static s => s.Aisle)).Select(static s => s.Aisle!.Name).Order()];
            grouped = [.. Stock.AsQueryable().GroupBy(static s => s.AisleId).Select(static g => g.Count())];
        }

        List<string> elsewhere;
        using (TenantInFlight.Use(Globex))
        {
            elsewhere = await Stock.Where(s => s.AisleId == first.Id).Select(static s => s.Name);
        }

        Assert.Equal(["rye"], filed);
        Assert.Equal(["rye", "oats"], ordered);
        Assert.Equal(["A2"], aisles);
        Assert.Equal(["A1", "A2"], included);
        Assert.Equal([1, 1], grouped);
        Assert.Empty(elsewhere);
    }

    [Fact]
    public async Task The_write_model_compares_the_tenants_own_value_in_SQL()
    {
        await using var database = await StartDatabaseAsync();
        var oats = await SharedStockAsync("oats");
        await SharedStockAsync("rye");
        var mine = await AisleInAsync(Acme, "A1");
        using (TenantInFlight.Use(Acme))
        {
            await Stock.Place(oats.Id, mine.Id, Token);
        }

        int named, placed, unplaced;
        using (TenantInFlight.Use(Acme))
        {
            named = await database.Context.Set<Stock>().CountAsync(s => s.Aisle == mine.Id, Token);
            placed = await database.Context.Set<Stock>().CountAsync(static s => s.Aisle != null, Token);
            unplaced = await database.Context.Set<Stock>().CountAsync(static s => s.Aisle == null, Token);
        }

        Assert.Equal((1, 1, 1), (named, placed, unplaced));
    }

    [Fact]
    public async Task Writing_a_value_outside_a_tenant_is_refused_with_how_to_choose_one()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var mine = await AisleInAsync(Acme, "A1");

        var refused = await Record.ExceptionAsync(() => PlaceAsync(stock.Id, mine.Id));
        Exception? across;
        using (TenantInFlight.Across())
        {
            across = await Record.ExceptionAsync(() => PlaceAsync(stock.Id, mine.Id));
        }

        Assert.Contains("Tenant.Use", Assert.IsType<InvalidOperationException>(refused).Message, StringComparison.Ordinal);
        Assert.Contains("across", Assert.IsType<InvalidOperationException>(across).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_value_naming_another_tenants_row_is_refused_under_its_field()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var theirs = await AisleInAsync(Globex, "G7");

        Exception? refused;
        using (TenantInFlight.Use(Acme))
        {
            refused = await Record.ExceptionAsync(() => PlaceAsync(stock.Id, theirs.Id));
        }

        Assert.Equal(["Aisle"], Assert.Single(Assert.IsType<RaskValidationException>(refused).Failures).Fields);
        Assert.Null((await FindInAsync(Acme, stock.Id)).Aisle);
    }

    [Fact]
    public async Task A_value_naming_a_shared_row_makes_the_tenant_use_it()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var maker = StockMaker.Named("mol");
        using (AsRole("admin"))
        {
            await maker.Save(cancellationToken: Token);
        }

        List<string> used;
        using (AsRole("buyer"))
        using (TenantInFlight.Use(Acme))
        {
            await Stock.Credit(stock.Id, maker.Id, Token);
            used = await StockMaker.Select(static m => m.Name);
        }

        Assert.Equal(["mol"], used);
        Assert.Equal(maker.Id, (await FindInAsync(Acme, stock.Id)).Maker?.Key);
    }

    [Fact]
    public async Task A_save_that_changes_only_the_tenants_value_asks_its_own_roles_and_no_shared_rows()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var mine = await AisleInAsync(Acme, "A1");
        var maker = StockMaker.Named("mol");
        using (AsRole("admin"))
        {
            await maker.Save(cancellationToken: Token);
        }

        Exception? placed, credited, renamed;
        using (AsRole("clerk"))
        using (TenantInFlight.Use(Acme))
        {
            placed = await Record.ExceptionAsync(() => Stock.Place(stock.Id, mine.Id, Token));
            credited = await Record.ExceptionAsync(() => Stock.Credit(stock.Id, maker.Id, Token));
            renamed = await Record.ExceptionAsync(() => Stock.Rename(stock.Id, "barley", Token));
        }

        Assert.Null(placed);
        Assert.IsType<ForbiddenException>(credited);
        Assert.IsType<ForbiddenException>(renamed);
        Assert.Equal(("oats", (Guid?)null), ((await FindInAsync(Acme, stock.Id)).Name, (Guid?)(await FindInAsync(Acme, stock.Id)).Maker?.Key));
    }

    [Fact]
    public async Task The_aggregates_rules_and_its_event_see_the_tenants_value_change()
    {
        await using var database = await StartDatabaseAsync();
        var oats = await SharedStockAsync("oats");
        var frozen = await SharedStockAsync("frozen");
        var mine = await AisleInAsync(Acme, "A1");
        using var events = Events.Fake();

        Exception? refused;
        using (TenantInFlight.Use(Acme))
        {
            await Stock.Place(oats.Id, mine.Id, Token);
            refused = await Record.ExceptionAsync(() => Stock.Place(frozen.Id, mine.Id, Token));
        }

        var updated = events.Raised<StockUpdated>().Only();
        Assert.True(updated.Changed.Has(static s => s.Aisle));
        Assert.Equal(Stock.Frozen, Assert.Single(Assert.IsType<RaskValidationException>(refused).Failures).Message);
    }

    [Fact]
    public async Task A_shared_row_made_in_a_tenant_with_a_value_keeps_it_for_that_tenant()
    {
        await using var database = await StartDatabaseAsync();
        var mine = await AisleInAsync(Acme, "A1");
        var stock = Stock.Named("spelt");
        stock.Place(mine.Id);

        using (AsRole("admin"))
        using (TenantInFlight.Use(Acme))
        {
            await stock.Save(cancellationToken: Token);
        }

        Assert.Equal(mine.Id, (await FindInAsync(Acme, stock.Id)).Aisle?.Id);
    }

    [Fact]
    public async Task A_cleared_value_reads_none_and_deleting_the_shared_row_takes_its_values()
    {
        await using var database = await StartDatabaseAsync();
        var stock = await SharedStockAsync("oats");
        var mine = await AisleInAsync(Acme, "A1");
        using (TenantInFlight.Use(Acme))
        {
            await Stock.Place(stock.Id, mine.Id, Token);
            await Stock.Unplace(stock.Id, Token);
        }

        var cleared = (await FindInAsync(Acme, stock.Id)).Aisle;
        using (AsRole("admin"))
        {
            await Stock.Delete(stock.Id, cancellationToken: Token);
        }

        Assert.Null(cleared);
        Assert.Equal(0, await database.Context.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM \"StockSharing\"").SingleAsync(Token));
    }

    [Fact]
    public async Task A_save_of_the_tenants_value_alone_tells_the_pages_that_read_it_once_it_committed()
    {
        var saved = new SavedTypes();
        await using var database = await TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString),
            services: s => s.AddSingleton<ISavedTypeWatcher>(saved),
            cancellationToken: Token);
        var stock = await SharedStockAsync("oats");
        var mine = await AisleInAsync(Acme, "A1");
        saved.Clear();

        using (TenantInFlight.Use(Acme))
        {
            await PlaceAsync(stock.Id, mine.Id);
        }

        Assert.Contains(typeof(Stock), saved.Snapshot());
        Assert.Equal(mine.Id, (await FindInAsync(Acme, stock.Id)).Aisle?.Id);
    }

    // Found, changed by its own method and saved: the save that is no entry.
    private static async Task PlaceAsync(Guid stock, AisleId aisle)
    {
        var found = (await Stock.Find(stock, Token))!;
        found.Place(aisle);
        await found.Save(cancellationToken: Token);
    }

    private static IDisposable AsRole(string role) =>
        Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, role)], "test")));

    // A stock an administrator made, shared with both shops.
    private static async Task<Stock> SharedStockAsync(string name)
    {
        var stock = Stock.Named(name);
        using (AsRole("admin"))
        {
            await stock.Save(cancellationToken: Token);
            await stock.ShareWith(GuidShop.Open(Acme, "acme"), Token);
            await stock.ShareWith(GuidShop.Open(Globex, "globex"), Token);
        }

        return stock;
    }

    private static async Task<Aisle> AisleInAsync(Guid shop, string name)
    {
        var aisle = Aisle.Named(name);
        using (TenantInFlight.Use(shop))
        {
            await aisle.Save(cancellationToken: Token);
        }

        return aisle;
    }

    private static async Task<Stock> FindInAsync(Guid shop, Guid id)
    {
        using (TenantInFlight.Use(shop))
        {
            return (await Stock.Find(id, Token))!;
        }
    }

    private sealed class SavedTypes : ISavedTypeWatcher
    {
        private readonly List<Type> _types = [];

        public bool Watches(Type aggregate) => true;

        public void Saved(IReadOnlyCollection<Type> aggregates)
        {
            lock (_types)
            {
                _types.AddRange(aggregates);
            }
        }

        public void Clear()
        {
            lock (_types)
            {
                _types.Clear();
            }
        }

        public List<Type> Snapshot()
        {
            lock (_types)
            {
                return [.. _types];
            }
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
