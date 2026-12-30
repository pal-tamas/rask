namespace Rask.Backups;

/// <summary>
///     How the database of a deployed app is backed up, and what a backup is worth: the same <c>rask db</c> commands for every
///     database, and off the box on a schedule for SQL Server and PostgreSQL.
/// </summary>
/// <remarks>
///     <para>
///         <c>rask db backup</c>, <c>restore</c>, <c>backups</c> and <c>verify-backup</c> work on every database, with
///         <c>--remote</c> for the deployed app. For SQLite see <see href="https://rask.sh/docs/guides/sqlite-backups/">continuous
///         backup and snapshots</see>.
///     </para>
///     <para><b>SQL Server: the app backs itself up</b></para>
///     <para>
///         Set <c>Rask:Backups:Destination</c>, an Azure Blob container (with a folder if you like) or a directory such as a
///         mounted disk. The app takes a whole backup every <c>FullEvery</c> and one of the log every <c>LogEvery</c>, checks
///         each, and sends it off the box. A backup that cannot go stays and goes with the next run. The settings are the table on
///         this page. Both containers mount the directory <c>Staging</c>: give it to the server's user and the app's group with
///         <c>install -d -o 10001 -g 1654 -m 2770</c>, and mount it into the app with <c>"volumes"</c> in
///         <c>.rask/deploy.json</c>.
///     </para>
///     <para>
///         The credential the app holds, <c>Sas</c>, may only create blobs and never replaces one, so a box that is broken into
///         cannot read its backups or delete them. A restore, a listing and a check read with <c>ReadSas</c>, which you give for
///         one command in <c>RASK_BACKUP_READ_SAS</c>. Retention on Azure Blob is a lifecycle rule of the storage account.
///         <c>Heartbeat</c> is a URL pinged after every run that left nothing unsent: a backup that stops is noticed by its
///         silence.
///     </para>
///     <para><b>PostgreSQL: the box does it</b></para>
///     <para>
///         One server holds every app's database, so the box takes the backups and not the app. Run
///         <c>rask db backup --remote --setup</c> once per app (it changes only what is not right yet, and restarts the server
///         only with <c>--yes</c>). The server archives its log every 15 minutes at most, and cron takes a base backup, a dump of
///         each database and a weekly restore drill, all sent to the same kind of destination. The server's container needs the
///         box's backup directory at <c>/backup</c>; setup refuses a server without it.
///     </para>
///     <para><b>Restore, check and rehearse</b></para>
///     <para>
///         <c>rask db restore --remote --at time</c> shows its plan and asks. It restores to a new database beside the app's,
///         checks it, and only then swaps it in; the database it replaced stays as <c>{database}_before_{stamp}</c> until you drop
///         it, and one that fails its check is dropped with nothing swapped. <c>rask db verify-backup --remote</c> restores the
///         newest backup, counts every table's rows, runs the checks and drops the copy.
///     </para>
///     <para>
///         When the new image has migrations, <c>rask deploy</c> takes a <c>pre-deploy</c> backup and runs the migrations on a
///         restored copy first. A backup or rehearsal that fails stops the deploy with the running version untouched. The deploy
///         must be given <c>--env Rask__ConnectionStrings__App=…</c> to rehearse, as a CI deploy is. After a migration that
///         rewrote rows, roll back by restoring that backup.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Counting a backup that was never restored. Run <c>rask db verify-backup --remote</c> after the first one, and keep the
///         read credential where only you can reach it: a box's backups are no use if the only copy of the key is the box.
///     </para>
/// </remarks>
/// <example>
///     <code lang="json"><![CDATA[
/// {
///   "Rask": {
///     "Backups": {
///       "Destination": "https://youraccount.blob.core.windows.net/backups/shop",
///       "Sas": "sv=2023-11-03&ss=b&srt=co&sp=c&se=2036-01-01T00:00:00Z&sig=…",
///       "Heartbeat": "https://hc-ping.com/your-check"
///     }
///   }
/// }
///     ]]></code>
///     <code lang="bash"><![CDATA[
/// rask db backup --remote                                           # a backup now, sent to the destination
/// RASK_BACKUP_READ_SAS='sv=…&sp=rl&sig=…' rask db backups --remote  # what the destination holds
/// RASK_BACKUP_READ_SAS='…' rask db restore --remote --at 2026-12-03T09:15:00Z
/// RASK_BACKUP_READ_SAS='…' rask db verify-backup --remote
///
/// # PostgreSQL: once per app, from your machine
/// RASK_BACKUP_DESTINATION='https://youraccount.blob.core.windows.net/backups' RASK_BACKUP_SAS='sv=…&sp=c&sig=…' \
///   rask db backup --remote --setup --yes
///     ]]></code>
/// </example>
/// <settings section="Rask:Backups" page="database-backups" says="backups of the database off the server" />
/// <page address="database-backups" title="Database backups" group="Deploy &amp; operate" order="17" steps="none" search="SQL Server and PostgreSQL backups for a .NET app" description="Back up the database of a deployed app off the box, restore it to a moment, prove the backup restores, and rehearse migrations on a copy before a deploy." />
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
