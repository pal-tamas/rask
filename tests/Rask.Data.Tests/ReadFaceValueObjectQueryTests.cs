using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
/// The read face holds the value objects the aggregate holds, and a query over it reads them where the aggregate would:
/// compared whole, ordered, by what one holds, by a moment's day, by a member of one of several values — in the database.
/// </summary>
public sealed class ReadFaceValueObjectQueryTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_row_holds_each_value_object_as_its_own_type()
    {
        await using var database = await StartWithRigsAsync();

        var row = await Rig.First(r => r.Driver == RigDriver.Create("Ada"), TestContext.Current.CancellationToken);

        Assert.Equal(RigPlate.Create("ABC-123"), row.Plate);
        Assert.Equal(RigLitres.Create(10.5m), row.Yard);
        Assert.Equal(RigAxles.Create(3), row.Axles);
        Assert.Null(row.Chip);
        Assert.Equal(RigPacked.Create(new DateTime(2024, 1, 1)), row.Packed);
    }

    [Fact]
    public async Task A_one_value_value_object_is_compared_whole_in_the_database()
    {
        await using var database = await StartWithRigsAsync();
        var plate = RigPlate.Create("ABC-124");
        var least = RigLitres.Create(15);
        var token = TestContext.Current.CancellationToken;

        var byPlate = await Rig.Where(r => r.Plate == plate).Select(r => r.Driver);
        var large = await Rig.Count(r => r.Yard >= least, token);

        Assert.Equal([RigDriver.Create("Bea")], byPlate);
        Assert.Equal(2, large);
    }

    [Fact]
    public async Task A_one_value_value_object_orders_the_rows_in_the_database()
    {
        await using var database = await StartWithRigsAsync();

        var byMoment = await Rig.OrderBy(r => r.Packed).Select(r => r.Driver.Value);
        var byYard = await Rig.OrderByDescending(r => r.Yard).Skip(1).Take(1).Select(r => r.Driver.Value);

        Assert.Equal(["Ada", "Cid", "Bea"], byMoment);
        Assert.Equal(["Bea"], byYard);
    }

    [Fact]
    public async Task What_a_value_object_holds_is_read_from_its_column()
    {
        await using var database = await StartWithRigsAsync();
        var token = TestContext.Current.CancellationToken;

        var named = await Rig.Count(r => r.Driver.Value.StartsWith("B"), token);
        var holding = await Rig.Count(r => r.Plate.Value.Contains("12"), token);
        var large = await Rig.Where(r => r.Yard.Value > 15).OrderBy(r => r.Driver).Select(r => r.Driver.Value);

        Assert.Equal(1, named);
        Assert.Equal(3, holding);
        Assert.Equal(["Bea", "Cid"], large);
    }

    [Fact]
    public async Task A_text_is_searched_by_itself_in_the_database_and_in_memory()
    {
        await using var database = await StartWithRigsAsync();
        var token = TestContext.Current.CancellationToken;

        var named = await Rig.Count(r => r.Driver.StartsWith("B"), token);
        var holding = await Rig.Where(r => r.Plate.Contains("12")).OrderBy(r => r.Driver).Select(r => r.Driver.Value);
        var ending = await Rig.Where(r => r.Plate.EndsWith("124")).Select(r => r.Driver.Value);
        var inMemory = RigDriver.Create("Ada").StartsWith("Ad") && !RigDriver.Create("Ada").Contains("x");

        Assert.Equal(1, named);
        Assert.Equal(["Ada", "Bea", "Cid"], holding);
        Assert.Equal(["Bea"], ending);
        Assert.True(inMemory);
    }

    [Fact]
    public async Task A_value_object_of_several_values_is_kept_whole_and_read_by_its_members()
    {
        await using var database = await StartDatabaseAsync();
        var token = TestContext.Current.CancellationToken;
        await Haul.Of("Ada", 10, 20).Save(cancellationToken: token);
        await Haul.Of("Bea", 5, 50).Save(cancellationToken: token);

        var long_ = await Haul.Where(h => h.Km.End - h.Km.Start > 20).Select(h => h.Driver.Value);
        var first = await Haul.OrderBy(h => h.Km.Start).First(token);

        Assert.Equal(["Bea"], long_);
        Assert.Equal(RigKm.Create(5, 50), first.Km);
        Assert.Equal(RigDriver.Create("Bea"), first.Driver);
    }

    [Fact]
    public async Task A_picker_shows_the_text_a_value_object_holds()
    {
        await using var database = await StartWithRigsAsync();
        var token = TestContext.Current.CancellationToken;

        var page = await Rig.ChoicePage(r => r.Driver, "b", 0, 10, cancellationToken: token);
        var all = await Rig.Where(r => r.Yard.Value > 0).Choices(r => r.Id, r => r.Driver, r => r.Chip).Page("", 0, 10, cancellationToken: token);

        Assert.Equal(["Bea"], page.Rows.Select(r => r.Text));
        Assert.Equal(["Ada", "Bea", "Cid"], all.Rows.Select(r => r.Text));
        Assert.All(all.Rows, r => Assert.Null(r.Detail));
    }

    [Fact]
    public async Task The_read_face_reads_the_columns_the_write_model_maps_and_no_other()
    {
        await using var database = await StartDatabaseAsync();
        await using var read = database.OpenRead();

        var differences = ReadFaces.ReadFaceColumns.Differences(database.Context, read);
        var flatbed = ReadFaces.ReadFaceColumns.Of(read, typeof(ReadFaces.HouseboatRead));

        Assert.Empty(differences);
        Assert.Contains("plate", flatbed);
        Assert.Contains("price_amount", flatbed);
        Assert.Contains("deposit_currency", flatbed);
        Assert.Contains("settings", flatbed);
    }

    // Not async: a TestDatabase binds the flow that starts it, and a binding made inside an async helper ends when the
    // helper returns — so the database is started here, in the test's flow, and only the seeding awaits.
    private Task<TestDatabase> StartWithRigsAsync() => WithRigs(StartDatabaseAsync());

    private static async Task<TestDatabase> WithRigs(Task<TestDatabase> starting)
    {
        var database = await starting;
        var token = TestContext.Current.CancellationToken;
        await Rig.Of("Ada", "ABC-123", 10.5m, 3, packed: new DateTime(2024, 1, 1)).Save(cancellationToken: token);
        await Rig.Of("Bea", "ABC-124", 20, 3, packed: new DateTime(2024, 3, 1)).Save(cancellationToken: token);
        await Rig.Of("Cid", "ABC-125", 30, 3, packed: new DateTime(2024, 2, 1)).Save(cancellationToken: token);
        return database;
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
