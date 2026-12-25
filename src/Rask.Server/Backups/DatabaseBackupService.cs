using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Hosting.Shared;

namespace Rask.Backups;

/// <summary>
/// The schedule, in the app: SQL Server Express has no Agent, and a box should need no cron, so the app takes its own
/// backups — a whole one every <see cref="DatabaseBackupOptions.FullEvery"/>, the log every
/// <see cref="DatabaseBackupOptions.LogEvery"/> in between — sends them, and pings the heartbeat after every run that left
/// nothing unsent. When each was last taken is kept beside them (<see cref="BackupState"/>), so a deploy neither restarts
/// the schedule nor, with two colours up at once, doubles it. A failure is logged and the schedule goes on.
/// </summary>
internal sealed partial class DatabaseBackupService(
    BackupRunner runner,
    BackupRestorer restorer,
    DatabaseBackupOptions options,
    TimeProvider clock,
    ILogger<DatabaseBackupService> logger) : BackgroundService, IAsyncDisposable
{
    /// <summary>How often the schedule looks at what is due — the grain of <see cref="DatabaseBackupOptions.LogEvery"/>.</summary>
    internal static readonly TimeSpan Tick = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick, clock);
        try
        {
            do
            {
                await RunDue(stoppingToken).ConfigureAwait(false);
            }
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    /// <summary>Takes what is due, if anything; then verifies, when that is due.</summary>
    internal async Task RunDue(CancellationToken cancellationToken)
    {
        try
        {
            var state = BackupState.Read(runner.Staging, runner.Database);
            if (Due(state, clock.GetUtcNow(), options) is { } kind)
            {
                var (_, sent) = await runner.Take(kind, label: null, cancellationToken).ConfigureAwait(false);
                if (sent)
                {
                    await runner.Beat(cancellationToken).ConfigureAwait(false);
                }
            }

            if (VerifyDue(state, clock.GetUtcNow(), options))
            {
                var check = await restorer.Verify(_ => { }, cancellationToken).ConfigureAwait(false);
                var report = string.Join(" ", check.Lines());
                LogVerified(logger, check.Whole, report);
            }
        }
#pragma warning disable CA1031 // A failed backup must not stop the schedule or crash the app: logged, and the next tick tries again.
        catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogFailed(logger, e);
        }
    }

    /// <summary>What is due at <paramref name="now"/>: a whole backup, a log one, or nothing.</summary>
    internal static BackupKind? Due(BackupState state, DateTimeOffset now, DatabaseBackupOptions options)
    {
        if (state.Full is not { } full || now - full >= options.FullEvery)
        {
            return BackupKind.Full;
        }

        var last = state.Log is { } log && log > full ? log : full;
        return now - last >= options.LogEvery ? BackupKind.Log : null;
    }

    /// <summary>Whether a verification is due: only when one is scheduled, and the app holds the read SAS it needs.</summary>
    internal static bool VerifyDue(BackupState state, DateTimeOffset now, DatabaseBackupOptions options) =>
        options.VerifyEvery is { } every
        && !string.IsNullOrWhiteSpace(options.ReadSas)
        && (state.Verified is not { } verified || now - verified >= every);

    [LoggerMessage(Level = LogLevel.Error, Message = "The scheduled database backup failed; the next tick tries again.")]
    private static partial void LogFailed(ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Verified the newest backup (whole: {Whole}): {Report}")]
    private static partial void LogVerified(ILogger logger, bool whole, string report);

    /// <summary>Cancels the loop and waits for it to end, so nothing of it runs once the host's dispose has returned.</summary>
    /// <returns>The wait.</returns>
    public async ValueTask DisposeAsync()
    {
        await BackgroundServiceEnd.Awaited(this).ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}
