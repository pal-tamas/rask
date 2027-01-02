using Rask.Dashboard.Panels;
using Rask.SQLite.Litestream;
using Rask.SQLite.Snapshots;

namespace Rask;

/// <summary>What the dashboard says of a SQLite app's backups: Litestream's supervisor where the app replicates, and the stored snapshots.</summary>
/// <param name="snapshots">Where the snapshots are kept.</param>
/// <param name="litestream">The supervisor's status, or null in an app that names no replica.</param>
internal sealed class SqliteBackupProbe(ISqliteSnapshotStore snapshots, LitestreamStatus? litestream = null) : IDashboardBackupProbe
{
    public Task<BackupReplicationInfo?> Replication(CancellationToken cancellationToken) =>
        Task.FromResult(litestream?.Current is { } now
            ? new BackupReplicationInfo(now.IsReplicating, now.LastStartedAt, now.RestartCount, now.LastError)
            : null);

    public async Task<IReadOnlyList<BackupSnapshotInfo>> Snapshots(CancellationToken cancellationToken) =>
        [.. (await snapshots.List(cancellationToken).ConfigureAwait(false)).Select(static s => new BackupSnapshotInfo(s.Name, s.SizeBytes, s.CreatedAt))];

    public Task<BackupVerificationInfo?> Verification(CancellationToken cancellationToken) =>
        Task.FromResult(litestream?.Verification is { } last
            ? new BackupVerificationInfo(last.Outcome.ToString(), LevelOf(last.Outcome), last.LastVerifiedAt, last.LastError)
            : null);

    private static BackupVerificationLevel LevelOf(LitestreamVerificationOutcome outcome) => outcome switch
    {
        LitestreamVerificationOutcome.Verified => BackupVerificationLevel.Verified,
        LitestreamVerificationOutcome.Failed => BackupVerificationLevel.Broken,
        _ => BackupVerificationLevel.Unknown,
    };
}
