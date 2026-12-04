using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests.Ranges;

/// <summary>The day a car's refund starts or ends on.</summary>
public sealed partial record RefundOn(DateOnly Value) : Day(Value);

/// <summary>The days a car is refunded for.</summary>
public sealed partial record RefundWindow : DayRange<RefundOn>;

/// <summary>An instant a report's period starts or ends at.</summary>
public sealed partial record PeriodAt(DateTime Value) : Moment(Value);

/// <summary>The stretch of time a report covers.</summary>
public sealed partial record ReportPeriod : MomentRange<PeriodAt>;

/// <summary>A car whose refund lives in the two columns an older app named RefundFrom and RefundTo.</summary>
public sealed class RefundCar : Aggregate<int>
{
    private RefundCar() { }

    public string Plate { get; private set; } = "";

    public RefundWindow? Refund { get; private set; }

    public static RefundCar Of(string plate, DateOnly? from, DateOnly? to) =>
        new() { Plate = plate, Refund = RefundWindow.CreateOptional(from, to, nameof(Refund)) };

    public static void Configure(EntityTypeBuilder<RefundCar> builder) => builder.ToTable("RefundCars");
}

/// <summary>A report whose period lives in the columns an older app named StartDate and EndDate.</summary>
public sealed class PeriodReport : Aggregate<int>
{
    private PeriodReport() { }

    public ReportPeriod? Period { get; private set; }

    public static PeriodReport Of(DateTime from, DateTime? to) => new() { Period = ReportPeriod.Create(from, to, nameof(Period)) };

    public static void Configure(EntityTypeBuilder<PeriodReport> builder)
    {
        builder.ToTable("PeriodReports");
        builder.Columns(r => r.Period, "StartDate", "EndDate");
    }
}

/// <summary>The context the range tests open, its columns named as declared, as the older app named them.</summary>
public sealed class RangeContext(DbContextOptions<RangeContext> options) : RaskDbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.ColumnNames(n => n.AsDeclared);
    }
}

/// <summary>
/// A <c>DayRange</c> and a <c>MomentRange</c> on an aggregate: stored in the two columns a table had before the range —
/// <c>RefundFrom</c>/<c>RefundTo</c> by the property's name, <c>StartDate</c>/<c>EndDate</c> by <c>Columns(…, from, to)</c> —
/// read back from a table made the old way, and asked in a query through the read face.
/// </summary>
public sealed class RangeColumnsTests : IAsyncLifetime
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly ServiceProvider _app;
    private readonly IDisposable _db;

    public RangeColumnsTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskCqrs();
        services.AddRaskData<RangeContext>();
        services.AddDbContextFactory<RangeContext>((sp, o) => o
            .UseSqlite(connection)
            .AddInterceptors(sp.GetServices<ISaveChangesInterceptor>()));
        services.AddDbContextFactory<RaskReadDbContext>(o => o.UseSqlite(connection));

        _app = services.BuildServiceProvider(validateScopes: true);
        _db = Db.Use(_app);
    }

    public async ValueTask InitializeAsync()
    {
        await using var context = await Factory().CreateDbContextAsync(TestContext.Current.CancellationToken);
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE "RefundCars" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "Plate" TEXT NOT NULL, "RefundFrom" TEXT NULL, "RefundTo" TEXT NULL);
            INSERT INTO "RefundCars" ("Plate", "RefundFrom", "RefundTo") VALUES
                ('OCT-001', '2026-10-01', '2026-10-31'), ('OPEN-01', '2026-11-01', NULL), ('NONE-01', NULL, NULL);
            CREATE TABLE "PeriodReports" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "StartDate" TEXT NOT NULL, "EndDate" TEXT NULL);
            """,
            TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        _db.Dispose();
        await _app.DisposeAsync();
        _sqlite.Dispose();
    }

    [Fact]
    public async Task A_range_s_columns_are_its_property_s_name_and_its_ends_unless_Configure_names_them()
    {
        await using var context = await Factory().CreateDbContextAsync(TestContext.Current.CancellationToken);

        var refund = Columns(context, typeof(RefundCar), nameof(RefundCar.Refund));
        var period = Columns(context, typeof(PeriodReport), nameof(PeriodReport.Period));

        Assert.Equal(["RefundFrom", "RefundTo"], refund);
        Assert.Equal(["EndDate", "StartDate"], period);
    }

    [Fact]
    public async Task Rows_of_the_old_table_load_as_ranges_and_an_empty_pair_as_none()
    {
        var token = TestContext.Current.CancellationToken;
        await using var context = await Factory().CreateDbContextAsync(token);

        var cars = await context.Set<RefundCar>().AsNoTracking().OrderBy(c => c.Plate).ToListAsync(token);

        Assert.Equal(["NONE-01", "OCT-001", "OPEN-01"], cars.Select(c => c.Plate));
        Assert.Null(cars[0].Refund);
        Assert.Equal(RefundWindow.Create(new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31)), cars[1].Refund);
        Assert.Null(cars[2].Refund!.To);
    }

    [Fact]
    public async Task A_range_round_trips_through_the_columns_Configure_names()
    {
        var token = TestContext.Current.CancellationToken;
        var report = PeriodReport.Of(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));
        await report.Save(cancellationToken: token);
        await using var context = await Factory().CreateDbContextAsync(token);

        var stored = await context.Set<PeriodReport>().AsNoTracking().SingleAsync(r => r.Id == report.Id, token);

        Assert.Equal(report.Period, stored.Period);
    }

    [Fact]
    public async Task The_read_face_asks_Contains_and_Overlaps_as_SQL_the_whole_last_day_and_an_open_end_included()
    {
        var lastDay = new DateOnly(2026, 10, 31);
        var later = RefundOn.Create(new DateOnly(2030, 1, 1));
        var november = RefundWindow.Create(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));

        var onTheLastDay = await RefundCar.Where(c => c.Refund!.Contains(lastDay)).Select(c => c.Plate);
        var openLater = await RefundCar.Where(c => c.Refund!.Contains(later)).Select(c => c.Plate);
        var inNovember = await RefundCar.Where(c => c.Refund!.Overlaps(november)).Select(c => c.Plate);

        Assert.Equal(["OCT-001"], onTheLastDay);
        Assert.Equal(["OPEN-01"], openLater);
        Assert.Equal(["OPEN-01"], inNovember);
    }

    [Fact]
    public async Task A_moment_range_in_a_query_stops_short_of_its_end()
    {
        var token = TestContext.Current.CancellationToken;
        await PeriodReport.Of(new DateTime(2026, 7, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc)).Save(cancellationToken: token);
        await PeriodReport.Of(new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc), null).Save(cancellationToken: token);
        await using var context = await Factory().CreateDbContextAsync(token);
        var midnight = PeriodAt.Create(new DateTime(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc));

        var holding = await context.Set<PeriodReport>().Where(r => r.Period!.Contains(midnight)).Select(r => r.Period!.From).ToListAsync(token);

        Assert.Equal([midnight], holding);
    }

    [Fact]
    public void Columns_for_a_from_and_a_to_refuse_a_property_that_holds_no_range()
    {
        var builder = new ModelBuilder().Entity<RefundCar>();

#pragma warning disable RASK165 // the run-time refusal is what is tested, on a builder outside Configure on purpose
        var refused = Record.Exception(() => builder.Columns(c => c.Plate, "A", "B"));
#pragma warning restore RASK165

        Assert.IsType<InvalidOperationException>(refused);
    }

    private static string[] Columns(DbContext context, Type entity, string property) =>
        [.. context.Model.FindEntityType(entity)!.FindComplexProperty(property)!.ComplexType.GetProperties()
            .Select(p => p.GetColumnName()).Order(StringComparer.Ordinal)];

    private IDbContextFactory<RangeContext> Factory() => _app.GetRequiredService<IDbContextFactory<RangeContext>>();
}
