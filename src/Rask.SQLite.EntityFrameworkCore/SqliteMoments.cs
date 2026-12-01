using SQLitePCL;
using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Data;

namespace Rask.SQLite;

/// <summary>
///     What SQLite, which knows no time zone, is given to keep moments as UTC: the rewrite of a column kept as the app's
///     wall clock (<see cref="MomentsInUtc" />), and the functions it calls — <see cref="ToUtc" />, <see cref="WallDay" />
///     and <see cref="ModelSql.SqliteWallClock" /> — registered on every connection a <c>UseRaskSqlite</c> context opens.
/// </summary>
/// <remarks>
///     A moment is stored as EF Core writes a <see cref="DateTime" />: <c>yyyy-MM-dd HH:mm:ss.FFFFFFF</c>, now in UTC,
///     which orders as the time does. The functions read <see cref="Clock.Zone" /> as they run, so a test's zone is
///     followed, and convert by the rule a <c>Moment</c> follows (<see cref="WallClockInUtc" />).
/// </remarks>
internal static class SqliteMoments
{
    /// <summary>The function that reads a wall-clock moment of the app's zone as the UTC instant it is.</summary>
    internal const string ToUtc = "rask_moment_utc";

    /// <summary>The function that reads a UTC moment as its day on the app's wall calendar, <c>yyyy-MM-dd</c>.</summary>
    internal const string WallDay = "rask_moment_wall_day";

    private const string Format = "yyyy-MM-dd HH:mm:ss.FFFFFFF";

    /// <summary>Registers the functions on <paramref name="connection" />.</summary>
    internal static void Apply(SqliteConnection connection)
    {
        connection.CreateFunction<string?, string?>(ToUtc, static wall => Convert(wall, WallClockInUtc.ToUtc, Format), isDeterministic: false);
        connection.CreateFunction<string?, string?, string?>(
            ToUtc, static (wall, zone) => Convert(wall, at => WallClockInUtc.ToUtc(at, TimeZoneInfo.FindSystemTimeZoneById(zone!)), Format), isDeterministic: true);
        connection.CreateFunction<string?, string?>(WallDay, static utc => Convert(utc, WallClockInUtc.ToWall, "yyyy-MM-dd"), isDeterministic: false);

        // The database's clock on the wall of a zone: a column's default where the app keeps moments as the wall clock.
        CreateInnocuous(connection, ModelSql.SqliteWallClock, static (utc, zone) =>
            zone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var wall)
                ? Convert(utc, at => WallClock.ToWall(at, wall), Format)
                : utc);
    }

    /// <summary><paramref name="operations" />, each rewrite of a column of moments written as the <c>UPDATE</c> that calls <see cref="ToUtc" />.</summary>
    internal static IReadOnlyList<MigrationOperation> Written(IReadOnlyList<MigrationOperation> operations, ISqlGenerationHelper sql) =>
        MomentsInUtc.Written(operations, (table, schema, column, zone) =>
        {
            if (zone.BaseUtcOffset == TimeSpan.Zero && !zone.SupportsDaylightSavingTime)
            {
                return null;
            }

            // The zone goes into the SQL: the rewrite reads the wall clock the migration was added in, whatever the zone
            // of the process applying it.
            var quoted = sql.DelimitIdentifier(column);
            var named = "'" + zone.Id.Replace("'", "''", StringComparison.Ordinal) + "'";
            return $"UPDATE {sql.DelimitIdentifier(table, schema)} SET {quoted} = {ToUtc}({quoted}, {named}) WHERE {quoted} IS NOT NULL{sql.StatementTerminator}";
        });

    // A column's DEFAULT may call a function of the app's only when it is marked innocuous — SQLite refuses any other under
    // trusted_schema=OFF, Rask's default — and Microsoft.Data.Sqlite marks none, so this one is registered through SQLitePCL
    // itself. It is: it reads its two arguments and nothing else, and a zone it does not know hands the instant back.
    private static void CreateInnocuous(SqliteConnection connection, string name, Func<string?, string?, string?> function)
    {
        const int Innocuous = 0x00200000; // SQLITE_INNOCUOUS
        var created = raw.sqlite3_create_function(
            connection.Handle, name, 2, raw.SQLITE_UTF8 | raw.SQLITE_DETERMINISTIC | Innocuous, null,
            (context, _, args) =>
            {
                if (function(Text(args[0]), Text(args[1])) is { } result)
                {
                    raw.sqlite3_result_text(context, result);
                }
                else
                {
                    raw.sqlite3_result_null(context);
                }
            });
        if (created != raw.SQLITE_OK)
        {
            throw new InvalidOperationException($"SQLite refused the function {name}: {raw.sqlite3_errstr(created).utf8_to_string()}.");
        }
    }

    private static string? Text(sqlite3_value value) =>
        raw.sqlite3_value_type(value) == raw.SQLITE_NULL ? null : raw.sqlite3_value_text(value).utf8_to_string();

    // Text a function cannot read is handed back as it is: a collation or function runs inside SQLite, where a managed
    // exception cannot unwind, and the rewrite must not stop over a row it cannot read.
    private static string? Convert(string? stored, Func<DateTime, DateTime> convert, string format) =>
        stored is not null && DateTime.TryParse(stored, CultureInfo.InvariantCulture, DateTimeStyles.None, out var read)
            ? convert(DateTime.SpecifyKind(read, DateTimeKind.Unspecified)).ToString(format, CultureInfo.InvariantCulture)
            : stored;
}
