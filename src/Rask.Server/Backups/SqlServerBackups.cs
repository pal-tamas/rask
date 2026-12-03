using Microsoft.Data.SqlClient;

namespace Rask.Backups;

/// <summary>
/// SQL Server's half of backups: <c>BACKUP DATABASE</c>/<c>BACKUP LOG</c> into the staging directory the server and the
/// app share, <c>WITH CHECKSUM</c> (every page checked as it is written), compressed by the server where its edition can
/// (Express cannot, so Rask gzips the file instead), <c>COPY_ONLY</c> for a backup outside the schedule; the full recovery
/// model is seen to, since log backups — and so a point-in-time restore — need it.
/// </summary>
/// <remarks>
/// <para>
///     Express has no SQL Server Agent, so nothing on the server schedules anything: <see cref="DatabaseBackupService"/>,
///     in the app, does. The app's own login backs up (<c>db_owner</c> may); a restore, a copy and a drop create and drop
///     databases, which <c>Rask:ConnectionStrings:Backups</c> — a login with <c>dbcreator</c> — is for. It defaults to the
///     app's.
/// </para>
/// <para>
///     Names in SQL travel as parameters wherever T-SQL takes one (<c>BACKUP DATABASE @db TO DISK = @file</c>); where it
///     takes none (<c>ALTER DATABASE … MODIFY NAME</c>) the name is one <see cref="CopyNames.IsPlain"/> passed, in brackets.
/// </para>
/// </remarks>
internal sealed partial class SqlServerBackups(string connectionString, string? backupConnectionString, BackupStaging staging, TimeProvider clock)
    : IDatabaseBackups
{
    /// <summary>"BACKUP LOG cannot be performed because there is no current database backup": a chain needs its base first.</summary>
    private const int NoChainYet = 4214;

    private readonly string _database = new SqlConnectionStringBuilder(connectionString).InitialCatalog is { Length: > 0 } name
        ? name
        : throw new InvalidOperationException("Rask:ConnectionStrings:App names no database (Database=… / Initial Catalog=…), so there is nothing to back up.");

    public string Database => _database;

    public async Task<BackupName> BackUp(BackupKind kind, string? label, CancellationToken cancellationToken)
    {
        var connection = await Open(_database, backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            if (kind != BackupKind.Copy && !await EnsureFullRecovery(connection, cancellationToken).ConfigureAwait(false))
            {
                kind = BackupKind.Full; // the model was just changed: a log backup has no base until a full one is taken
            }

            var compresses = await ServerCompresses(connection, cancellationToken).ConfigureAwait(false);
            var name = BackupName.At(_database, kind, clock.GetUtcNow(), label, kind == BackupKind.Log ? "trn" : "bak", gzipped: !compresses);
            try
            {
                await Write(connection, name, compresses, cancellationToken).ConfigureAwait(false);
            }
            catch (SqlException e) when (e.Number == NoChainYet && kind == BackupKind.Log)
            {
                name = BackupName.At(_database, BackupKind.Full, clock.GetUtcNow(), label, "bak", gzipped: !compresses);
                await Write(connection, name, compresses, cancellationToken).ConfigureAwait(false);
            }

            return name;
        }
    }

    public async Task Restore(IReadOnlyList<string> files, string target, DateTimeOffset? stopAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        Plain(target);
        var connection = await Open("master", backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var first = staging.ForServer(files[0]);
            var (clause, moves) = await Moves(connection, first, target, cancellationToken).ConfigureAwait(false);
            await Execute(
                connection,
                $"RESTORE DATABASE @target FROM DISK = @file WITH {clause}, CHECKSUM, NORECOVERY",
                cancellationToken,
                [("@target", target), ("@file", first), .. moves]).ConfigureAwait(false);

            // STOPAT reads the server's own clock — its zone, not UTC (a server set to Europe/Budapest is an hour ahead).
            var at = stopAt is { } moment ? await ServerTime(connection, moment, cancellationToken).ConfigureAwait(false) : (DateTime?)null;
            foreach (var log in files.Skip(1))
            {
                await Execute(
                    connection,
                    "RESTORE LOG @target FROM DISK = @file WITH CHECKSUM, NORECOVERY" + (at is null ? "" : ", STOPAT = @at"),
                    cancellationToken,
                    ("@target", target), ("@file", staging.ForServer(log)), ("@at", at)).ConfigureAwait(false);
            }

            await Execute(connection, "RESTORE DATABASE @target WITH RECOVERY", cancellationToken, ("@target", target)).ConfigureAwait(false);
        }
    }

    public async Task Swap(string restored, string keepAs, CancellationToken cancellationToken)
    {
        CopyNames.Ensure(_database, restored);
        CopyNames.Ensure(_database, keepAs);
        Plain(_database);
        var connection = await Open("master", backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            // One batch, in a try: a step that fails puts the app's database back in multi-user under its own name.
            await Execute(
                connection,
                $"""
                 ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                 BEGIN TRY
                     ALTER DATABASE [{_database}] MODIFY NAME = [{keepAs}];
                     ALTER DATABASE [{restored}] MODIFY NAME = [{_database}];
                     ALTER DATABASE [{keepAs}] SET MULTI_USER;
                 END TRY
                 BEGIN CATCH
                     IF DB_ID(N'{keepAs}') IS NOT NULL AND DB_ID(N'{_database}') IS NULL ALTER DATABASE [{keepAs}] MODIFY NAME = [{_database}];
                     ALTER DATABASE [{_database}] SET MULTI_USER;
                     THROW;
                 END CATCH
                 """,
                cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task Copy(string copy, CancellationToken cancellationToken)
    {
        CopyNames.Ensure(_database, copy);
        var backup = await BackUpUncompressed(cancellationToken).ConfigureAwait(false);
        try
        {
            await Restore([staging.Local(backup.ServerFile)], copy, stopAt: null, cancellationToken).ConfigureAwait(false);
            var connection = await Open("master", backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
            await using (connection.ConfigureAwait(false))
            {
                // A copy keeps no log: nothing ever restores it to a point.
                await Execute(connection, $"ALTER DATABASE [{copy}] SET RECOVERY SIMPLE", cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            staging.Delete(backup.ServerFile);
        }
    }

    public async Task Drop(string database, CancellationToken cancellationToken)
    {
        CopyNames.Ensure(_database, database);
        var connection = await Open("master", backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            await Execute(
                connection,
                $"IF DB_ID(N'{database}') IS NOT NULL BEGIN ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database}]; END",
                cancellationToken).ConfigureAwait(false);
        }
    }

    // A copy for a rehearsal is restored on the box and deleted: it is never sent, so it is never gzipped.
    private async Task<BackupName> BackUpUncompressed(CancellationToken cancellationToken)
    {
        var connection = await Open(_database, backupConnectionString ?? connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var name = BackupName.At(_database, BackupKind.Copy, clock.GetUtcNow(), "rehearsal", "bak", gzipped: false);
            await Write(connection, name, compresses: false, cancellationToken).ConfigureAwait(false);
            return name;
        }
    }

    private async Task Write(SqlConnection connection, BackupName name, bool compresses, CancellationToken cancellationToken)
    {
        var options = "CHECKSUM, INIT, FORMAT"
                      + (name.Kind == BackupKind.Copy ? ", COPY_ONLY" : "")
                      + (compresses ? ", COMPRESSION" : "");
        var what = name.Kind == BackupKind.Log ? "LOG" : "DATABASE";
        await Execute(
            connection,
            $"BACKUP {what} @db TO DISK = @file WITH {options}",
            cancellationToken,
            ("@db", _database), ("@file", staging.ForServer(name.ServerFile))).ConfigureAwait(false);
        if (name.Gzipped)
        {
            await staging.Gzip(name.ServerFile, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary><paramref name="moment"/> on the server's wall clock, which is what <c>STOPAT</c> reads.</summary>
    private static async Task<DateTime> ServerTime(SqlConnection connection, DateTimeOffset moment, CancellationToken cancellationToken)
    {
        var minutes = Convert.ToInt32(
            await Scalar(connection, "SELECT DATEDIFF(minute, SYSUTCDATETIME(), SYSDATETIME())", cancellationToken).ConfigureAwait(false),
            System.Globalization.CultureInfo.InvariantCulture);
        return DateTime.SpecifyKind(moment.UtcDateTime.AddMinutes(minutes), DateTimeKind.Unspecified);
    }

    // False when the model was not FULL (and is now): the log has no base backup yet.
    private static async Task<bool> EnsureFullRecovery(SqlConnection connection, CancellationToken cancellationToken)
    {
        var model = await Scalar(connection, "SELECT recovery_model_desc FROM sys.databases WHERE database_id = DB_ID()", cancellationToken).ConfigureAwait(false);
        if (string.Equals(model as string, "FULL", StringComparison.Ordinal))
        {
            return true;
        }

        await Execute(connection, "ALTER DATABASE CURRENT SET RECOVERY FULL", cancellationToken).ConfigureAwait(false);
        return false;
    }

    // Express and Web have no backup compression: Rask gzips the file instead.
    private static async Task<bool> ServerCompresses(SqlConnection connection, CancellationToken cancellationToken)
    {
        var edition = await Scalar(connection, "SELECT CAST(SERVERPROPERTY('Edition') AS nvarchar(128))", cancellationToken).ConfigureAwait(false) as string ?? "";
        return !edition.Contains("Express", StringComparison.OrdinalIgnoreCase) && !edition.Contains("Web", StringComparison.OrdinalIgnoreCase);
    }

    private static void Plain(string name)
    {
        if (!CopyNames.IsPlain(name))
        {
            throw new InvalidOperationException($"'{name}' is not a database name backups handle: letters, digits and '_' only.");
        }
    }

    private static async Task<SqlConnection> Open(string database, string connectionString, CancellationToken cancellationToken)
    {
        var builder = new SqlConnectionStringBuilder(connectionString) { InitialCatalog = database, Pooling = false };
        var connection = new SqlConnection(builder.ConnectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private static async Task<object?> Scalar(SqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        var command = new SqlCommand(sql, connection);
        await using (command.ConfigureAwait(false))
        {
            return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task Execute(SqlConnection connection, string sql, CancellationToken cancellationToken, params (string Name, object? Value)[] parameters)
    {
        var command = new SqlCommand(sql, connection) { CommandTimeout = 0 };
        await using (command.ConfigureAwait(false))
        {
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value ?? DBNull.Value);
            }

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
