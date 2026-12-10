using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data.Tests.Uniques;

/// <summary>
///     A <c>Unique&lt;T, …&gt;</c> is the value it wraps everywhere but the index: it converts to and from the value, a query
///     reads it as the value's column, the read face and JSON hold the value, and the column is the one a plain value has.
/// </summary>
public sealed class UniqueValueShapeTests : IDisposable
{
    private static readonly Guid Acme = new("0f9d5a3c-7c1e-4d52-9a54-2b6f1f0c8e11");

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public void A_unique_value_converts_to_and_from_the_value_it_wraps()
    {
        var name = RiderName.Create("Ada");
        string? noLicence = null;

        Unique<RiderName, GuidShop> held = name;
        RiderName back = held;
        Unique<string>? none = noLicence;

        Assert.Equal(name, back);
        Assert.Equal(name, held.Value);
        Assert.Equal("Ada", held.ToString());
        Assert.Null(none);
    }

    [Fact]
    public void A_unique_value_compares_equal_to_the_value_it_wraps_from_either_side()
    {
        var licence = new Unique<string>("L-1");

        var same = licence == "L-1";
        var mirrored = "L-1" == licence;

        Assert.True(same);
        Assert.True(mirrored);
        Assert.False(licence != "L-1");
        Assert.True(licence != "L-2");
    }

    [Fact]
    public void Json_writes_the_wrapped_value_and_reads_it_back()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Unique<RiderName, GuidShop> name = RiderName.Create("Ada");
        var label = BaleLabel.Create("L-1");

        var nameJson = JsonSerializer.Serialize(name, options);
        var labelJson = JsonSerializer.Serialize(label, options);
        var licenceJson = JsonSerializer.Serialize(new Unique<string>("L-1"), options);

        Assert.Equal(JsonSerializer.Serialize(RiderName.Create("Ada"), options), nameJson);
        Assert.Equal(JsonSerializer.Serialize(BaleCode.Create("L-1"), options), labelJson);
        Assert.Equal("\"L-1\"", licenceJson);
        Assert.Equal(name, JsonSerializer.Deserialize<Unique<RiderName, GuidShop>>(nameJson, options));
        Assert.Equal(label, JsonSerializer.Deserialize<BaleLabel>(labelJson, options));
    }

    [Fact]
    public async Task A_query_compares_a_unique_value_with_its_plain_value()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();

        List<Unique<RiderName, GuidShop>> found;
        using (TenantInFlight.Use(Acme))
        {
            found = await Rider.Where(r => r.Licence == "L-2").Select(r => r.Name);
        }

        Assert.Equal(["Bob"], found.Select(static n => n.Value.Value));
    }

    [Fact]
    public async Task A_query_searches_a_unique_text_as_the_text_column()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();

        List<Unique<RiderName, GuidShop>> containing;
        List<Unique<RiderName, GuidShop>> starting;
        List<Unique<RiderName, GuidShop>> ending;
        using (TenantInFlight.Use(Acme))
        {
            containing = await Rider.Where(r => r.Name.Contains("da")).Select(r => r.Name);
            starting = await Rider.Where(r => r.Name.StartsWith("Bo")).Select(r => r.Name);
            ending = await Rider.Where(r => r.Name.EndsWith("ra")).Select(r => r.Name);
        }

        Assert.Equal(["Ada"], containing.Select(static n => n.Value.Value));
        Assert.Equal(["Bob"], starting.Select(static n => n.Value.Value));
        Assert.Equal(["Cora"], ending.Select(static n => n.Value.Value));
    }

    [Fact]
    public async Task A_query_orders_by_a_unique_value_and_reads_it_as_the_value()
    {
        await using var database = await StartDatabaseAsync();
        await SeedAsync();

        List<RiderName> names;
        using (TenantInFlight.Use(Acme))
        {
            names = await Rider.OrderBy(r => r.Name).Take(10).Select(r => (RiderName)r.Name);
        }

        Assert.Equal([RiderName.Create("Ada"), RiderName.Create("Bob"), RiderName.Create("Cora")], names);
    }

    [Fact]
    public async Task The_read_face_holds_the_wrapped_value_itself()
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
        Assert.Equal(typeof(string), typeof(RiderRead).GetProperty(nameof(RiderRead.Licence))!.PropertyType);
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
    public async Task The_column_of_a_unique_value_is_the_column_of_the_value_it_wraps()
    {
        await using var database = await StartDatabaseAsync();
        var rider = DesignTimeModel(database).FindEntityType(typeof(Rider))!;

        var name = rider.FindProperty(nameof(Rider.Name))!;
        var nickname = rider.FindProperty(nameof(Rider.Nickname))!;
        var badge = rider.FindProperty(nameof(Rider.Badge))!;
        var note = rider.FindProperty(nameof(Rider.Note))!;

        Assert.Equal(nickname.GetColumnType(), name.GetColumnType());
        Assert.Equal(nickname.GetMaxLength(), name.GetMaxLength());
        Assert.Equal(40, name.GetMaxLength());
        Assert.Equal(nickname.IsNullable, name.IsNullable);
        Assert.Equal(nickname.GetValueConverter()!.ProviderClrType, name.GetValueConverter()!.ProviderClrType);
        Assert.Equal(note.GetColumnType(), badge.GetColumnType());
        Assert.Equal(note.IsNullable, badge.IsNullable);
        Assert.Equal(typeof(string), badge.GetValueConverter()!.ProviderClrType);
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
