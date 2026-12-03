using Microsoft.Extensions.Logging;

namespace Rask.Backups;

/// <summary>
/// Takes a backup and sends it off the box: the provider writes it into the staging directory
/// (<see cref="IDatabaseBackups.BackUp"/>), then everything waiting there goes to the destination, oldest first, and
/// leaves the box once the destination holds it. Shared by the schedule, <c>rask db backup</c> and <c>rask deploy</c>'s
/// pre-deploy backup — one way a backup is made, whoever asks.
/// </summary>
internal sealed partial class BackupRunner(
    IDatabaseBackups backups,
    BackupStaging staging,
    IBackupDestination? destination,
    DatabaseBackupOptions options,
    HttpClient http,
    TimeProvider clock,
    ILogger<BackupRunner> logger)
{
    /// <summary>The database backed up.</summary>
    public string Database => backups.Database;

    /// <summary>Where backups go, or null when they stay in the staging directory.</summary>
    public IBackupDestination? Destination => destination;

    /// <summary>The staging directory.</summary>
    public BackupStaging Staging => staging;

    /// <summary>
    /// Takes one backup of <paramref name="kind"/> and sends what waits; answers what was taken and whether everything
    /// waiting reached the destination. A <see cref="BackupKind.Copy"/> leaves the schedule's state as it was.
    /// </summary>
    public async Task<(BackupName Taken, bool AllSent)> Take(BackupKind kind, string? label, CancellationToken cancellationToken)
    {
        using var held = await BackupState.Lock(staging, Database, clock, cancellationToken).ConfigureAwait(false);
        var taken = await backups.BackUp(kind, label, cancellationToken).ConfigureAwait(false);
        LogTaken(logger, taken.File);
        if (taken.Kind != BackupKind.Copy)
        {
            var state = BackupState.Read(staging, Database);
            state.Log = taken.Taken;
            if (taken.Kind == BackupKind.Full)
            {
                state.Full = taken.Taken;
            }

            state.Write(staging, Database);
        }

        var sent = await Ship(cancellationToken).ConfigureAwait(false);
        return (taken, sent);
    }

    /// <summary>
    /// Sends every backup waiting in the staging directory, oldest first, stopping at the first that fails — it and all
    /// after it go with the next run. True when nothing is left waiting (or there is no destination to send to).
    /// </summary>
    public async Task<bool> Ship(CancellationToken cancellationToken)
    {
        if (destination is null)
        {
            return true;
        }

        foreach (var waiting in staging.Waiting(Database))
        {
            try
            {
                var file = new FileStream(staging.Local(waiting.File), FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, useAsync: true);
                await using (file.ConfigureAwait(false))
                {
                    await destination.Add(waiting.Path, file, cancellationToken).ConfigureAwait(false);
                }

                staging.Delete(waiting.File);
                LogSent(logger, waiting.File, destination.Describe);
            }
            catch (Exception e) when ((e is IOException or HttpRequestException or UnauthorizedAccessException or InvalidOperationException
                                           or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
            {
                LogNotSent(logger, e, waiting.File, destination.Describe);
                return false;
            }
        }

        if (destination.Prunes)
        {
            var pruned = await destination.Prune(Database + "/", clock.GetUtcNow() - options.Retention, cancellationToken).ConfigureAwait(false);
            if (pruned > 0)
            {
                LogPruned(logger, pruned, options.Retention);
            }
        }

        return true;
    }

    /// <summary>Pings <see cref="DatabaseBackupOptions.Heartbeat"/>, when set: a scheduled run that left nothing unsent.</summary>
    public async Task Beat(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.Heartbeat))
        {
            return;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            using var response = await http.GetAsync(new Uri(options.Heartbeat), timeout.Token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                LogHeartbeatRefused(logger, (int)response.StatusCode);
            }
        }
        catch (Exception e) when ((e is HttpRequestException or TaskCanceledException) && !cancellationToken.IsCancellationRequested)
        {
            // The heartbeat's silence is what tells; a missed ping is that, and nothing more.
            LogHeartbeatFailed(logger, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Backed up the database to {File}.")]
    private static partial void LogTaken(ILogger logger, string file);

    [LoggerMessage(Level = LogLevel.Information, Message = "Sent {File} to {Destination}.")]
    private static partial void LogSent(ILogger logger, string file, string destination);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not send {File} to {Destination}; it stays on the box and goes with the next run.")]
    private static partial void LogNotSent(ILogger logger, Exception exception, string file, string destination);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} backup(s) older than {Retention} from the destination.")]
    private static partial void LogPruned(ILogger logger, int count, TimeSpan retention);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The backup heartbeat answered HTTP {Status}.")]
    private static partial void LogHeartbeatRefused(ILogger logger, int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not ping the backup heartbeat.")]
    private static partial void LogHeartbeatFailed(ILogger logger, Exception exception);
}
