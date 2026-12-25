using Microsoft.Extensions.Hosting;

namespace Rask.Hosting.Shared;

/// <summary>
///     The end of a background service's loop, awaited: a host disposed without being stopped (a test's, a host whose
///     <c>StopAsync</c> was cut short) cancels the loop and waits for it, so nothing of it runs once the dispose returns.
/// </summary>
/// <remarks>
///     <see cref="BackgroundService.Dispose" /> only cancels its token and returns while the loop is still unwinding —
///     a poll's last query, a drain's last write — on a pool thread, beside whatever the caller does next. A service's
///     <c>DisposeAsync</c> calls <see cref="Awaited" />, and the container, disposing asynchronously as every host does,
///     prefers it.
/// </remarks>
internal static class BackgroundServiceEnd
{
    /// <summary>Cancels <paramref name="service" />'s loop and waits for it to end, whatever it ended with.</summary>
    public static async ValueTask Awaited(BackgroundService service)
    {
        service.Dispose();
        await (service.ExecuteTask ?? Task.CompletedTask).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
