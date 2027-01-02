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

/// <summary>When a car was stacked.</summary>
public sealed partial record StackedAt(DateTime Value) : Moment(Value);

/// <summary>A car whose rental lives in the two columns an older app named RentalFrom and RentalTo.</summary>
public sealed class RentalCar : Aggregate<int>
{
    private RentalCar() { }

    public string Plate { get; private set; } = "";

    public DateRange? Rental { get; private set; }

    public static RentalCar Of(string plate, DateOnly? from, DateOnly? to) =>
        new() { Plate = plate, Rental = DateRange.CreateOptional(from, to, nameof(Rental)) };

    public static void Configure(EntityTypeBuilder<RentalCar> builder) => builder.ToTable("RentalCars");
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
        var months = builder.ComplexProperty(r => r.Months);
        months.Property(m => m.From).HasColumnName("StartDate");
        months.Property(m => m.To).HasColumnName("EndDate");
    }
}

/// <summary>A stacking, its moment in UTC.</summary>
public sealed class Stacking : Aggregate<int>
{
    private Stacking() { }

    public string Code { get; private set; } = "";

    public StackedAt At { get; private set; }

    public static Stacking Of(string code, DateTime utc) => new() { Code = code, At = StackedAt.Create(utc) };

    public static void Configure(EntityTypeBuilder<Stacking> builder) => builder.ToTable("Stackings");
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
/// A <c>DateRange</c> on an aggregate: stored in the two columns a table had before the range — <c>RentalFrom</c>/<c>RentalTo</c>
/// by the property's name, <c>StartDate</c>/<c>EndDate</c> by EF Core's own <c>HasColumnName</c> — read back from a table made the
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
        services.AddRaskEvents();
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
            CREATE TABLE "RentalCars" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "Version" INTEGER NOT NULL DEFAULT 1, "Plate" TEXT NOT NULL, "RentalFrom" TEXT NULL, "RentalTo" TEXT NULL);
            INSERT INTO "RentalCars" ("Plate", "RentalFrom", "RentalTo") VALUES
                ('OCT-001', '2026-10-01', '2026-10-31'), ('NOV-001', '2026-11-01', '2026-11-30'), ('NONE-01', NULL, NULL);
            CREATE TABLE "MonthsReports" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "Version" INTEGER NOT NULL DEFAULT 1, "StartDate" TEXT NOT NULL, "EndDate" TEXT NOT NULL);
            CREATE TABLE "Stackings" (
                "Id" INTEGER NOT NULL PRIMARY KEY AUTOINCREMENT, "Version" INTEGER NOT NULL DEFAULT 1, "Code" TEXT NOT NULL, "At" TEXT NOT NULL);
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
    public async Task A_range_s_columns_are_its_property_s_name_and_its_ends_unless_Configure_names_them_the_EF_Core_way()
    {
        await using var context = await Factory().CreateDbContextAsync(TestContext.Current.CancellationToken);

        var rental = Columns(context, typeof(RentalCar), nameof(RentalCar.Rental));
        var months = Columns(context, typeof(MonthsReport), nameof(MonthsReport.Months));

        Assert.Equal(["RentalFrom", "RentalTo"], rental);
        Assert.Equal(["EndDate", "StartDate"], months);
    }

    [Fact]
    public async Task Rows_of_the_old_table_load_as_ranges_and_an_empty_pair_as_none()
    {
        var token = TestContext.Current.CancellationToken;
        await using var context = await Factory().CreateDbContextAsync(token);

        var cars = await context.Set<RentalCar>().AsNoTracking().OrderBy(c => c.Plate).ToListAsync(token);

        Assert.Equal(["NONE-01", "NOV-001", "OCT-001"], cars.Select(c => c.Plate));
        Assert.Null(cars[0].Rental);
        Assert.Equal(DateRange.Month(2026, 11), cars[1].Rental);
        Assert.Equal(DateRange.Month(2026, 10), cars[2].Rental);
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

        var onTheLastDay = await RentalCar.Where(c => c.Rental!.Contains(lastDay)).Select(c => c.Plate);
        var inAutumn = await RentalCar.Where(c => c.Rental!.Overlaps(autumn)).OrderBy(c => c.Plate).Select(c => c.Plate);
        var inDecember = await RentalCar.Where(c => c.Rental!.Overlaps(december)).Select(c => c.Plate);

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
        var workDay = DateRange.Of(new DateOnly(2026, 11, 2)).StartingAt(new TimeOnly(6, 0));
        var minute = TimeSpan.FromMinutes(1);
        await Stacking.Of("before-six", (workDay.Start - minute).UtcDateTime).Save(cancellationToken: token);
        await Stacking.Of("at-six", workDay.Start.UtcDateTime).Save(cancellationToken: token);
        await Stacking.Of("night", (workDay.End - minute).UtcDateTime).Save(cancellationToken: token);
        await Stacking.Of("next-six", workDay.End.UtcDateTime).Save(cancellationToken: token);

        var held = await Stacking.Where(t => workDay.Contains(t.At)).OrderBy(t => t.Code).Select(t => t.Code);

        Assert.Equal(["at-six", "night"], held);
    }

    private static string[] Columns(DbContext context, Type entity, string property) =>
        [.. context.Model.FindEntityType(entity)!.FindComplexProperty(property)!.ComplexType.GetProperties()
            .Select(p => p.GetColumnName()).Order(StringComparer.Ordinal)];

    private IDbContextFactory<DateRangeContext> Factory() => _app.GetRequiredService<IDbContextFactory<DateRangeContext>>();
}
