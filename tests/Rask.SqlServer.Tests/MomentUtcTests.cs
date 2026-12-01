using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Configuration;
using Rask.Data;
using Rask.Values;

namespace Rask.SqlServer.Tests;

/// <summary>A refuelling's moment, as an app declares one.</summary>
public sealed partial record RefuelledAt(DateTime Value) : Moment(Value);

public sealed class Refuelling
{
    public int Id { get; set; }

    public RefuelledAt At { get; set; } = null!;
}

/// <summary>A Rask context holding a moment: stored as UTC on SQL Server too.</summary>
public sealed class RefuellingContext(DbContextOptions<RefuellingContext> options) : RaskDbContext(options)
{
    public DbSet<Refuelling> Refuellings => Set<Refuelling>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        ValueObjectColumn.Map<RefuelledAt, DateTime>(modelBuilder.Entity<Refuelling>().Property(r => r.At), v => v.Utc.UtcDateTime);
    }
}

/// <summary>The same table before Rask stored moments as UTC: the wall clock in a datetime2.</summary>
public sealed class WallRefuelling
{
    public int Id { get; set; }

    public DateTime At { get; set; }
}

public sealed class WallRefuellingContext(DbContextOptions<WallRefuellingContext> options) : DbContext(options)
{
    // The names Rask gives the table today, so the migration is the moments' rewrite and nothing else.
    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.Entity<WallRefuelling>(b =>
        {
            b.ToTable("refuellings");
            b.Property(x => x.Id).HasColumnName("id");
            b.Property(x => x.At).HasColumnName("at");
            b.HasKey(x => x.Id).HasName("pk_refuellings");
        });
}

/// <summary>The same table as EF Core named it before Rask's names: <c>Refuellings</c>, <c>Id</c>, <c>At</c>.</summary>
public sealed class LegacyWallRefuellingContext(DbContextOptions<LegacyWallRefuellingContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<WallRefuelling>().ToTable("Refuellings");
}

/// <summary>What a refuelling's note says, kept whole in one JSON column.</summary>
public sealed class RefuellingNote
{
    public RefuelledAt At { get; set; } = null!;

    public string Text { get; set; } = "";
}

public sealed class NotedRefuelling
{
    public int Id { get; set; }

    public RefuellingNote Note { get; set; } = new();
}

/// <summary>A moment inside a JSON document, as <c>b.Json(r =&gt; r.Note)</c> keeps one.</summary>
public sealed class NotedRefuellingContext(DbContextOptions<NotedRefuellingContext> options) : RaskDbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<NotedRefuelling>().ComplexProperty(r => r.Note, note =>
        {
            note.ToJson();
            ValueObjectColumn.Map<RefuelledAt, DateTime>(note.Property(n => n.At), v => v.Utc.UtcDateTime);
        });
    }
}

/// <summary>
///     On SQL Server a moment is kept as UTC in its <c>datetime2</c>: its day is read in the app's zone with
///     <c>AT TIME ZONE</c>, and a column that kept the wall clock is rewritten by its migration as it applies.
/// </summary>
public sealed class MomentUtcTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly TimeZoneInfo NewYork = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

    private static readonly IServiceProvider Services = new ConfigurationServices(new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:ConnectionStrings:App"] = "Server=unused;Database=unused" }).Build());

    [Fact]
    public void A_moment_s_day_is_read_on_the_app_s_wall_calendar()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = new RefuellingContext(On<RefuellingContext>());

        var sql = context.Refuellings.Where(r => r.At.Day == new DateOnly(2026, 10, 25)).ToQueryString();

        Assert.Contains(
            "CAST(([r].[at] AT TIME ZONE N'UTC') AT TIME ZONE N'Central Europe Standard Time' AS date)", sql, StringComparison.Ordinal);
    }

    [Fact]
    public void The_same_query_run_again_under_another_zone_reads_that_zone_s_day()
    {
        using var context = new RefuellingContext(On<RefuellingContext>());
        var day = new DateOnly(2026, 10, 25);

        var inBudapest = InZone(Budapest, () => context.Refuellings.Where(r => r.At.Day == day).ToQueryString());
        var inNewYork = InZone(NewYork, () => context.Refuellings.Where(r => r.At.Day == day).ToQueryString());

        Assert.Contains("AT TIME ZONE N'Central Europe Standard Time'", inBudapest, StringComparison.Ordinal);
        Assert.Contains("AT TIME ZONE N'Eastern Standard Time'", inNewYork, StringComparison.Ordinal);
    }

    [Fact]
    public void A_column_that_kept_the_wall_clock_is_rewritten_to_utc_by_its_migration_in_the_app_s_zone()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var wall = new WallRefuellingContext(On<WallRefuellingContext>());
        using var today = new RefuellingContext(On<RefuellingContext>());
        var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var operations = today.GetService<IMigrationsModelDiffer>().GetDifferences(before, after);
        var commands = today.GetService<IMigrationsSqlGenerator>().Generate(operations, today.Model);

        Assert.Single(operations.OfType<SqlOperation>());
        Assert.Contains(commands, static c => c.CommandText.Contains("UPDATE [moment] SET [at] = CASE", StringComparison.Ordinal));
        Assert.Contains(commands, static c => c.CommandText.Contains("FROM [refuellings] AS [moment]", StringComparison.Ordinal));
        Assert.Contains(commands, static c => c.CommandText.Contains("AT TIME ZONE N'Central Europe Standard Time'", StringComparison.Ordinal));
    }

    [Fact]
    public void The_rewrite_asks_the_zone_once_a_day_and_each_day_the_clocks_change_row_by_row()
    {
        var rewrite = MomentsInUtc.Rewriting("fuelings", "dbo", "at", Budapest);
        using var today = new RefuellingContext(On<RefuellingContext>());

        var sql = string.Concat(today.GetService<IMigrationsSqlGenerator>().Generate([rewrite], today.Model).Select(static c => c.CommandText));

        Assert.Equal(
            """
            DROP TABLE IF EXISTS #rask_moment_days;
            SELECT [day], CASE WHEN DATEDIFF(minute, CAST((CAST([day] AS datetime2) AT TIME ZONE N'Central Europe Standard Time') AT TIME ZONE 'UTC' AS datetime2), CAST([day] AS datetime2)) = DATEDIFF(minute, CAST((DATETIME2FROMPARTS(YEAR([day]), MONTH([day]), DAY([day]), 23, 59, 59, 9999999, 7) AT TIME ZONE N'Central Europe Standard Time') AT TIME ZONE 'UTC' AS datetime2), DATETIME2FROMPARTS(YEAR([day]), MONTH([day]), DAY([day]), 23, 59, 59, 9999999, 7)) THEN DATEDIFF(minute, CAST((CAST([day] AS datetime2) AT TIME ZONE N'Central Europe Standard Time') AT TIME ZONE 'UTC' AS datetime2), CAST([day] AS datetime2)) END AS [offset]
            INTO #rask_moment_days
            FROM (SELECT DISTINCT CAST([at] AS date) AS [day] FROM [dbo].[fuelings] WHERE [at] IS NOT NULL) AS [days];
            CREATE UNIQUE CLUSTERED INDEX [ix_rask_moment_days] ON #rask_moment_days ([day]);
            UPDATE [moment] SET [at] = CASE
                WHEN [d].[offset] IS NULL THEN CAST(([moment].[at] AT TIME ZONE N'Central Europe Standard Time') AT TIME ZONE 'UTC' AS datetime2)
                ELSE DATEADD(minute, -[d].[offset], [moment].[at]) END
            FROM [dbo].[fuelings] AS [moment]
            INNER JOIN #rask_moment_days AS [d] ON [d].[day] = CAST([moment].[at] AS date);
            DROP TABLE #rask_moment_days;
            """.ReplaceLineEndings(),
            sql.Trim().ReplaceLineEndings());
    }

    [Fact]
    public void One_migration_that_renames_to_rasks_names_rewrites_the_moments_under_the_new_names_after_the_renames()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var wall = new LegacyWallRefuellingContext(On<LegacyWallRefuellingContext>());
        using var today = new RefuellingContext(On<RefuellingContext>());
        var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var operations = today.GetService<IMigrationsModelDiffer>().GetDifferences(before, after);
        var commands = today.GetService<IMigrationsSqlGenerator>().Generate(operations, today.GetService<IDesignTimeModel>().Model)
            .Select(static c => c.CommandText).ToList();

        var update = commands.FindIndex(static c => c.Contains("FROM [refuellings] AS [moment]", StringComparison.Ordinal));
        Assert.True(update >= 0, string.Join('\n', commands));
        Assert.True(update > commands.FindLastIndex(static c => c.Contains("sp_rename", StringComparison.Ordinal)));
        Assert.Contains(commands, static c => c.Contains("sp_rename", StringComparison.Ordinal) && c.Contains("refuellings", StringComparison.Ordinal));
    }

    [Fact]
    public void A_migration_added_in_Budapest_rewrites_in_Budapest_when_a_UTC_process_scripts_it()
    {
        IReadOnlyList<MigrationOperation> operations;
        using (AmbientClock.UseZone(Budapest))
        {
            using var wall = new WallRefuellingContext(On<WallRefuellingContext>());
            using var adding = new RefuellingContext(On<RefuellingContext>());
            operations = adding.GetService<IMigrationsModelDiffer>().GetDifferences(
                wall.GetService<IDesignTimeModel>().Model.GetRelationalModel(), adding.GetService<IDesignTimeModel>().Model.GetRelationalModel());
        }

        using var utc = AmbientClock.UseZone(TimeZoneInfo.Utc);
        using var today = new RefuellingContext(On<RefuellingContext>());
        var commands = today.GetService<IMigrationsSqlGenerator>().Generate(operations, today.Model);

        Assert.Contains(Budapest.Id, operations.OfType<SqlOperation>().Single().Sql, StringComparison.Ordinal);
        Assert.Contains(commands, static c => c.CommandText.Contains("FROM [refuellings] AS [moment]", StringComparison.Ordinal)
                                       && c.CommandText.Contains("AT TIME ZONE N'Central Europe Standard Time'", StringComparison.Ordinal));
    }

    [Fact]
    public void A_migration_added_in_another_zone_than_the_app_names_is_refused()
    {
        var rewrite = MomentsInUtc.Rewriting("refuellings", null, "at", Budapest);
        var previous = AmbientClock.ConfiguredZone;
        AmbientClock.ConfiguredZone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");

        try
        {
            using var today = new RefuellingContext(On<RefuellingContext>());

            var refused = Assert.Throws<InvalidOperationException>(() => today.GetService<IMigrationsSqlGenerator>().Generate([rewrite], today.Model));

            Assert.Contains("was added in the zone 'Europe/Budapest'", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            AmbientClock.ConfiguredZone = previous;
        }
    }

    [Fact]
    public void A_migration_added_under_TZ_UTC_for_an_app_named_Budapest_fixes_Budapest_in()
    {
        var previous = AmbientClock.ConfiguredZone;
        AmbientClock.ConfiguredZone = Budapest; // what AddRask(timeZone: "Europe/Budapest") does, in the app or its design-time factory
        using var machine = AmbientClock.Use(new MachineOnUtc());

        try
        {
            using var wall = new WallRefuellingContext(On<WallRefuellingContext>());
            using var adding = new RefuellingContext(On<RefuellingContext>());

            var operations = adding.GetService<IMigrationsModelDiffer>().GetDifferences(
                wall.GetService<IDesignTimeModel>().Model.GetRelationalModel(), adding.GetService<IDesignTimeModel>().Model.GetRelationalModel());

            Assert.EndsWith("[refuellings].[at].[Europe/Budapest]", operations.OfType<SqlOperation>().Single().Sql, StringComparison.Ordinal);
        }
        finally
        {
            AmbientClock.ConfiguredZone = previous;
        }
    }

    [Fact]
    public void A_migration_added_for_an_app_that_names_no_zone_is_refused_rather_than_fixed_in_the_machine_s()
    {
        var previous = AmbientClock.ConfiguredZone;
        AmbientClock.ConfiguredZone = null;
        using var machine = AmbientClock.Use(new MachineOnUtc());

        try
        {
            using var wall = new WallRefuellingContext(On<WallRefuellingContext>());
            using var adding = new RefuellingContext(On<RefuellingContext>());
            var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
            var after = adding.GetService<IDesignTimeModel>().Model.GetRelationalModel();
            var differ = adding.GetService<IMigrationsModelDiffer>();

            var refused = Assert.Throws<InvalidOperationException>(() => differ.GetDifferences(before, after));

            Assert.True(differ.HasDifferences(before, after));
            Assert.Contains("the app names no time zone", refused.Message, StringComparison.Ordinal);
            Assert.Contains("AddRask(timeZone: \"Europe/Budapest\")", refused.Message, StringComparison.Ordinal);
            Assert.Contains("c.TimeZone = \"Europe/Budapest\"", refused.Message, StringComparison.Ordinal);
        }
        finally
        {
            AmbientClock.ConfiguredZone = previous;
        }
    }

    [Fact]
    public void In_an_app_whose_zone_is_utc_nothing_is_rewritten()
    {
        using var zone = AmbientClock.UseZone(TimeZoneInfo.Utc);
        using var wall = new WallRefuellingContext(On<WallRefuellingContext>());
        using var today = new RefuellingContext(On<RefuellingContext>());
        var before = wall.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var after = today.GetService<IDesignTimeModel>().Model.GetRelationalModel();

        var operations = today.GetService<IMigrationsModelDiffer>().GetDifferences(before, after);
        var commands = today.GetService<IMigrationsSqlGenerator>().Generate(operations, today.Model);

        Assert.DoesNotContain(commands, c => c.CommandText.Contains("UPDATE", StringComparison.Ordinal));
    }

    [Fact]
    public void A_moment_inside_a_json_document_is_kept_as_its_instant_with_its_z_and_owes_no_migration()
    {
        using var zone = AmbientClock.UseZone(Budapest);
        using var context = new NotedRefuellingContext(On<NotedRefuellingContext>());
        var at = context.Model.FindEntityType(typeof(NotedRefuelling))!.FindComplexProperty(nameof(NotedRefuelling.Note))!
            .ComplexType.FindProperty(nameof(RefuellingNote.At))!;
        var converter = at.GetValueConverter()!;
#pragma warning disable RASK127 // no value-object generator runs here, so there is no Create: the record is made as a loaded row is
        var second = new RefuelledAt(new DateTime(2026, 10, 25, 1, 30, 0, DateTimeKind.Utc));
#pragma warning restore RASK127

        var stored = converter.ConvertToProvider(second);
        var back = (RefuelledAt)converter.ConvertFromProvider(stored)!;
        var old = (RefuelledAt)converter.ConvertFromProvider("2026-10-25T02:30:00")!;

        Assert.Equal("2026-10-25T01:30:00Z", stored);
        Assert.Equal(second.Utc, back.Utc);
        Assert.Equal(new DateTimeOffset(2026, 10, 25, 0, 30, 0, TimeSpan.Zero), old.Utc);
        Assert.Null(at.FindAnnotation("Rask:MomentInUtc"));
    }

    private static string InZone(TimeZoneInfo zone, Func<string> query)
    {
        using var ambient = AmbientClock.UseZone(zone);
        return query();
    }

    private static DbContextOptions<TContext> On<TContext>()
        where TContext : DbContext =>
        new DbContextOptionsBuilder<TContext>().UseRaskSqlServer(Services).Options;

    // Just the configuration: that is all UseRaskSqlServer asks the provider for.
    private sealed class ConfigurationServices(IConfiguration configuration) : IServiceProvider
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IConfiguration) ? configuration : null;
    }

    /// <summary>A machine whose own zone is UTC — a server, a container, <c>TZ=UTC dotnet ef</c>.</summary>
    private sealed class MachineOnUtc : TimeProvider
    {
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
