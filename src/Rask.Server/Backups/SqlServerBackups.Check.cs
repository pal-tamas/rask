using System.Globalization;

namespace Rask.Backups;

/// <summary>Where a restore puts the backup's files, and what checking a restored database reads.</summary>
internal sealed partial class SqlServerBackups
{
    // Every table's exact count — COUNT_BIG, not the partitions' estimate — in one query the server builds from its catalog.
    private const string CountRows = """
        SET NOCOUNT ON;
        DECLARE @q nvarchar(max) = (
            SELECT STRING_AGG(CAST(N'SELECT N' + QUOTENAME(s.name + N'.' + t.name, N'''') + N' AS t, COUNT_BIG(*) AS n FROM '
                + QUOTENAME(s.name) + N'.' + QUOTENAME(t.name) AS nvarchar(max)), N' UNION ALL ')
            FROM sys.tables t JOIN sys.schemas s ON s.schema_id = t.schema_id WHERE t.is_ms_shipped = 0);
        SET @q = CASE WHEN @q IS NULL THEN N'SELECT CAST(NULL AS nvarchar(300)) AS t, CAST(0 AS bigint) AS n WHERE 1 = 0'
                      ELSE N'SELECT t, n FROM (' + @q + N') v ORDER BY t' END;
        EXEC (@q);
        """;

    // A row for each constraint a row breaks; none is whole. Without ALL_CONSTRAINTS it checks the enabled ones — what the
    // app relies on, trusted or not.
    private const string CheckConstraints = "DBCC CHECKCONSTRAINTS WITH NO_INFOMSGS";

    public async Task<BackupCheck> Check(string restored, CancellationToken cancellationToken)
    {
        Plain(restored);
        var rows = (await sql.Rows(restored, CountRows, [], cancellationToken).ConfigureAwait(false))
            .Select(static row => ((string)row[0]!, Convert.ToInt64(row[1], CultureInfo.InvariantCulture)))
            .ToList();
        var problems = (await sql.Rows(restored, CheckConstraints, [], cancellationToken).ConfigureAwait(false))
            .Select(static row => $"{row[0] as string} breaks {row[1] as string} where {row[2] as string}")
            .ToList();
        problems.AddRange(await BrokenPages(restored, cancellationToken).ConfigureAwait(false));
        return new BackupCheck(rows, problems);
    }

    /// <summary>
    /// The <c>MOVE</c> clause putting each of the backup's files beside the server's own, named after
    /// <paramref name="target"/> — never over the files of the database it was taken from, which is still there.
    /// </summary>
    private async Task<(string Clause, (string Name, object? Value)[] Parameters)> Moves(string file, string target, CancellationToken cancellationToken)
    {
        var data = await sql.Scalar(Master, "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(4000))", cancellationToken).ConfigureAwait(false) as string ?? "";
        var log = await sql.Scalar(Master, "SELECT CAST(SERVERPROPERTY('InstanceDefaultLogPath') AS nvarchar(4000))", cancellationToken).ConfigureAwait(false) as string ?? data;

        // RESTORE FILELISTONLY: LogicalName first, Type third (D data, L log), FileId seventh.
        var files = await sql.Rows(Master, "RESTORE FILELISTONLY FROM DISK = @file", [("@file", file)], cancellationToken).ConfigureAwait(false);
        var clauses = new List<string>();
        var parameters = new List<(string Name, object? Value)>();
        foreach (var row in files)
        {
            var isLog = string.Equals(row[2] as string, "L", StringComparison.Ordinal);
            var at = clauses.Count.ToString(CultureInfo.InvariantCulture);
            clauses.Add($"MOVE @logical{at} TO @physical{at}");
            parameters.Add(($"@logical{at}", row[0]));
            parameters.Add(($"@physical{at}", PhysicalPath(isLog ? log : data, target, Convert.ToInt64(row[6], CultureInfo.InvariantCulture), isLog)));
        }

        return (string.Join(", ", clauses), [.. parameters]);
    }

    /// <summary>A restored file's path: in <paramref name="directory"/>, named after its database and its file id.</summary>
    internal static string PhysicalPath(string directory, string target, long fileId, bool isLog)
    {
        var separator = directory.Contains('\\', StringComparison.Ordinal) && !directory.Contains('/', StringComparison.Ordinal) ? "\\" : "/";
        return directory.TrimEnd('/', '\\') + separator + target + "_" + fileId.ToString(CultureInfo.InvariantCulture) + (isLog ? ".ldf" : ".mdf");
    }

    // DBCC CHECKDB raises what it finds as errors: none is a whole database.
    private async Task<IReadOnlyList<string>> BrokenPages(string restored, CancellationToken cancellationToken)
    {
        try
        {
            await sql.Execute(restored, "DBCC CHECKDB WITH NO_INFOMSGS", [], cancellationToken).ConfigureAwait(false);
            return [];
        }
        catch (SqlServerFailureException e) when (e.Severity < 20)
        {
            return [.. e.Messages.Select(static message => "CHECKDB: " + message)];
        }
    }
}
