using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests.Uniques;

/// <summary>
///     A value object saying <c>IUnique&lt;…&gt;</c> is a value object everywhere but the index: a query reads it as its
///     column, the read face holds it, and the column is the one any value object has.
/// </summary>
public sealed class UniqueValueShapeTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_query_compares_a_unique_value_with_another_of_its_type()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();
        var licence = RiderLicence.Create("L-2");

        List<RiderName> found;
        using (TenantInFlight.Use(Acme))
        {
            found = await Rider.Where(r => r.Licence == licence).Select(r => r.Name);
        }

        Assert.Equal([RiderName.Create("Bob")], found);
    }

    [Fact]
    public async Task A_query_orders_by_a_unique_value_and_reads_it()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();

        List<RiderName> names;
        using (TenantInFlight.Use(Acme))
        {
            names = await Rider.OrderBy(r => r.Name).Take(10).Select(r => r.Name);
        }

        Assert.Equal([RiderName.Create("Ada"), RiderName.Create("Bob"), RiderName.Create("Cora")], names);
    }

    [Fact]
    public async Task The_read_face_holds_the_value_object_itself()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();
        await using var read = database.OpenRead();

        List<RiderName> names;
        using (TenantInFlight.Use(Acme))
        {
            names = await read.Set<RiderRead>().OrderBy(r => r.Licence).Select(r => r.Name).ToListAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(typeof(RiderName), typeof(RiderRead).GetProperty(nameof(RiderRead.Name))!.PropertyType);
        Assert.Equal(typeof(RiderLicence), typeof(RiderRead).GetProperty(nameof(RiderRead.Licence))!.PropertyType);
        Assert.Equal([RiderName.Create("Ada"), RiderName.Create("Bob"), RiderName.Create("Cora")], names);
    }

    [Fact]
    public async Task The_index_is_over_the_tenant_then_the_value_and_a_global_one_over_the_value_alone()
    {
        await using var database = await StartDatabaseAsync();

        var rider = DesignTimeModel(database).FindEntityType(typeof(Rider))!;

        var name = IndexEndingWith(rider, nameof(Rider.Name));
        var licence = IndexEndingWith(rider, nameof(Rider.Licence));
        Assert.True(name.IsUnique);
        Assert.Equal([Columns.TenantId, nameof(Rider.Name)], name.Properties.Select(static p => p.Name));
        Assert.Null(name.GetFilter());
        Assert.True(licence.IsUnique);
        Assert.Equal([nameof(Rider.Licence)], licence.Properties.Select(static p => p.Name));
    }

    [Fact]
    public async Task A_childs_index_is_over_its_parents_key_and_a_references_over_its_key()
    {
        await using var database = await StartDatabaseAsync();
        var model = DesignTimeModel(database);

        var gate = IndexEndingWith(model.FindEntityType(typeof(ConcourseGate))!, nameof(ConcourseGate.Number));
        var bill = IndexEndingWith(model.FindEntityType(typeof(Bill))!, nameof(Bill.Number));

        var parentKey = Assert.Single(model.FindEntityType(typeof(ConcourseGate))!.GetForeignKeys(), k => k.PrincipalEntityType.ClrType == typeof(Concourse));
        var billerKey = Assert.Single(model.FindEntityType(typeof(Bill))!.GetForeignKeys(), k => k.PrincipalEntityType.ClrType == typeof(Biller));
        Assert.True(gate.IsUnique);
        Assert.Equal([.. parentKey.Properties.Select(static p => p.Name), nameof(ConcourseGate.Number)], gate.Properties.Select(static p => p.Name));
        Assert.True(bill.IsUnique);
        Assert.Equal(
            new[] { Columns.TenantId }.Concat(billerKey.Properties.Select(static p => p.Name)).Append(nameof(Bill.Number)).Distinct(StringComparer.Ordinal),
            bill.Properties.Select(static p => p.Name));
    }

    [Fact]
    public async Task A_values_condition_becomes_the_indexs_filter_and_a_value_without_one_has_none()
    {
        await using var database = await StartDatabaseAsync();
        var model = DesignTimeModel(database);

        var waiting = IndexEndingWith(model.FindEntityType(typeof(Dispatch))!, nameof(Dispatch.Company));
        var seal = IndexEndingWith(model.FindEntityType(typeof(Bale))!, nameof(Bale.Seal));
        var label = IndexEndingWith(model.FindEntityType(typeof(Bale))!, nameof(Bale.Label));

        Assert.True(waiting.IsUnique);
        Assert.Contains("state", waiting.GetFilter(), StringComparison.OrdinalIgnoreCase);
        Assert.True(seal.IsUnique);
        Assert.Contains("state", seal.GetFilter(), StringComparison.OrdinalIgnoreCase);
        Assert.True(label.IsUnique);
        Assert.Null(label.GetFilter());
    }

    [Fact]
    public async Task A_value_saying_it_is_unique_gets_an_index_on_every_aggregate_holding_it()
    {
        await using var database = await StartDatabaseAsync();
        var model = DesignTimeModel(database);

        var bale = IndexEndingWith(model.FindEntityType(typeof(Bale))!, nameof(Bale.Label));
        var wagon = IndexEndingWith(model.FindEntityType(typeof(Wagon))!, nameof(Wagon.Load));
        var plate = IndexEndingWith(model.FindEntityType(typeof(Wagon))!, nameof(Wagon.Plate));

        Assert.Equal([Columns.TenantId, nameof(Bale.Label)], bale.Properties.Select(static p => p.Name));
        Assert.Equal([Columns.TenantId, nameof(Wagon.Load)], wagon.Properties.Select(static p => p.Name));
        Assert.Equal([nameof(Wagon.Plate)], plate.Properties.Select(static p => p.Name));
        Assert.Null(plate.GetFilter());
    }

    [Fact]
    public async Task The_column_of_a_value_saying_it_is_unique_is_the_column_of_any_value_object()
    {
        await using var database = await StartDatabaseAsync();
        var bale = DesignTimeModel(database).FindEntityType(typeof(Bale))!;

        var label = bale.FindProperty(nameof(Bale.Label))!;

        Assert.Equal(16, label.GetMaxLength());
        Assert.Equal(typeof(string), label.GetValueConverter()!.ProviderClrType);
    }

    [Fact]
    public async Task The_column_of_a_unique_value_is_the_column_of_the_same_value_object_that_is_not_unique()
    {
        await using var database = await StartDatabaseAsync();
        var rider = DesignTimeModel(database).FindEntityType(typeof(Rider))!;

        var name = rider.FindProperty(nameof(Rider.Name))!;
        var nickname = rider.FindProperty(nameof(Rider.Nickname))!;
        var badge = rider.FindProperty(nameof(Rider.Badge))!;

        Assert.Equal(nickname.GetColumnType(), name.GetColumnType());
        Assert.Equal(nickname.GetMaxLength(), name.GetMaxLength());
        Assert.Equal(40, name.GetMaxLength());
        Assert.Equal(nickname.IsNullable, name.IsNullable);
        Assert.Equal(nickname.GetValueConverter()!.ProviderClrType, name.GetValueConverter()!.ProviderClrType);
        Assert.True(badge.IsNullable);
        Assert.Equal(typeof(string), badge.GetValueConverter()!.ProviderClrType);
        Assert.Equal(40, badge.GetMaxLength());
    }

    private static IModel DesignTimeModel(TestDatabase database) => database.Context.GetService<IDesignTimeModel>().Model;

    private static IIndex IndexEndingWith(IEntityType entityType, string property) =>
        Assert.Single(entityType.GetIndexes(), index => index.IsUnique && index.Properties[^1].Name == property);

    private static async Task SeedAsync()
    {
        using (TenantInFlight.Use(Acme))
        {
            await Rider.Named("Cora", licence: "L-3").Save(cancellationToken: TestContext.Current.CancellationToken);
            await Rider.Named("Ada", licence: "L-1").Save(cancellationToken: TestContext.Current.CancellationToken);
            await Rider.Named("Bob", licence: "L-2").Save(cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
