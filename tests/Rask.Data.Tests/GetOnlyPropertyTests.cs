using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Data.Tests.Shapes;
using Rask.Data.Tests.Shapes.GetOnly;
using Rask.Data.Tests.Shapes.Referenced;
using Referenced = Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests;

/// <summary>
///     A <c>{ get; }</c> auto-property of an aggregate is a column like <c>{ get; private set; }</c>: mapped through the
///     compiler's backing field, loaded, saved, change-tracked and written by a generated form — the same schema either way.
/// </summary>
public sealed class GetOnlyPropertyTests : IDisposable
{
    private const string Sqlite = "Data Source=:memory:";

    // The shape ForUpdateSqlServerReadTests builds its context with: one EF Core service provider for both.
    private const string OfflineSqlServer = "Server=localhost;Database=rask;User Id=sa;Password=x;TrustServerCertificate=true";

    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public void Each_get_only_auto_property_is_mapped_through_its_backing_field_and_a_computed_one_is_not()
    {
        using var context = GetOnlyOn(o => o.UseSqlite(Sqlite));

        var meter = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(Meter))!;

        Assert.All(
            ["Serial", "Range", "Limit", "Scale", "Kind", "Fallback", "Label", "Note", "Spare"],
            name => Assert.Equal("<" + name + ">k__BackingField", meter.FindProperty(name)?.FieldInfo?.Name));
        Assert.Equal(["High", "Low"], meter.FindComplexProperty("Bounds")!.ComplexType.GetProperties().Select(static p => p.Name).Order(StringComparer.Ordinal));
        Assert.Null(meter.FindProperty(nameof(Meter.Display)));
    }

    [Fact]
    public void On_sqlite_get_only_and_private_set_properties_create_the_same_schema_and_no_migration()
    {
        using var getOnly = GetOnlyOn(o => o.UseSqlite(Sqlite));
        using var settable = SettableOn(o => o.UseSqlite(Sqlite));

        var (forward, back) = ValueObjectMappingDiff.Between(getOnly, settable);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(getOnly.Database.GenerateCreateScript(), settable.Database.GenerateCreateScript());
    }

    [Fact]
    public void On_sql_server_offline_get_only_and_private_set_properties_need_no_migration()
    {
        using var getOnly = GetOnlyOn(o => o.UseSqlServer(OfflineSqlServer));
        using var settable = SettableOn(o => o.UseSqlServer(OfflineSqlServer));

        var (forward, back) = ValueObjectMappingDiff.Between(getOnly, settable);

        Assert.Empty(forward);
        Assert.Empty(back);
        Assert.Equal(getOnly.Database.GenerateCreateScript(), settable.Database.GenerateCreateScript());
    }

    [Fact]
    public async Task A_get_only_aggregate_is_created_from_its_form_and_loaded_whole()
    {
        await using var database = await StartDatabaseAsync();
        var quarry = Referenced.Quarry.Named("North");
        database.Context.Add(quarry);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var spare = MeterId.Create();

        var meter = await Meter.Create(Boiler(quarry.Id, spare), cancellationToken: TestContext.Current.CancellationToken);
        var stored = (await database.Load<Meter>(meter.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(
            ("G-1", 40, (int?)80, 0.5m, MeterKind.Digital, (MeterKind?)MeterKind.Analog, "boiler", "spare", (MeterId?)spare, (0, 40), (Guid?)quarry.Id),
            (stored.Serial, stored.Range, stored.Limit, stored.Scale, stored.Kind, stored.Fallback, stored.Label.Value, stored.Note?.Value, stored.Spare,
                (stored.Bounds.Low, stored.Bounds.High), stored.Site?.Id));
    }

    [Fact]
    public async Task A_value_written_into_the_backing_field_is_saved_and_only_its_column_is_written()
    {
        // Another writer changes the range between this write's load and its save: writing only the serial the field write
        // changed keeps their range, which writing the whole loaded row back would undo.
        await using var database = await StartDatabaseAsync();
        var meter = await Meter.Create(Boiler(site: null, spare: null), cancellationToken: TestContext.Current.CancellationToken);

        await GeneratedModelWrites.Update<Meter>(meter.Id, version: null, loaded =>
        {
            database.Context.Set<Meter>().Where(g => g.Id == meter.Id).ExecuteUpdate(s => s.SetProperty(g => g.Range, 99));
            SerialOf(loaded) = "G-2";
        }, cancellationToken: TestContext.Current.CancellationToken);
        var stored = (await database.Load<Meter>(meter.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(("G-2", 99), (stored.Serial, stored.Range));
    }

    [Fact]
    public async Task The_generated_form_edits_a_get_only_property_through_its_backing_field()
    {
        await using var database = await StartDatabaseAsync();
        var meter = await Meter.Create(Boiler(site: null, spare: null), cancellationToken: TestContext.Current.CancellationToken);

        var model = (await Meter.Model(meter.Id, cancellationToken: TestContext.Current.CancellationToken))!;
        model.Serial = "G-9";
        model.Kind = MeterKind.Analog;
        await Meter.Update(meter.Id, model, cancellationToken: TestContext.Current.CancellationToken);
        var stored = (await database.Load<Meter>(meter.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(("G-9", MeterKind.Analog, 40, "boiler"), (stored.Serial, stored.Kind, stored.Range, stored.Label.Value));
    }

    private static MeterModel Boiler(Guid? site, MeterId? spare) => new()
    {
        Serial = "G-1",
        Range = 40,
        Limit = 80,
        Scale = 0.5m,
        Kind = MeterKind.Digital,
        Fallback = MeterKind.Analog,
        Label = "boiler",
        Note = "spare",
        Spare = spare,
        Bounds = new() { Low = 0, High = 40 },
        Site = site,
    };

    // What generated code does: the compiler's readonly backing field, reached and written through an UnsafeAccessor.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "<Serial>k__BackingField")]
    private static extern ref string SerialOf(Meter meter);

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));

    private static GetOnlyMeterContext GetOnlyOn(
        Func<DbContextOptionsBuilder<GetOnlyMeterContext>, DbContextOptionsBuilder<GetOnlyMeterContext>> provider) =>
        new(provider(OptionsLayout.LikeAddDbContext<GetOnlyMeterContext>()).Options);

    private static SettableMeterContext SettableOn(
        Func<DbContextOptionsBuilder<SettableMeterContext>, DbContextOptionsBuilder<SettableMeterContext>> provider) =>
        new(provider(OptionsLayout.LikeAddDbContext<SettableMeterContext>()).Options);
}
