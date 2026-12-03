using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Rask.Backups;

/// <summary>Where a restore puts the backup's files, and what checking a restored database reads.</summary>
internal sealed partial class SqlServerBackups
{
    public async Task<BackupCheck> Check(string database, CancellationToken cancellationToken)
    {
        Plain(database);
        var connection = await Open(database, backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var rows = await CountRows(connection, cancellationToken).ConfigureAwait(false);
            var problems = new List<string>();
            problems.AddRange(await BrokenForeignKeys(connection, cancellationToken).ConfigureAwait(false));
            problems.AddRange(await BrokenPages(connection, cancellationToken).ConfigureAwait(false));
            return new BackupCheck(rows, problems);
        }
    }

    /// <summary>
    /// The <c>MOVE</c> clause putting each of the backup's files beside the server's own, named after
    /// <paramref name="target"/> — never over the files of the database it was taken from, which is still there.
    /// </summary>
    private static async Task<(string Clause, (string Name, object? Value)[] Parameters)> Moves(
        SqlConnection connection, string file, string target, CancellationToken cancellationToken)
    {
        var data = await Scalar(connection, "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000))", cancellationToken).ConfigureAwait(false) as string;
        var log = await Scalar(connection, "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000))", cancellationToken).ConfigureAwait(false) as string;
        var files = new List<(string Logical, string Type, long Id)>();
        var command = new SqlCommand("RESTORE FILELISTONLY FROM DISK = @file", connection) { CommandTimeout = 0 };
        await using (command.ConfigureAwait(false))
        {
            command.Parameters.AddWithValue("@file", file);
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    files.Add((reader.GetString(reader.GetOrdinal("LogicalName")), reader.GetString(reader.GetOrdinal("Type")),
                        Convert.ToInt64(reader.GetValue(reader.GetOrdinal("FileId")), CultureInfo.InvariantCulture)));
                }
            }
        }

        var clauses = new List<string>();
        var parameters = new List<(string, object?)>();
        foreach (var (logical, type, id) in files)
        {
            var isLog = string.Equals(type, "L", StringComparison.Ordinal);
            var directory = (isLog ? log : data) ?? data ?? "";
            var physical = directory.TrimEnd('/', '\\') + (directory.Contains('\\', StringComparison.Ordinal) ? "\\" : "/")
                           + target + "_" + id.ToString(CultureInfo.InvariantCulture) + (isLog ? ".ldf" : ".mdf");
            var at = (parameters.Count / 2).ToString(CultureInfo.InvariantCulture);
            clauses.Add($"MOVE @logical{at} TO @physical{at}");
            parameters.Add(($"@logical{at}", logical));
            parameters.Add(($"@physical{at}", physical));
        }

        return (string.Join(", ", clauses), parameters.ToArray());
    }

    // Every table's exact count — COUNT_BIG, not the partitions' estimate — in one query the server builds from its catalog.
    private static async Task<IReadOnlyList<(string Table, long Rows)>> CountRows(SqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            SET NOCOUNT ON;
            DECLARE @q nvarchar(max) = (
                SELECT STRING_AGG(CAST(N'SELECT N' + QUOTENAME(s.name + N'.' + t.name, N'''') + N' AS t, COUNT_BIG(*) AS n FROM '
                    + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) AS nvarchar(max)), N' UNION ALL ')
                FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE t.is_ms_shipped = 0);
            SET @q = CASE WHEN @q IS NULL THEN N'SELECT CAST(NULL AS nvarchar(300)) AS t, CAST(0 AS bigint) AS n WHERE 1 = 0'
                          ELSE N'SELECT t, n FROM (' + @q + N') v ORDER BY t' END;
            EXEC (@q);
            """;
        var rows = new List<(string, long)>();
        var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    rows.Add((reader.GetString(0), reader.GetInt64(1)));
                }
            }
        }

        return rows;
    }

    // DBCC CHECKCONSTRAINTS answers a row for each constraint a row breaks; none is whole. Only the enabled, trusted ones
    // are what the app relies on, and those are what it checks without ALL_CONSTRAINTS.
    private static async Task<IReadOnlyList<string>> BrokenForeignKeys(SqlConnection connection, CancellationToken cancellationToken)
    {
        var broken = new List<string>();
        var command = new SqlCommand("DBCC CHECKCONSTRAINTS WITH NO_INFOMSGS", connection) { CommandTimeout = 0 };
        await using (command.ConfigureAwait(false))
        {
            var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using (reader.ConfigureAwait(false))
            {
                while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                {
                    broken.Add($"{reader.GetString(0)} breaks {reader.GetString(1)} where {reader.GetString(2)}");
                }
            }
        }

        return broken;
    }

    // DBCC CHECKDB raises its findings as errors: none is a whole database.
    private static async Task<IReadOnlyList<string>> BrokenPages(SqlConnection connection, CancellationToken cancellationToken)
    {
        try
        {
            await Execute(connection, "DBCC CHECKDB WITH NO_INFOMSGS", cancellationToken).ConfigureAwait(false);
            return [];
        }
        catch (SqlException e) when (e.Class < 20)
        {
            return [.. e.Errors.Cast<SqlError>().Select(static error => $"CHECKDB: {error.Message}")];
        }
    }
}
