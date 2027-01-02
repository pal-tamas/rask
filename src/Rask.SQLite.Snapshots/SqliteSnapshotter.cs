using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Rask.SQLite.Snapshots;

/// <summary>
/// Default <see cref="ISqliteSnapshotter"/>. Uses <see cref="SqliteConnection.BackupDatabase(SqliteConnection)"/>
/// (SQLite's Online Backup API) to produce a consistent copy of the live database while writers continue —
/// never an unsafe file copy — then hands it to the store and prunes.
/// </summary>
internal sealed partial class SqliteSnapshotter : ISqliteSnapshotter
{
    private readonly SqliteSnapshotOptions _options;
    private readonly ISqliteSnapshotStore _store;
    private readonly ILogger<SqliteSnapshotter> _logger;
    private readonly TimeProvider _clock;

    // The clock a snapshot is named by: the app's (Rask registers Clock.TimeProvider), else the system's.
    public SqliteSnapshotter(
        SqliteSnapshotOptions options, ISqliteSnapshotStore store, ILogger<SqliteSnapshotter> logger, TimeProvider? clock = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(logger);
        _options = options;
        _store = store;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<string> Snapshot(CancellationToken cancellationToken = default)
    {
        var databasePath = _options.DatabasePath
            ?? throw new InvalidOperationException($"{nameof(SqliteSnapshotOptions.DatabasePath)} is not set.");

        var stem = Path.GetFileNameWithoutExtension(databasePath);
        var snapshotName = SnapshotNames.For(stem, _clock.GetUtcNow());
        var tempPath = Path.Combine(Path.GetTempPath(), $"rask-snapshot-{Guid.NewGuid():N}.db");

        try
        {
            CreateConsistentCopy(databasePath, tempPath);
            await _store.Save(tempPath, snapshotName, cancellationToken).ConfigureAwait(false);
            await _store.Prune(_options.Retain, cancellationToken).ConfigureAwait(false);
            LogSnapshotCreated(_logger, snapshotName);
            return snapshotName;
        }
        finally
        {
            // SaveAsync normally moves the temp file away; delete it if anything failed before that.
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch (IOException)
                {
                    // Best effort — a leftover temp file is harmless.
                }
            }
        }
    }

    private void CreateConsistentCopy(string databasePath, string destinationPath)
    {
        // Unpooled, both: a pooled connection keeps its file open after Dispose, and every snapshot's destination is a new
        // path, so each would leave one more pool — a file handle on a snapshot already moved away — for the process's life.
        using var source = new SqliteConnection(Unpooled(databasePath));
        source.Open();

        // Let the backup ride out brief write locks instead of failing on a busy database.
        using (var pragma = source.CreateCommand())
        {
            var milliseconds = (long)Math.Round(_options.BusyTimeout.TotalMilliseconds, MidpointRounding.AwayFromZero);
#pragma warning disable S2077 // a PRAGMA takes no parameters; the value is an invariant-formatted integer
            pragma.CommandText = $"PRAGMA busy_timeout={milliseconds.ToString(CultureInfo.InvariantCulture)};";
#pragma warning restore S2077
            pragma.ExecuteNonQuery();
        }

        using var destination = new SqliteConnection(Unpooled(destinationPath));
        destination.Open();

        source.BackupDatabase(destination);
    }

    internal static string Unpooled(string path) =>
        new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString();

    [LoggerMessage(Level = LogLevel.Information, Message = "Created SQLite snapshot {SnapshotName}.")]
    private static partial void LogSnapshotCreated(ILogger logger, string snapshotName);
}
