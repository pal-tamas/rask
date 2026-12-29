namespace Rask.Dashboard.Panels;

/// <summary>
///     What the System panel's backup card shows. Without an implementation the card is hidden: reporting "no backups" when the app
///     simply never said would be a claim the dashboard cannot support.
/// </summary>
/// <remarks>
///     Take <c>LitestreamStatus</c> and <c>ISqliteSnapshotStore</c> as optional constructor parameters. Litestream is registered
///     only when <c>Rask:Litestream:ReplicaUrl</c> is set, so a probe that requires it starts cleanly and then throws when
///     somebody opens the System panel, in an environment that skipped the configuration.
/// </remarks>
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
