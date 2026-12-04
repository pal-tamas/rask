using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data.Tests.DateRanges;

/// <summary>The months a report covers: a date range with a rule of its own.</summary>
public sealed partial record ReportMonths : DateRange
{
    protected override IEnumerable<Problem> Rules()
    {
        if (From.Day != 1)
        {
            yield return Problem.At(From, "A report starts on the first of a month.");
        }
    }
}

/// <summary>When a car was tanked.</summary>
public sealed partial record TankedAt(DateTime Value) : Moment(Value);

/// <summary>A car whose refund lives in the two columns an older app named RefundFrom and RefundTo.</summary>
public sealed class RefundCar : Aggregate<int>
{
    private RefundCar() { }

    public string Plate { get; private set; } = "";

    public DateRange? Refund { get; private set; }

    public static RefundCar Of(string plate, DateOnly? from, DateOnly? to) =>
        new() { Plate = plate, Refund = DateRange.CreateOptional(from, to, nameof(Refund)) };

    public static void Configure(EntityTypeBuilder<RefundCar> builder) => builder.ToTable("RefundCars");
}

/// <summary>A report whose months live in the columns an older app named StartDate and EndDate.</summary>
public sealed class MonthsReport : Aggregate<int>
{
    private MonthsReport() { }

    public ReportMonths Months { get; private set; }

    public static MonthsReport Of(DateOnly from, DateOnly to) => new() { Months = ReportMonths.Create(from, to, nameof(Months)) };

    public static void Configure(EntityTypeBuilder<MonthsReport> builder)
    {
        builder.ToTable("MonthsReports");
        builder.Columns(r => r.Months, "StartDate", "EndDate");
    }
}

/// <summary>A tanking, its moment in UTC.</summary>
public sealed class Tanking : Aggregate<int>
{
    private Tanking() { }

    public string Code { get; private set; } = "";

    public TankedAt At { get; private set; }

    public static Tanking Of(string code, DateTime utc) => new() { Code = code, At = TankedAt.Create(utc) };

    public static void Configure(EntityTypeBuilder<Tanking> builder) => builder.ToTable("Tankings");
}

/// <summary>The context the range tests open, its columns named as declared, as the older app named them.</summary>
public sealed class DateRangeContext(DbContextOptions<DateRangeContext> options) : RaskDbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.ColumnNames(n => n.AsDeclared);
    }
}

/// <summary>
/// A <c>DateRange</c> on an aggregate: stored in the two columns a table had before the range — <c>RefundFrom</c>/<c>RefundTo</c>
/// by the property's name, <c>StartDate</c>/<c>EndDate</c> by <c>Columns(…, from, to)</c> — read back from a table made the
/// old way, and asked in a query; and the days starting at six, asked of a moment column.
/// </summary>
public sealed class DateRangeColumnsTests : IAsyncLifetime
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly ServiceProvider _app;
    private readonly IDisposable _db;

    public DateRangeColumnsTests()
    {
        var connection = _sqlite.ConnectionString;
        var services = new ServiceCollection();
        services.AddRaskCqrs();
        services.AddRaskData<DateRangeContext>();
        services.AddDbContextFactory<DateRangeContext>((sp, o) => o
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
                ('OCT-001', '2026-10-01', '2026-10-31'), ('NOV-001', '2026-11-01', '2026-11-30'), ('NONE-01', NULL, NULL);
            CREATE TABLE "MonthsReports" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "StartDate" TEXT NOT NULL, "EndDate" TEXT NOT NULL);
            CREATE TABLE "Tankings" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "Code" TEXT NOT NULL, "At" TEXT NOT NULL);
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
        var months = Columns(context, typeof(MonthsReport), nameof(MonthsReport.Months));

        Assert.Equal(["RefundFrom", "RefundTo"], refund);
        Assert.Equal(["EndDate", "StartDate"], months);
    }

    [Fact]
    public async Task Rows_of_the_old_table_load_as_ranges_and_an_empty_pair_as_none()
    {
        var token = TestContext.Current.CancellationToken;
        await using var context = await Factory().CreateDbContextAsync(token);

        var cars = await context.Set<RefundCar>().AsNoTracking().OrderBy(c => c.Plate).ToListAsync(token);

        Assert.Equal(["NONE-01", "NOV-001", "OCT-001"], cars.Select(c => c.Plate));
        Assert.Null(cars[0].Refund);
        Assert.Equal(DateRange.Month(2026, 11), cars[1].Refund);
        Assert.Equal(DateRange.Month(2026, 10), cars[2].Refund);
    }

    [Fact]
    public async Task A_derived_range_round_trips_through_the_columns_Configure_names()
    {
        var token = TestContext.Current.CancellationToken;
        var report = MonthsReport.Of(new DateOnly(2026, 7, 1), new DateOnly(2026, 9, 30));
        await report.Save(cancellationToken: token);
        await using var context = await Factory().CreateDbContextAsync(token);

        var stored = await context.Set<MonthsReport>().AsNoTracking().SingleAsync(r => r.Id == report.Id, token);

        Assert.Equal(report.Months, stored.Months);
        Assert.IsType<ReportMonths>(stored.Months);
    }

    [Fact]
    public async Task The_read_face_asks_Contains_and_Overlaps_as_SQL_the_whole_last_day_included()
    {
        var lastDay = new DateOnly(2026, 10, 31);
        var autumn = DateRange.Create(new DateOnly(2026, 10, 20), new DateOnly(2026, 11, 1));
        var december = DateRange.Month(2026, 12);

        var onTheLastDay = await RefundCar.Where(c => c.Refund!.Contains(lastDay)).Select(c => c.Plate);
        var inAutumn = await RefundCar.Where(c => c.Refund!.Overlaps(autumn)).OrderBy(c => c.Plate).Select(c => c.Plate);
        var inDecember = await RefundCar.Where(c => c.Refund!.Overlaps(december)).Select(c => c.Plate);

        Assert.Equal(["OCT-001"], onTheLastDay);
        Assert.Equal(["NOV-001", "OCT-001"], inAutumn);
        Assert.Empty(inDecember);
    }

    [Fact]
    public async Task A_range_the_query_is_handed_compares_a_day_column_between_its_two_parameters()
    {
        var token = TestContext.Current.CancellationToken;
        await MonthsReport.Of(new DateOnly(2026, 7, 1), new DateOnly(2026, 7, 31)).Save(cancellationToken: token);
        await MonthsReport.Of(new DateOnly(2026, 8, 1), new DateOnly(2026, 8, 31)).Save(cancellationToken: token);
        var july = DateRange.Month(2026, 7);

        var starting = await MonthsReport.Where(r => july.Contains(r.Months.From)).Select(r => r.Months.From);

        Assert.Equal([new DateOnly(2026, 7, 1)], starting);
    }

    [Fact]
    public async Task Days_starting_at_six_hold_six_on_the_dot_once_and_stop_short_of_the_next_six()
    {
        var token = TestContext.Current.CancellationToken;
        var fuelDay = DateRange.Of(new DateOnly(2026, 11, 2)).StartingAt(new TimeOnly(6, 0));
        var minute = TimeSpan.FromMinutes(1);
        await Tanking.Of("before-six", (fuelDay.Start - minute).UtcDateTime).Save(cancellationToken: token);
        await Tanking.Of("at-six", fuelDay.Start.UtcDateTime).Save(cancellationToken: token);
        await Tanking.Of("night", (fuelDay.End - minute).UtcDateTime).Save(cancellationToken: token);
        await Tanking.Of("next-six", fuelDay.End.UtcDateTime).Save(cancellationToken: token);

        var held = await Tanking.Where(t => fuelDay.Contains(t.At)).OrderBy(t => t.Code).Select(t => t.Code);

        Assert.Equal(["at-six", "night"], held);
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

    private IDbContextFactory<DateRangeContext> Factory() => _app.GetRequiredService<IDbContextFactory<DateRangeContext>>();
}
