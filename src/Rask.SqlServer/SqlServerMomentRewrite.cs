namespace Rask.SqlServer;

/// <summary>
///     The T-SQL that rewrites a column of wall-clock moments to UTC (<c>MomentsInUtc</c>) row for row as
///     <c>CAST((c AT TIME ZONE N'zone') AT TIME ZONE 'UTC' AS datetime2)</c> would, without paying for <c>AT TIME ZONE</c>
///     on every row.
/// </summary>
/// <remarks>
///     <para>
///         <c>AT TIME ZONE</c> costs about a third of a millisecond of CPU a row, so a column of a few million moments
///         took tens of minutes. Its offset changes only twice a year, so it is asked once a DAY instead: for each wall
///         day the column holds, the offset at <c>00:00</c> and at <c>23:59</c>. Where they are the same, the whole day
///         is in one offset — no zone moves its clocks twice in a day — and its rows move by it in one set-based
///         <c>DATEADD</c>. Where they differ, the day is the one the clocks change on, and its rows are rewritten with
///         <c>AT TIME ZONE</c> itself, so the hour shown twice and the hour skipped follow SQL Server's own rule.
///     </para>
///     <para>
///         Every offset is SQL Server's own, read from its zone data (<c>sys.time_zone_info</c>) — none comes from the
///         .NET zone data of the process applying the migration, which could differ for a historical year — so the
///         result is the one the per-row form gives, row for row, NULLs left NULL. It is one statement over the column
///         (each row is moved once, by what its ORIGINAL value names), in the migration's transaction: batching it
///         would not shrink the log an open transaction holds, and a rewrite cut off half way could not be told apart
///         from one not begun.
///     </para>
/// </remarks>
internal static class SqlServerMomentRewrite
{
    private const string Days = "#rask_moment_days";

    /// <summary>The batch that rewrites <paramref name="column" /> of <paramref name="table" /> from the wall clock of <paramref name="zone" />.</summary>
    /// <param name="table">The table, delimited (and schema-qualified) as T-SQL reads it.</param>
    /// <param name="column">The column, delimited.</param>
    /// <param name="zone">SQL Server's name of the zone (<see cref="SqlServerZone.Of" />), as it is.</param>
    /// <param name="terminator">The statement terminator.</param>
    internal static string Batch(string table, string column, string zone, string terminator)
    {
        var name = "N'" + zone.Replace("'", "''", StringComparison.Ordinal) + "'";
        var midnight = $"DATEPART(tz, CAST([day] AS datetime2) AT TIME ZONE {name})";
        var lastMinute = $"DATEPART(tz, DATEADD(minute, 1439, CAST([day] AS datetime2)) AT TIME ZONE {name})";
        return $"""
                DROP TABLE IF EXISTS {Days}{terminator}
                SELECT [day], CASE WHEN {midnight} = {lastMinute} THEN {midnight} END AS [offset]
                INTO {Days}
                FROM (SELECT DISTINCT CAST({column} AS date) AS [day] FROM {table} WHERE {column} IS NOT NULL) AS [days]{terminator}
                CREATE UNIQUE CLUSTERED INDEX [ix_rask_moment_days] ON {Days} ([day]){terminator}
                UPDATE [moment] SET {column} = CASE
                    WHEN [d].[offset] IS NULL THEN {PerRow("[moment]." + column, zone)}
                    ELSE DATEADD(minute, -[d].[offset], [moment].{column}) END
                FROM {table} AS [moment]
                INNER JOIN {Days} AS [d] ON [d].[day] = CAST([moment].{column} AS date){terminator}
                DROP TABLE {Days}{terminator}
                """;
    }

    /// <summary>The UTC instant the wall-clock time <paramref name="value" /> names in <paramref name="zone" />, by <c>AT TIME ZONE</c> itself.</summary>
    internal static string PerRow(string value, string zone) =>
        $"CAST(({value} AT TIME ZONE N'{zone.Replace("'", "''", StringComparison.Ordinal)}') AT TIME ZONE 'UTC' AS datetime2)";
}
