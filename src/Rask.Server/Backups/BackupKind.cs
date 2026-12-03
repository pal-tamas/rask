namespace Rask.Backups;

/// <summary>What one backup holds, and so where it may stand in a restore.</summary>
internal enum BackupKind
{
    /// <summary>The whole database, the base the scheduled log backups after it are restored onto.</summary>
    Full,

    /// <summary>The log since the backup before it: the links of the chain a point-in-time restore replays.</summary>
    Log,

    /// <summary>
    /// The whole database, taken on demand or before a deploy, outside the schedule (SQL Server's <c>COPY_ONLY</c>): it
    /// starts no chain and breaks none, so the scheduled backups go on as if it were never taken — yet it is a base a
    /// restore can start from like any full one.
    /// </summary>
    Copy,
}
