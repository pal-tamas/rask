namespace Rask.Backups;

/// <summary>
/// What one database provider does for backups — the only part that differs between SQL Server and PostgreSQL. Everything
/// around it (the schedule, sending off the box, the heartbeat, planning a restore, the swap that keeps the database it
/// replaces, the throwaway copies of a verification and a deploy's rehearsal) is <see cref="BackupRunner"/>'s and
/// <see cref="BackupRestorer"/>'s, shared.
/// </summary>
internal interface IDatabaseBackups
{
    /// <summary>The app's database.</summary>
    string Database { get; }

    /// <summary>
    /// Takes a backup of <paramref name="kind"/> into the staging directory and answers what it is — which may be a whole
    /// one where a log one was asked for and the chain needs a base first.
    /// </summary>
    Task<BackupName> BackUp(BackupKind kind, string? label, CancellationToken cancellationToken);

    /// <summary>
    /// Restores <paramref name="files"/> — staged, uncompressed, in order: a whole backup then its logs — as a NEW database
    /// <paramref name="target"/>, replaying the last log to <paramref name="stopAt"/> when given.
    /// </summary>
    Task Restore(IReadOnlyList<string> files, string target, DateTimeOffset? stopAt, CancellationToken cancellationToken);

    /// <summary>
    /// Puts <paramref name="restored"/> in the place of the app's database in one short step, keeping the one it replaces
    /// as <paramref name="keepAs"/>; the app's connections are cut and come back to the restored one.
    /// </summary>
    Task Swap(string restored, string keepAs, CancellationToken cancellationToken);

    /// <summary>A copy of the app's database as it is now, as <paramref name="copy"/>, on the same server — without disturbing the scheduled chain.</summary>
    Task Copy(string copy, CancellationToken cancellationToken);

    /// <summary>Drops <paramref name="database"/> — only ever a copy this code made (<see cref="CopyNames"/>).</summary>
    Task Drop(string database, CancellationToken cancellationToken);

    /// <summary>Counts every table's rows and checks every foreign key (and on SQL Server the pages) of <paramref name="database"/>.</summary>
    Task<BackupCheck> Check(string database, CancellationToken cancellationToken);
}
