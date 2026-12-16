using Microsoft.Extensions.Hosting;

namespace Rask;

/// <summary>
///     Hands <see cref="Events" /> the root provider when a host starts, before anything has been dispatched.
/// </summary>
/// <remarks>
///     <see cref="EventsRoot" /> covers every container, but only once something resolves a dispatcher. On a
///     server that could be the first request, which would leave a <c>Events.Publish</c> in a hosted service's
///     own startup with no app to reach. A host starts this first.
/// </remarks>
internal sealed class EventsStart(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        Events.Start(services);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
