using System.Globalization;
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
internal sealed partial class SqlServerBackups(ISqlServerSql sql, string database, BackupStaging staging, TimeProvider clock)
    : IDatabaseBackups
{
    /// <summary>"BACKUP LOG cannot be performed because there is no current database backup": a chain needs its base first.</summary>
    internal const int NoChainYet = 4214;

    private const string Master = "master";

    public string Database => database;

    /// <summary>The database <paramref name="connectionString"/> names; throws when it names none.</summary>
    public static string DatabaseOf(string connectionString) =>
        new SqlConnectionStringBuilder(connectionString).InitialCatalog is { Length: > 0 } name
            ? name
            : throw new InvalidOperationException("Rask:ConnectionStrings:App names no database (Database=… / Initial Catalog=…), so there is nothing to back up.");

    public async Task<BackupName> BackUp(BackupKind kind, string? label, CancellationToken cancellationToken)
    {
        if (kind != BackupKind.Copy && !await EnsureFullRecovery(cancellationToken).ConfigureAwait(false))
        {
            kind = BackupKind.Full; // the model was just changed: a log backup has no base until a full one is taken
        }

        var compresses = await ServerCompresses(cancellationToken).ConfigureAwait(false);
        var name = BackupName.At(database, kind, clock.GetUtcNow(), label, kind == BackupKind.Log ? "trn" : "bak", gzipped: !compresses);
        try
        {
            await Write(name, compresses, cancellationToken).ConfigureAwait(false);
        }
        catch (SqlServerFailureException e) when (e.Number == NoChainYet && kind == BackupKind.Log)
        {
            name = BackupName.At(database, BackupKind.Full, clock.GetUtcNow(), label, "bak", gzipped: !compresses);
            await Write(name, compresses, cancellationToken).ConfigureAwait(false);
        }

        return name;
    }

    public async Task Restore(IReadOnlyList<string> files, string target, DateTimeOffset? stopAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(files);
        Plain(target);
        var first = staging.ForServer(files[0]);
        var (clause, moves) = await Moves(first, target, cancellationToken).ConfigureAwait(false);
        await sql.Execute(
            Master,
            $"RESTORE DATABASE @target FROM DISK = @file WITH {clause}, CHECKSUM, NORECOVERY",
            [("@target", target), ("@file", first), .. moves],
            cancellationToken).ConfigureAwait(false);

        // STOPAT reads the server's own clock — its zone, not UTC (a server set to Europe/Budapest is an hour ahead).
        var at = stopAt is { } moment ? await ServerTime(moment, cancellationToken).ConfigureAwait(false) : (DateTime?)null;
        foreach (var log in files.Skip(1))
        {
            await sql.Execute(
                Master,
                "RESTORE LOG @target FROM DISK = @file WITH CHECKSUM, NORECOVERY" + (at is null ? "" : ", STOPAT = @at"),
                [("@target", target), ("@file", staging.ForServer(log)), ("@at", at)],
                cancellationToken).ConfigureAwait(false);
        }

        await sql.Execute(Master, "RESTORE DATABASE @target WITH RECOVERY", [("@target", target)], cancellationToken).ConfigureAwait(false);
    }

    public async Task Swap(string restored, string keepAs, CancellationToken cancellationToken)
    {
        CopyNames.Ensure(database, restored);
        CopyNames.Ensure(database, keepAs);
        Plain(database);

        // One batch, in a try: a step that fails puts the app's database back in multi-user under its own name.
        await sql.Execute(
            Master,
            $"""
             ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
             BEGIN TRY
                 ALTER DATABASE [{database}] MODIFY NAME = [{keepAs}];
                 ALTER DATABASE [{restored}] MODIFY NAME = [{database}];
                 ALTER DATABASE [{keepAs}] SET MULTI_USER;
             END TRY
             BEGIN CATCH
                 IF DB_ID(N'{keepAs}') IS NOT NULL AND DB_ID(N'{database}') IS NULL ALTER DATABASE [{keepAs}] MODIFY NAME = [{database}];
                 ALTER DATABASE [{database}] SET MULTI_USER;
                 THROW;
             END CATCH
             """,
            [],
            cancellationToken).ConfigureAwait(false);
    }

    public async Task Copy(string copy, CancellationToken cancellationToken)
    {
        CopyNames.Ensure(database, copy);

        // A copy for a rehearsal is restored on the box and deleted: it is never sent, so it is never gzipped.
        var backup = BackupName.At(database, BackupKind.Copy, clock.GetUtcNow(), "rehearsal", "bak", gzipped: false);
        try
        {
            await Write(backup, compresses: false, cancellationToken).ConfigureAwait(false);
            await Restore([staging.Local(backup.ServerFile)], copy, stopAt: null, cancellationToken).ConfigureAwait(false);

            // A copy keeps no log: nothing ever restores it to a point.
            await sql.Execute(Master, $"ALTER DATABASE [{copy}] SET RECOVERY SIMPLE", [], cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            staging.Delete(backup.ServerFile);
        }
    }

    public Task Drop(string copy, CancellationToken cancellationToken)
    {
        CopyNames.Ensure(database, copy);
        return sql.Execute(
            Master,
            $"IF DB_ID(N'{copy}') IS NOT NULL BEGIN ALTER DATABASE [{copy}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{copy}]; END",
            [],
            cancellationToken);
    }

    private async Task Write(BackupName name, bool compresses, CancellationToken cancellationToken)
    {
        var options = "CHECKSUM, INIT, FORMAT"
                      + (name.Kind == BackupKind.Copy ? ", COPY_ONLY" : "")
                      + (compresses ? ", COMPRESSION" : "");
        var what = name.Kind == BackupKind.Log ? "LOG" : "DATABASE";
        await sql.Execute(
            database,
            $"BACKUP {what} @db TO DISK = @file WITH {options}",
            [("@db", database), ("@file", staging.ForServer(name.ServerFile))],
            cancellationToken).ConfigureAwait(false);
        if (name.Gzipped)
        {
            await staging.Gzip(name.ServerFile, cancellationToken).ConfigureAwait(false);
        }
    }

    // False when the model was not FULL (and is now): the log has no base backup yet.
    private async Task<bool> EnsureFullRecovery(CancellationToken cancellationToken)
    {
        var model = await sql.Scalar(database, "SELECT recovery_model_desc FROM sys.databases WHERE database_id = DB_ID()", cancellationToken).ConfigureAwait(false);
        if (string.Equals(model as string, "FULL", StringComparison.Ordinal))
        {
            return true;
        }

        await sql.Execute(database, "ALTER DATABASE CURRENT SET RECOVERY FULL", [], cancellationToken).ConfigureAwait(false);
        return false;
    }

    // Express and Web have no backup compression: Rask gzips the file instead.
    private async Task<bool> ServerCompresses(CancellationToken cancellationToken)
    {
        var edition = await sql.Scalar(database, "SELECT CAST(SERVERPROPERTY('Edition') AS nvarchar(128))", cancellationToken).ConfigureAwait(false) as string ?? "";
        return !edition.Contains("Express", StringComparison.OrdinalIgnoreCase) && !edition.Contains("Web", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary><paramref name="moment"/> on the server's wall clock, which is what <c>STOPAT</c> reads.</summary>
    private async Task<DateTime> ServerTime(DateTimeOffset moment, CancellationToken cancellationToken)
    {
        var minutes = Convert.ToInt32(
            await sql.Scalar(Master, "SELECT DATEDIFF(minute, SYSUTCDATETIME(), SYSDATETIME())", cancellationToken).ConfigureAwait(false),
            CultureInfo.InvariantCulture);
        return DateTime.SpecifyKind(moment.UtcDateTime.AddMinutes(minutes), DateTimeKind.Unspecified);
    }

    private static void Plain(string name)
    {
        if (!CopyNames.IsPlain(name))
        {
            throw new InvalidOperationException($"'{name}' is not a database name backups handle: letters, digits and '_' only.");
        }
    }
}
