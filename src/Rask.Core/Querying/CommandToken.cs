using Rask.Core.Live;

namespace Rask.Core.Querying;

/// <summary>
///     The cancellation a sent command runs under — the host's limit on the event that sent it and the app stopping — and
///     never the page's: a page that leaves drops the answer, not the write half-way.
/// </summary>
internal static class CommandToken
{
    // Cancellable, never cancelled. A token that cannot be cancelled at all would fall through Ambient.Or to the work in
    // progress's — the page's lifetime — the one thing a command must not answer to.
#pragma warning disable S2930 // Lives as long as the process and is never cancelled: there is no point at which to dispose it.
    private static readonly CancellationTokenSource Never = new();
#pragma warning restore S2930

    /// <summary>The app's stopping, as its host knows it; set by a host that has one.</summary>
    internal static Func<IServiceProvider?, CancellationToken?> AppStopped { get; set; } = static _ => null;

    /// <summary>The token for a command sent now, and what to dispose once it ends.</summary>
    internal static (CancellationTokenSource? Linked, CancellationToken Token) Start()
    {
        var stopped = AppStopped(Ambient.Services) ?? Never.Token;
        var limit = DispatchEventTokenScope.Host;
        if (!limit.CanBeCanceled)
        {
            return (null, stopped);
        }

        // Only an event with a HandlerTimeout pays for the link.
        var linked = CancellationTokenSource.CreateLinkedTokenSource(limit, stopped);
        return (linked, linked.Token);
    }
}
