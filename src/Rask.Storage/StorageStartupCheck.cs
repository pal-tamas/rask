using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Rask.Storage;

/// <summary>
/// Fails the boot on bad storage configuration, and warns of what it leaves unswept.
/// </summary>
/// <remarks>
/// Resolving <see cref="StorageRuntime"/> builds and validates the options, so a mistyped
/// <c>Rask__Storage__Provider</c> stops the app starting rather than surfacing on the first upload. File routes that
/// were never mapped are no matter of the start: an app may only ever use <see cref="IFiles.Download"/> behind its own
/// endpoint, so the first link made without them says so (<see cref="StorageRuntime.Linking"/>).
/// </remarks>
internal sealed partial class StorageStartupCheck(IServiceProvider services, ILogger<StorageStartupCheck> logger) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var runtime = services.GetRequiredService<StorageRuntime>();

        if (!SweepPolicy.MayDelete(runtime.Backend.Provider, runtime.Options.Prefix))
        {
            NoPrefix(logger, runtime.Backend.Provider);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Rask.Storage writes to {Provider} with no Rask__Storage__Prefix, so the orphan sweep only reports what it would "
            + "remove: a bucket is easily shared, and without a prefix it cannot tell this app's files from another "
            + "environment's. Set Rask__Storage__Prefix (for example \"myapp/\") to let it clean up.")]
    private static partial void NoPrefix(ILogger logger, StorageProvider provider);
}
