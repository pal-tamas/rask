using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Rask.Hosting.Shared;

namespace Rask.SQLite.Litestream;

/// <summary>
///     Backup of the SQLite file while the app runs: Litestream copies it to object storage as it changes, and snapshots keep a
///     whole copy on disk every few hours. A lost machine costs seconds of writes.
/// </summary>
/// <remarks>
///     <para>
///         Name a place for the copy and the app does the rest: <c>rask deploy --env
///         "Rask:Litestream:ReplicaUrl=s3://my-bucket/app"</c>. The URL may also be <c>gcs://</c>, <c>abs://</c> (Azure Blob) or
///         <c>file://</c>. A <c>RaskApp</c> starts Litestream only when it is set, and restores the file from the copy before
///         anything opens it when the machine has none; a file that exists is never replaced. The settings are the tables on this
///         page. A host wired by hand calls <c>AddRaskSqliteLitestream()</c> and, before the database is opened,
///         <c>await app.Services.RestoreSqliteFromLitestream()</c>. The binary must be there: a scaffolded app copies it into its
///         image, elsewhere set <c>ExecutablePath</c>.
///     </para>
///     <para><b>Running is not restorable</b></para>
///     <para>
///         <c>LitestreamStatus.Current</c> says whether the process runs. It cannot see a copy that goes to the wrong prefix or
///         credentials that turned read-only. With <c>Verification</c> on, a pass writes a marker row, restores the copy to a
///         temporary folder and looks for the row. The outcome is on <c>LitestreamStatus.Verification</c>, which is <c>null</c>
///         until a pass has run:
///     </para>
///     <list type="table">
///         <listheader><term>Outcome</term><description>Means</description></listheader>
///         <item><term><c>Verified</c></term><description>the copy held the marker; <c>LastVerifiedAt</c> is when</description></item>
///         <item><term><c>Inconclusive</c></term><description>the marker had not arrived in time: lag, not a broken backup</description></item>
///         <item><term><c>Failed</c></term><description>the restore failed or lacked the marker: alert on this</description></item>
///         <item><term><c>Skipped</c></term><description>no single database to probe, or no file yet</description></item>
///     </list>
///     <para>
///         Every pass is a real download, so it runs daily. Alert on a <c>LastVerifiedAt</c> that stops moving.
///     </para>
///     <para><b>Snapshots</b></para>
///     <para>
///         In a <c>RaskApp</c> with SQLite a consistent copy is taken every <c>Interval</c> and the newest <c>Retain</c> are kept,
///         named <c>{database}-{yyyyMMdd-HHmmssfff}.db</c>. Each is a whole database you can open, move or hand to a colleague. Take
///         one before a migration you doubt with <c>await snapshotter.Snapshot()</c> on an <c>ISqliteSnapshotter</c>. To send them
///         to object storage, register your own <c>ISqliteSnapshotStore</c> and override <c>List</c>. A host wired by hand calls
///         <c>AddRaskSqliteSnapshots()</c>. On PostgreSQL and SQL Server there is no file to copy: see
///         <see href="https://rask.sh/docs/guides/database-backups/">Database backups</see>.
///     </para>
///     <para><b>One machine writes</b></para>
///     <para>
///         A platform whose new container boots on an empty disk and restores while the old one still serves loses what the old
///         one writes after that: Azure App Service restarts, rolling updates on Kubernetes. Use a server database there. In
///         Docker, keep the file on a named volume and run one replica.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Trusting a backup nobody restored, and leaving the snapshots where they start. <c>DestinationDirectory</c> is
///         <c>snapshots</c> beside the process, which in a deployed container is inside it, and the next deploy replaces it with
///         every copy. Set <c>--env Rask:Snapshots:DestinationDirectory=/data/snapshots</c>, turn <c>Verification</c> on, and
///         watch <c>LastVerifiedAt</c>.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Rask.SQLite.Litestream;
///
/// public sealed class BackupHealth(LitestreamStatus status)
/// {
///     // Replicating is not enough: the last pass must not have failed either.
///     public bool Healthy =>
///         status.Current.IsReplicating
///         && status.Verification is not { Outcome: LitestreamVerificationOutcome.Failed };
///
///     public DateTimeOffset? LastRestoreProven => status.Verification?.LastVerifiedAt;
/// }
///     ]]></code>
///     <code lang="json"><![CDATA[
/// {
///   "Rask": {
///     "Litestream": {
///       "ReplicaUrl": "s3://my-bucket/app",
///       "Verification": { "Enabled": true, "Interval": "1.00:00:00" }
///     },
///     "Snapshots": { "DestinationDirectory": "/data/snapshots", "Retain": 14 }
///   }
/// }
///     ]]></code>
/// </example>
/// <page address="sqlite-backups" title="Continuous backup and snapshots" group="Deploy &amp; operate" order="15" steps="none" search="Litestream backup, restore and snapshots for SQLite" description="Copy the SQLite file to object storage as it changes, keep scheduled snapshots, restore on a new machine, and prove the copy restores before you need it." />
public static class LitestreamServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Litestream restorer and the background replication service. The options read the
    /// <c>Rask:Litestream</c> configuration section first and then <paramref name="configure"/>, so code wins; at
    /// least a <see cref="LitestreamOptions.ReplicaUrl"/> (or a <see cref="LitestreamOptions.ConfigPath"/>) is
    /// required, and <see cref="LitestreamOptions.DatabasePath"/> defaults to the file named by
    /// <c>Rask:ConnectionStrings:App</c>. Call
    /// <see cref="LitestreamStartupExtensions.RestoreSqliteFromLitestream"/> after
    /// <c>Build()</c> and before opening the database to restore on a fresh host. Idempotent.
    /// <para>
    /// Also registers <see cref="LitestreamStatus"/>, a singleton reporting whether replication is currently
    /// running and how often it has restarted.
    /// </para>
    /// </summary>
    public static IServiceCollection AddRaskSqliteLitestream(
        this IServiceCollection services,
        Action<LitestreamOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Idempotent: a second call is a no-op so the replication service isn't registered twice.
        if (!services.AddRaskOptions<LitestreamOptions>(
                "Rask:Litestream", static (section, o) => section.Bind(o), configure, static o => o.Validate()))
        {
            return services;
        }

        // The database being replicated is the app's own unless something said otherwise. PostConfigure, so a path
        // from the section or the callback wins and validation still sees the result.
        services.AddOptions<LitestreamOptions>().PostConfigure<IServiceProvider>(static (o, sp) =>
            o.DatabasePath = string.IsNullOrEmpty(o.DatabasePath) ? AppDatabasePath(sp) ?? o.DatabasePath : o.DatabasePath);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<LitestreamStatus>();
        services.TryAddSingleton<ILitestreamExecutor, CliWrapLitestreamExecutor>();
        services.TryAddSingleton<LitestreamRestorer>();
        services.AddHostedService<LitestreamReplicationService>();

        // Registered whether or not the schedule runs, so an operator endpoint can verify on demand
        // without opting into a recurring restore. The schedule itself checks Verification.Enabled when it
        // starts — it can come from Rask:Litestream:Verification, which is not readable any earlier — because
        // only the schedule spends egress on its own.
        services.TryAddSingleton<ISqliteBackupVerifier, LitestreamVerifier>();
        services.AddHostedService<LitestreamVerificationService>();

        return services;
    }

    // The file behind Rask:ConnectionStrings:App, or null when there is none. Rask.SQLite.Snapshots carries the same
    // two lines: sharing them through InternalsVisibleTo would put a second copy of the source-linked options helper
    // in sight of this assembly.
    private static string? AppDatabasePath(IServiceProvider services)
    {
        if (services.GetService<IConfiguration>()?["Rask:ConnectionStrings:App"] is not { Length: > 0 } connectionString)
        {
            return null;
        }

        try
        {
            return new SqliteConnectionStringBuilder(connectionString).DataSource;
        }
        catch (ArgumentException)
        {
            // Not a SQLite connection string — an app on another database. There is no file to derive, so validation
            // reports DatabasePath under Rask:Litestream instead of the parser's "Keyword not supported" naming neither.
            return null;
        }
    }
}
