using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Data;
using Rask.Values;

namespace Rask.SQLite.EntityFrameworkCore.Tests;

/// <summary>A duty as an app that keeps its moments as the wall clock maps it: one more moment, and a stamp.</summary>
public sealed class FiledDuty
{
    public int Id { get; set; }

    public string Code { get; set; } = "";

    public DutyStart? Start { get; set; }

    public DutyStart? Filed { get; set; }

    public Timestamp? Stamped { get; set; }
}

/// <summary>The duties of <see cref="DutyContext" />, in an app that keeps moments as the wall clock (<see cref="StoredTimes.Local" />).</summary>
public sealed class LocalDutyContext(DbContextOptions<LocalDutyContext> options) : DbContext(options)
{
    public DbSet<Duty> Duties => Set<Duty>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        ValueObjectColumn.Map<DutyStart, DateTime>(modelBuilder.Entity<Duty>().Property(s => s.Start), v => v.Utc.UtcDateTime);
}

/// <summary>
///     A table that mixes the two: <c>Start</c> on the wall clock, <c>Filed</c> always written as UTC
///     (<c>b.StoredInUtc</c>), <c>Stamped</c> a timestamp — and <c>Start</c> defaulting to the database's clock.
/// </summary>
public sealed class FiledDutyContext(DbContextOptions<FiledDutyContext> options) : DbContext(options)
{
    public DbSet<FiledDuty> Duties => Set<FiledDuty>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var duty = modelBuilder.Entity<FiledDuty>();
        ValueObjectColumn.Map<DutyStart, DateTime>(duty.Property(s => s.Start), v => v.Utc.UtcDateTime);
        ValueObjectColumn.Map<DutyStart, DateTime>(duty.Property(s => s.Filed), v => v.Utc.UtcDateTime);
        ValueObjectColumn.MapTimestamp(duty.Property(s => s.Stamped));
        duty.Property(s => s.Filed).StoredInUtc();
        ConventionRegistry.DeclareClockDefault(typeof(FiledDuty), nameof(FiledDuty.Start), utcDateTime: true);
    }
}

/// <summary>The duties in an app that keeps moments as UTC, its <c>Start</c> marked as written in UTC already.</summary>
public sealed class UtcAlreadyDutyContext(DbContextOptions<UtcAlreadyDutyContext> options) : DbContext(options)
{
    public DbSet<Duty> Duties => Set<Duty>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var duty = modelBuilder.Entity<Duty>();
        ValueObjectColumn.Map<DutyStart, DateTime>(duty.Property(s => s.Start), v => v.Utc.UtcDateTime);
        duty.Property(s => s.Start).StoredInUtc();
    }
}

// An app that keeps its moments as the wall clock (StoredTimes.Local): the columns hold Budapest's wall clock, the code
// the UTC instant, queries compare the two alike, and no migration rewrites a row.
public sealed class SqliteMomentLocalTests : IAsyncLifetime
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private readonly InMemorySqlite _database = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Duties();
        await context.Database.EnsureCreatedAsync(Cancellation);
        context.Duties.AddRange(
            Starting("first-0230", Utc(2026, 10, 25, 0, 30)),
            Starting("late-evening", Utc(2026, 10, 24, 22, 30)),
            Starting("summer-noon", Utc(2026, 7, 8, 10, 0)));
        await context.SaveChangesAsync(Cancellation);
    }

    public async ValueTask DisposeAsync()
    {
        await _database.DisposeAsync();
    }

    [Fact]
    public async Task A_moment_is_stored_as_the_wall_clock_and_read_back_as_its_instant()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Duties();

        var stored = await Stored<Duty>(context, "Start", "summer-noon");
        var read = await context.Duties.Where(s => s.Code == "summer-noon").Select(s => s.Start).SingleAsync(Cancellation);

        Assert.Equal("2026-07-08 12:00:00", stored);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 10, 0, 0, TimeSpan.Zero), read.Utc);
    }

    [Fact]
    public async Task The_second_occurrence_of_the_repeated_hour_reads_back_as_the_first()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var writing = Duties();
        writing.Duties.Add(Starting("second-0230", Utc(2026, 10, 25, 1, 30)));
        await writing.SaveChangesAsync(Cancellation);
        await using var context = Duties();

        var stored = await Stored<Duty>(context, "Start", "second-0230");
        var read = await context.Duties.Where(s => s.Code == "second-0230").Select(s => s.Start).SingleAsync(Cancellation);

        Assert.Equal("2026-10-25 02:30:00", stored);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), read.Utc);
    }

    [Fact]
    public async Task A_query_s_moment_is_compared_with_the_column_as_the_wall_clock_too()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Duties();
        var noon = At(Utc(2026, 7, 8, 10, 0));

        var at = await context.Duties.Where(s => s.Start == noon).Select(s => s.Code).ToListAsync(Cancellation);
        var latest = await context.Duties.MaxAsync(s => s.Start, Cancellation);
        var sql = context.Duties.Where(s => s.Start == noon).ToQueryString();

        Assert.Equal(["summer-noon"], at);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), latest.Utc);
        Assert.Contains("'2026-07-08 12:00:00'", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_groups_by_the_wall_clock_s_own_day()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Duties();

        var days = await context.Duties.GroupBy(s => s.Start.Day).Select(g => new { Day = g.Key, Count = g.Count() })
            .OrderBy(g => g.Day).ToListAsync(Cancellation);
        var sql = context.Duties.Where(s => s.Start.Day == new DateOnly(2026, 10, 25)).ToQueryString();

        Assert.Equal([(new DateOnly(2026, 7, 8), 1), (new DateOnly(2026, 10, 25), 2)], days.Select(d => (d.Day, d.Count)));
        Assert.Contains("date(\"d\".\"Start\")", sql, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_instant_read_in_a_query_compares_orders_and_projects_as_under_UTC()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Duties();
        var since = new DateTimeOffset(2026, 10, 24, 23, 0, 0, TimeSpan.Zero); // 01:00 in Budapest

        var after = await context.Duties.Where(s => s.Start.Utc > since).Select(s => s.Code).ToListAsync(Cancellation);
        var ordered = await context.Duties.OrderByDescending(s => s.Start.Utc).Select(s => s.Code).ToListAsync(Cancellation);
        var earliest = await context.Duties.MinAsync(s => s.Start.Utc, Cancellation);
        var latest = await context.Duties.MaxAsync(s => s.Start.Utc, Cancellation);
        var projected = await context.Duties.Where(s => s.Code == "first-0230").Select(s => s.Start.Utc.UtcDateTime).SingleAsync(Cancellation);
        var sql = context.Duties.Where(s => s.Start.Utc > since).ToQueryString();

        Assert.Equal(["first-0230"], after);
        Assert.Equal(["first-0230", "late-evening", "summer-noon"], ordered);
        Assert.Equal(new DateTimeOffset(2026, 7, 8, 10, 0, 0, TimeSpan.Zero), earliest);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), latest);
        Assert.Equal(Utc(2026, 10, 25, 0, 30), projected);
        Assert.Equal(DateTimeKind.Utc, projected.Kind);
        Assert.Contains("'2026-10-25 01:00:00'", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_wall_clock_column_turned_into_a_moment_owes_no_rewrite()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var wall = new WallDutyContext(new DbContextOptionsBuilder<WallDutyContext>().UseRaskSqliteAt(_database.ConnectionString).Options);
        using var today = Duties();
        var differ = today.GetService<IMigrationsModelDiffer>();
        var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var operations = differ.GetDifferences(before, after);

        Assert.DoesNotContain(operations, static o => MomentsInUtc.Of(o) is not null);
        Assert.False(differ.HasDifferences(before, after), string.Join(", ", operations.Select(static o => o.GetType().Name)));
    }

    [Fact]
    public async Task A_column_marked_StoredInUtc_and_a_timestamp_keep_the_instant_beside_a_wall_clock_one()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Filed();
        await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(Cancellation); // beside the duties
        context.Duties.Add(new FiledDuty
        {
            Code = "mixed",
            Start = At(Utc(2026, 7, 8, 10, 0)),
            Filed = At(Utc(2026, 7, 8, 10, 0)),
            Stamped = Timestamp.At(new DateTimeOffset(2026, 7, 8, 10, 0, 0, TimeSpan.Zero)),
        });
        await context.SaveChangesAsync(Cancellation);

        var start = await Stored<FiledDuty>(context, "Start", "mixed");
        var filed = await Stored<FiledDuty>(context, "Filed", "mixed");
        var stamped = await Stored<FiledDuty>(context, "Stamped", "mixed");
        var read = await context.Duties.SingleAsync(Cancellation);

        Assert.Equal(("2026-07-08 12:00:00", "2026-07-08 10:00:00", "2026-07-08 10:00:00"), (start, filed, stamped));
        Assert.Equal(read.Start!.Utc, read.Filed!.Utc);
        Assert.Equal(read.Start.Utc, read.Stamped!.Utc);
    }

    [Fact]
    public async Task A_default_of_the_database_s_clock_is_written_on_the_wall_clock_of_the_app_s_zone()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        await using var context = Filed();
        await context.GetService<IRelationalDatabaseCreator>().CreateTablesAsync(Cancellation); // beside the duties
        var before = Clock.Now;

        var entity = context.Model.FindEntityType(typeof(FiledDuty))!;
        var code = entity.FindProperty(nameof(FiledDuty.Code))!.GetColumnName();
#pragma warning disable EF1002 // the names are the model's
        await context.Database.ExecuteSqlRawAsync($"INSERT INTO \"{entity.GetTableName()}\" (\"{code}\") VALUES ('defaulted')", Cancellation);
#pragma warning restore EF1002
        var read = await context.Duties.SingleAsync(s => s.Code == "defaulted", Cancellation);
        var sql = entity.FindProperty(nameof(FiledDuty.Start))!.GetDefaultValueSql();

        Assert.Equal("rask_moment_wall(strftime('%Y-%m-%d %H:%M:%f', 'now'), 'Europe/Budapest')", sql);
        Assert.InRange(read.Start!.Utc, before.AddSeconds(-5), Clock.Now.AddSeconds(5));
    }

    [Fact]
    public void A_column_marked_StoredInUtc_owes_no_rewrite_in_an_app_that_keeps_UTC()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var wall = new WallDutyContext(new DbContextOptionsBuilder<WallDutyContext>().UseRaskSqliteAt(_database.ConnectionString).Options);
        using var today = new UtcAlreadyDutyContext(Options<UtcAlreadyDutyContext>());
        var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var operations = today.GetService<IMigrationsModelDiffer>().GetDifferences(before, after);

        Assert.Empty(operations.OfType<SqlOperation>());
    }

#pragma warning disable RASK127 // no value-object generator runs here, so there is no Create: the record is made as a loaded row is
    private static Duty Starting(string code, DateTime utc) => new() { Code = code, Start = At(utc) };

    private static DutyStart At(DateTime utc) => new(utc);
#pragma warning restore RASK127

    private static DateTime Utc(int year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    // What the column holds, as SQLite keeps it: the table's and the columns' names as the model gives them.
    private static async Task<string> Stored<TEntity>(DbContext context, string property, string code)
    {
        var entity = context.Model.FindEntityType(typeof(TEntity))!;
        var column = entity.FindProperty(property)!.GetColumnName();
        var codes = entity.FindProperty("Code")!.GetColumnName();
#pragma warning disable EF1002 // the names are the model's, the code the test's own constant
        return await context.Database
            .SqlQueryRaw<string>($"SELECT \"{column}\" AS \"Value\" FROM \"{entity.GetTableName()}\" WHERE \"{codes}\" = '{code}'")
#pragma warning restore EF1002
            .SingleAsync(Cancellation);
    }

    private DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext
    {
        var options = new DbContextOptionsBuilder<TContext>().UseRaskSqliteAt(_database.ConnectionString);
        ValueObjectQueryOptionsExtension.Add(options);
        return options.Options;
    }

    // EF Core keeps one model per context type, built as it is first asked for: built here, while the app keeps the wall clock.
    private TContext Local<TContext>(Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        using var local = AmbientClock.UseStoredTimes(StoredTimes.Local);
        var context = create(Options<TContext>());
        _ = context.Model;
        _ = context.GetService<IDesignTimeModel>().Model;
        return context;
    }

    private LocalDutyContext Duties() => Local<LocalDutyContext>(static o => new LocalDutyContext(o));

    private FiledDutyContext Filed() => Local<FiledDutyContext>(static o => new FiledDutyContext(o));
}
