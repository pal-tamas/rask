using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Rask.Storage.Backends;
using Rask.Storage.Serving;

namespace Rask.Storage;

/// <summary>
/// The resolved pieces the file routes, <see cref="IFiles"/> and the sweep share. Resolving it validates the
/// configuration, which the startup check does at boot.
/// </summary>
internal sealed partial class StorageRuntime(
    StorageOptions options,
    IBlobBackend backend,
    TemporaryUrlProtector protector,
    TimeProvider time,
    ILogger<StorageRuntime> logger,
    IWebHostEnvironment? webHost = null)
{
    private volatile bool _endpointsMapped;
    private int _toldUnmapped;

    public StorageOptions Options { get; } = options;

    public IBlobBackend Backend { get; } = backend;

    public TemporaryUrlProtector Protector { get; } = protector;

    public TimeProvider Time { get; } = time;

    public ILogger Logger { get; } = logger;

    /// <summary>Set by <c>MapRaskStorage</c>, so the first link made without it can say that it answers 404.</summary>
    public bool EndpointsMapped
    {
        get => _endpointsMapped;
        set => _endpointsMapped = value;
    }

    /// <summary>
    /// A link to the file routes is being made: a web app that mapped none is told so, at the first one. A worker beside
    /// the web app makes links that one answers.
    /// </summary>
    public void Linking()
    {
        if (webHost is not null && !EndpointsMapped && Interlocked.Exchange(ref _toldUnmapped, 1) == 0)
        {
            LinkedUnmapped(Logger);
        }
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "A stored file's link was made, but MapRaskStorage() was never called, so links from Files.Url(...) and "
            + "Files.Share(...) will answer 404. Add app.MapRaskStorage(); after app.MapRask<App>();.")]
    private static partial void LinkedUnmapped(ILogger logger);
}
