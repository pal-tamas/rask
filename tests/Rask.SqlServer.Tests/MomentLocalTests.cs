using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Rask.Data;

namespace Rask.SqlServer.Tests;

/// <summary>A refuelling and when it was filed: one moment on the wall clock, one always written as UTC.</summary>
public sealed class FiledRefuelling
{
    public int Id { get; set; }

    public RefuelledAt At { get; set; } = null!;

    public RefuelledAt? FiledAt { get; set; }
}

/// <summary>The refuellings of an app that keeps moments as the wall clock (<see cref="StoredTimes.Local" />).</summary>
public sealed class LocalRefuellingContext(DbContextOptions<LocalRefuellingContext> options) : RaskDbContext(options)
{
    public DbSet<Refuelling> Refuellings => Set<Refuelling>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ValueObjectColumn.Map<RefuelledAt, DateTime>(modelBuilder.Entity<Refuelling>().Property(r => r.At), v => v.Utc.UtcDateTime);
    }
}

/// <summary>The same app's filed refuellings: <c>at</c> defaulting to the database's clock, <c>filed_at</c> marked StoredInUtc.</summary>
public sealed class FiledRefuellingContext(DbContextOptions<FiledRefuellingContext> options) : RaskDbContext(options)
{
    public DbSet<FiledRefuelling> Refuellings => Set<FiledRefuelling>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var refuelling = modelBuilder.Entity<FiledRefuelling>();
        ValueObjectColumn.Map<RefuelledAt, DateTime>(refuelling.Property(r => r.At), v => v.Utc.UtcDateTime);
        ValueObjectColumn.Map<RefuelledAt, DateTime>(refuelling.Property(r => r.FiledAt), v => v.Utc.UtcDateTime);
        refuelling.Property(r => r.FiledAt).StoredInUtc();
        ConventionRegistry.DeclareClockDefault(typeof(FiledRefuelling), nameof(FiledRefuelling.At), utcDateTime: true);
    }
}

/// <summary>
///     On SQL Server an app that keeps moments as the wall clock has its <c>datetime2</c> hold Budapest's clock: written and
///     read through the zone, its day the column's own date, its default the database's clock on that wall, and no
///     migration rewriting a row.
/// </summary>
public sealed class MomentLocalTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly IServiceProvider Services = new ConfigurationServices(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void A_moment_is_written_as_the_wall_clock_and_the_repeated_hour_reads_back_as_its_first_occurrence()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local<LocalRefuellingContext>(static o => new LocalRefuellingContext(o));
        var converter = context.Model.FindEntityType(typeof(Refuelling))!.FindProperty(nameof(Refuelling.At))!.GetValueConverter()!;
#pragma warning disable RASK127 // no value-object generator runs here, so there is no Create: the record is made as a loaded row is
        var summer = new RefuelledAt(new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc));
        var second = new RefuelledAt(new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc));
#pragma warning restore RASK127

        var stored = converter.ConvertToProvider(summer);
        var repeated = converter.ConvertToProvider(second);
        var back = (RefuelledAt)converter.ConvertFromProvider(repeated)!;

        Assert.Equal(new DateTime(2026, 7, 8, 12, 0, 0), stored);
        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), repeated);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), back.Utc);
    }

    [Fact]
    public void A_wall_clock_column_turned_into_a_moment_owes_no_rewrite()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var wall = new WallRefuellingContext(On<WallRefuellingContext>());
        using var today = Local<LocalRefuellingContext>(static o => new LocalRefuellingContext(o));
        var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var differ = today.GetService<IMigrationsModelDiffer>();

        var operations = differ.GetDifferences(before, after);

        Assert.Empty(operations.OfType<SqlOperation>());
        Assert.False(differ.HasDifferences(before, after), string.Join(", ", operations.Select(static o => o.GetType().Name)));
    }

    [Fact]
    public void A_moment_s_day_is_the_column_s_own_date()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local<LocalRefuellingContext>(static o => new LocalRefuellingContext(o));

        var sql = context.Refuellings.Where(r => r.At.Day == new DateOnly(2026, 10, 25)).ToQueryString();

        Assert.Contains("CAST([r].[at] AS date)", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("AT TIME ZONE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_instant_read_in_a_query_sends_the_compared_instant_as_its_wall_time_and_compares_the_column()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local<LocalRefuellingContext>(static o => new LocalRefuellingContext(o));
        var since = new DateTimeOffset(2026, 10, 24, 23, 0, 0, TimeSpan.Zero);

        var sql = context.Refuellings.Where(r => r.At.Utc > since).OrderBy(r => r.At.Utc).ToQueryString();

        Assert.Contains("'2026-10-25T01:00:00.0000000'", sql, StringComparison.Ordinal);
        Assert.Contains("WHERE [r].[at] > @since", sql, StringComparison.Ordinal);
        Assert.Contains("ORDER BY [r].[at]", sql, StringComparison.Ordinal);
        Assert.DoesNotContain("AT TIME ZONE", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void A_default_of_the_database_s_clock_is_its_wall_clock_in_the_app_s_zone()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local<FiledRefuellingContext>(static o => new FiledRefuellingContext(o));
        var refuelling = context.Model.FindEntityType(typeof(FiledRefuelling))!;

        var sql = refuelling.FindProperty(nameof(FiledRefuelling.At))!.GetDefaultValueSql();

        Assert.Equal("CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Central Europe Standard Time' AS datetime2)", sql);
    }

    [Fact]
    public void A_column_marked_StoredInUtc_keeps_the_instant_and_reads_its_day_from_it()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = Local<FiledRefuellingContext>(static o => new FiledRefuellingContext(o));
        var converter = context.Model.FindEntityType(typeof(FiledRefuelling))!.FindProperty(nameof(FiledRefuelling.FiledAt))!.GetValueConverter()!;
#pragma warning disable RASK127 // no value-object generator runs here, so there is no Create: the record is made as a loaded row is
        var summer = new RefuelledAt(new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc));
#pragma warning restore RASK127

        var stored = converter.ConvertToProvider(summer);
        var sql = context.Refuellings.Where(r => r.FiledAt!.Day == new DateOnly(2026, 7, 8)).ToQueryString();

        Assert.Equal(new DateTime(2026, 7, 8, 10, 0, 0, DateTimeKind.Utc), stored);
        Assert.Contains("AT TIME ZONE N'Central Europe Standard Time'", sql, StringComparison.Ordinal);
    }

    // EF Core keeps one model per context type, built as it is first asked for: built here, while the app keeps the wall clock.
    private static TContext Local<TContext>(Func<DbContextOptions<TContext>, TContext> create)
        where TContext : DbContext
    {
        using var local = AmbientClock.UseStoredTimes(StoredTimes.Local);
        var context = create(On<TContext>());
        _ = context.Model;
        _ = context.GetService<IDesignTimeModel>().Model;
        return context;
    }

    private static DbContextOptions<TContext> On<TContext>()
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseRaskSqlServer(Services).Options;

    // Just the configuration: that is all UseRaskSqlServer asks the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }
}
