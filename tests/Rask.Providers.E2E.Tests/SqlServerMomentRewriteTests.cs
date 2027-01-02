using System.Data;
using System.Diagnostics;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Rask.Providers.E2E.Tests;

/// <summary>A context with no tables: what hands out Rask's SQL Server migration SQL for a table made by hand.</summary>
public sealed class MomentRewriteDbContext(DbContextOptions<MomentRewriteDbContext> options) : DbContext(options);

/// <summary>
///     The moments' rewrite from the wall clock to UTC on a real SQL Server: the day-by-day <c>UPDATE</c> Rask writes
///     leaves every row as the per-row <c>AT TIME ZONE</c> form it replaced does — both clock changes of every year,
///     each minute of the hour shown twice and the hour skipped, Feb 29, NULLs, zones that move by half an hour or at
///     midnight — and its time against that form, on a million rows, is written to the test's output.
/// </summary>
[Collection(SqlServerCollection.Name)]
public sealed class SqlServerMomentRewriteTests : IAsyncLifetime
{
    private const string Database = "rask_e2e_moment_rewrite";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        if (SqlServer.Available)
        {
            await SqlServer.RecreateDatabaseAsync(Database);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (SqlServer.Available)
        {
            await SqlServer.DropDatabaseAsync(Database);
        }
    }

    [Theory]
    [InlineData("Europe/Budapest")]
    [InlineData("America/New_York")]
    [InlineData("Australia/Lord_Howe")]
    [InlineData("America/Santiago")]
    [InlineData("Pacific/Chatham")]
    public async Task The_day_by_day_rewrite_leaves_every_row_as_the_per_row_rewrite_does(string id)
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(id);
        await using var connection = await Open();
        await Fill(connection, Walls(zone).ToList());

        await Run(connection, PerRow("old", zone));
        await Run(connection, DayByDay("new", zone));

        var differing = await Differing(connection);
        Assert.True(differing.Count == 0, $"{id}: {differing.Count} rows differ, e.g. " + string.Join("; ", differing.Take(10)));
    }

    [Fact]
    public async Task A_million_rows_are_rewritten_alike_and_the_time_each_form_takes_is_written_down()
    {
        Assert.SkipUnless(SqlServer.Available, SqlServer.SkipReason);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
        await using var connection = await Open();
        await Run(connection, """
                              CREATE TABLE [moments] ([id] int IDENTITY PRIMARY KEY, [old] datetime2 NULL, [new] datetime2 NULL);
                              WITH [n] AS (SELECT TOP (1000000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) - 1 AS [i]
                                           FROM sys.all_objects AS [a] CROSS JOIN sys.all_objects AS [b] CROSS JOIN sys.all_objects AS [c])
                              INSERT INTO [moments] ([old], [new])
                              SELECT [v], [v] FROM [n] CROSS APPLY (SELECT CASE WHEN [i] % 997 = 0 THEN NULL
                                  ELSE DATEADD(millisecond, [i] % 1000, DATEADD(second, CAST([i] * 251 AS int), CAST('2019-01-01' AS datetime2))) END AS [v]) AS [w];
                              """);

        var old = await Timed(connection, PerRow("old", zone));
        var fast = await Timed(connection, DayByDay("new", zone));

        var differing = await Differing(connection);
        var measured = $"moments' rewrite of 1,000,000 rows (2019–2026, Europe/Budapest): per-row AT TIME ZONE {old.TotalSeconds:F1} s, "
                       + $"day by day {fast.TotalSeconds:F1} s ({old / fast:F0}x)";
        TestContext.Current.TestOutputHelper?.WriteLine(measured);
        // The test's output shows only for a failing test in the gate's log; the process's own reaches it always.
        await Console.Error.WriteLineAsync(measured.AsMemory(), Ct);
        Assert.True(differing.Count == 0, $"{differing.Count} rows differ, e.g. " + string.Join("; ", differing.Take(10)));
    }

    // Every day of the years at its first and last instant and once between; every minute of each day the clocks change
    // (or change at its midnight), and its last tick; each hour of Feb 29; and NULLs.
    private static IEnumerable<DateTime?> Walls(TimeZoneInfo zone)
    {
        var years = Enumerable.Range(1979, 3).Concat(Enumerable.Range(2018, 11));
        foreach (var year in years)
        {
            for (var day = new DateTime(year, 1, 1); day.Year == year; day = day.AddDays(1))
            {
                yield return day;
                yield return day.AddHours(13).AddMinutes(7).AddTicks(1_234_567);
                yield return day.AddDays(1).AddTicks(-1);
                if (Changes(zone, day))
                {
                    for (var minute = 0; minute < 24 * 60; minute++)
                    {
                        yield return day.AddMinutes(minute);
                        yield return day.AddMinutes(minute).AddSeconds(59).AddTicks(9_999_999);
                    }
                }

                if (day is { Month: 2, Day: 29 })
                {
                    for (var hour = 0; hour < 24; hour++)
                    {
                        yield return day.AddHours(hour).AddMinutes(30);
                    }
                }
            }
        }

        for (var i = 0; i < 100; i++)
        {
            yield return null;
        }
    }

    // Whether the zone's offset an hour after the day differs from an hour before it: the clocks change that day, or at
    // one of its midnights.
    private static bool Changes(TimeZoneInfo zone, DateTime day) =>
        zone.GetUtcOffset(day.AddHours(-1)) != zone.GetUtcOffset(day.AddHours(25));

    private static async Task Fill(SqlConnection connection, List<DateTime?> walls)
    {
        await Run(connection, "CREATE TABLE [moments] ([id] int IDENTITY PRIMARY KEY, [old] datetime2 NULL, [new] datetime2 NULL);");
        using var rows = new DataTable();
        rows.Columns.Add("old", typeof(DateTime));
        rows.Columns.Add("new", typeof(DateTime));
        foreach (var wall in walls)
        {
            object value = wall is { } w ? w : DBNull.Value;
            rows.Rows.Add(value, value);
        }

        using var copy = new SqlBulkCopy(connection) { DestinationTableName = "[moments]", BulkCopyTimeout = 600 };
        copy.ColumnMappings.Add("old", "old");
        copy.ColumnMappings.Add("new", "new");
        await copy.WriteToServerAsync(rows, Ct);
    }

    // The form Rask wrote before: AT TIME ZONE on every row.
    private static string PerRow(string column, TimeZoneInfo zone)
    {
        var windows = TimeZoneInfo.TryConvertIanaIdToWindowsId(zone.Id, out var name) ? name : zone.Id;
        return $"UPDATE [moments] SET [{column}] = CAST(([{column}] AT TIME ZONE N'{windows}') AT TIME ZONE 'UTC' AS datetime2) WHERE [{column}] IS NOT NULL;";
    }

    // The form Rask writes now: the migration step, through its SQL Server migration SQL generator.
    private static string DayByDay(string column, TimeZoneInfo zone)
    {
        using var db = new MomentRewriteDbContext(
            new DbContextOptionsBuilder<MomentRewriteDbContext>().UseRaskSqlServerAt(SqlServer.Database(Database)).Options);
        var step = MomentsInUtc.Rewriting("moments", null, column, zone);
        return string.Concat(db.GetService<IMigrationsSqlGenerator>().Generate([step], db.Model).Select(static c => c.CommandText));
    }

    private static async Task<List<string>> Differing(SqlConnection connection)
    {
        await using var command = new SqlCommand(
            "SELECT TOP (50) [id], [old], [new] FROM [moments] WHERE NOT ([old] = [new] OR ([old] IS NULL AND [new] IS NULL)) ORDER BY [id];",
            connection)
        { CommandTimeout = 600 };
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var differing = new List<string>();
        while (await reader.ReadAsync(Ct))
        {
            differing.Add($"#{reader.GetInt32(0)}: {reader.GetValue(1)} vs {reader.GetValue(2)}");
        }

        return differing;
    }

    private static async Task<SqlConnection> Open()
    {
        var connection = new SqlConnection(SqlServer.Database(Database));
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static async Task<TimeSpan> Timed(SqlConnection connection, string sql)
    {
        var clock = Stopwatch.StartNew();
        await Run(connection, sql);
        return clock.Elapsed;
    }

    private static async Task Run(SqlConnection connection, string sql)
    {
        // A million rows through AT TIME ZONE outlasts any default timeout.
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 1800 };
        await command.ExecuteNonQueryAsync(Ct);
    }
}
