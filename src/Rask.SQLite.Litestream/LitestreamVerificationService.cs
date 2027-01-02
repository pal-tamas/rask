using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Hosting.Shared;

namespace Rask.SQLite.Litestream;

/// <summary>
/// Hosted service that verifies the backup is restorable every
/// <see cref="LitestreamVerificationOptions.Interval"/> (and once at startup when
/// <see cref="LitestreamVerificationOptions.VerifyOnStartup"/> is set). Registered with the replication service, and
/// does nothing unless <see cref="LitestreamVerificationOptions.Enabled"/> is set — decided when it starts, because
/// the switch can come from <c>Rask:Litestream:Verification</c> — since every pass costs a real restore.
/// <para>
/// The verifier reports rather than throws, so this loop exists to schedule it and to make sure nothing
/// escaping it can stop the schedule — a backup problem never takes down the app it protects.
/// </para>
/// </summary>
internal sealed partial class LitestreamVerificationService : BackgroundService, IAsyncDisposable
{
    private readonly LitestreamOptions _options;
    private readonly ISqliteBackupVerifier _verifier;
    private readonly ILogger<LitestreamVerificationService> _logger;

    public LitestreamVerificationService(
        LitestreamOptions options,
        ISqliteBackupVerifier verifier,
        ILogger<LitestreamVerificationService> logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(verifier);
        ArgumentNullException.ThrowIfNull(logger);
        _options = options;
        _verifier = verifier;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Verification.Enabled)
        {
            return;
        }

        if (_options.Verification.VerifyOnStartup)
        {
            await TryVerifyAsync(stoppingToken).ConfigureAwait(false);
        }

        using var timer = new PeriodicTimer(_options.Verification.Interval);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            {
                await TryVerifyAsync(stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private async Task TryVerifyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _verifier.Verify(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Shutting down mid-verification — not an error.
        }
#pragma warning disable CA1031 // A failed check must not stop the schedule or crash the app — log and continue.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogVerificationThrew(_logger, ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Litestream backup verification threw; will retry on the next interval.")]
    private static partial void LogVerificationThrew(ILogger logger, Exception exception);

    /// <summary>Cancels the loop and waits for it to end, so nothing of it runs once the host's dispose has returned.</summary>
    /// <returns>The wait.</returns>
    public async ValueTask DisposeAsync()
    {
        await BackgroundServiceEnd.Awaited(this).ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}
