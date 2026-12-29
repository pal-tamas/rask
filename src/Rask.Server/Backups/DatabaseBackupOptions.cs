namespace Rask.Backups;

/// <summary>
/// <c>Rask:Backups</c> — the scheduled, off-box backups of an app on SQL Server, and what
/// <c>rask db backup|backups|restore|verify-backup</c> and <c>rask deploy</c>'s pre-deploy backup and migration rehearsal
/// work with. Inert until <see cref="Destination"/> is set.
/// </summary>
/// <settings section="Rask:Backups" page="database-backups" />
internal sealed class DatabaseBackupOptions
{
    internal const string Section = "Rask:Backups";

    /// <summary>
    /// Where backups go: an Azure Blob container URL (<c>https://account.blob.core.windows.net/backups/shop</c>, with
    /// <see cref="Sas"/>) or a directory (a mounted disk). Unset: nothing is scheduled, and an on-demand backup stays in
    /// <see cref="Staging"/>.
    /// </summary>
    public string? Destination { get; set; }

    /// <summary>The SAS the box writes with — create permission only (<c>sp=c</c>): it can add a backup and nothing else.</summary>
    public string? Sas { get; set; }

    /// <summary>
    /// The SAS a restore, a listing or a verification reads with (<c>sp=rl</c>). Never kept by the running app: given for
    /// the one command (<c>Rask__Backups__ReadSas</c>), which <c>rask db … --remote</c> passes from <c>RASK_BACKUP_READ_SAS</c>.
    /// </summary>
    public string? ReadSas { get; set; }

    /// <summary>A URL pinged after every scheduled run that left nothing unsent — a backup that stops is noticed by its silence.</summary>
    public string? Heartbeat { get; set; }

    /// <summary>
    /// Where the database server writes a backup and the app picks it up to send — the same directory, mounted into both
    /// containers. Default <c>/var/opt/mssql/backup</c>, SQL Server's own backup directory. (On PostgreSQL the box takes the
    /// backups, not the app: <c>rask db backup --remote --setup</c>.)
    /// </summary>
    public string? Staging { get; set; }

    /// <summary>The same directory as the DATABASE SERVER sees it, when it is mounted at another path there. Default: <see cref="Staging"/>.</summary>
    public string? ServerStaging { get; set; }

    /// <summary>How often a whole backup is taken. Default a day.</summary>
    public TimeSpan FullEvery { get; set; } = TimeSpan.FromDays(1);

    /// <summary>How often the log is backed up between whole ones (SQL Server) — the most a lost box can cost. Default 15 minutes.</summary>
    public TimeSpan LogEvery { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How long backups are kept. Applied by Rask on a directory destination; on Azure Blob the storage account's lifecycle
    /// rule does it, since the box's create-only SAS cannot delete. Default 30 days.
    /// </summary>
    public TimeSpan Retention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>
    /// How often the newest backup is restored into a throwaway database and checked (<c>rask db verify-backup</c>), on the
    /// schedule. Needs <see cref="ReadSas"/> kept by the app, so it is off unless set. Weekly is <c>7.00:00:00</c>.
    /// </summary>
    public TimeSpan? VerifyEvery { get; set; }

    /// <summary>Whether the schedule runs.</summary>
    internal bool Scheduled => !string.IsNullOrWhiteSpace(Destination);

    /// <summary>What is wrong with these settings, one sentence each; none when they can run.</summary>
    internal IEnumerable<string> Problems()
    {
        if (FullEvery <= TimeSpan.Zero)
        {
            yield return $"{Section}:FullEvery must be positive.";
        }

        if (LogEvery <= TimeSpan.Zero || LogEvery > FullEvery)
        {
            yield return $"{Section}:LogEvery must be positive and no longer than FullEvery.";
        }

        if (Retention < FullEvery)
        {
            yield return $"{Section}:Retention must keep at least one whole backup (FullEvery or longer).";
        }

        if (VerifyEvery is { } verify && verify <= TimeSpan.Zero)
        {
            yield return $"{Section}:VerifyEvery must be positive, or unset.";
        }
    }
}
