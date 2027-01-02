namespace Rask.Dashboard.Panels;

/// <summary>
///     What the System panel's backup cards show. A SQLite app has one already: Litestream's state and the stored snapshots.
///     Register your own for backups Rask does not take, and it wins. Without one the cards are hidden: "no backups" would be a
///     claim the dashboard cannot support.
/// </summary>
public interface IDashboardBackupProbe
{
    /// <summary>Continuous-replication state, or <c>null</c> if the app doesn't run any.</summary>
    Task<BackupReplicationInfo?> Replication(CancellationToken cancellationToken);

    /// <summary>Stored snapshots, newest first. Empty when the app takes none.</summary>
    Task<IReadOnlyList<BackupSnapshotInfo>> Snapshots(CancellationToken cancellationToken);

    /// <summary>
    /// Restore-verification state, or <c>null</c> when nothing has verified the backup — which is the
    /// default, since verification is opt-in and costs a real restore. The default implementation returns
    /// <c>null</c>, so an existing probe keeps compiling and simply shows no restorability tile.
    /// </summary>
    Task<BackupVerificationInfo?> Verification(CancellationToken cancellationToken) =>
        Task.FromResult<BackupVerificationInfo?>(null);
}
