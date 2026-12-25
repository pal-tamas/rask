using Microsoft.Extensions.Hosting;

namespace Rask;

/// <summary>
///     Hands <see cref="Events" /> the root provider when a host starts, before anything has been dispatched.
/// </summary>
/// <remarks>
///     <see cref="EventsRoot" /> covers every container, but only once something resolves a dispatcher. On a
///     server that could be the first request, which would leave a <c>Events.Publish</c> in a hosted service's
///     own startup with no app to reach. A host starts this first — and the hosted services it starts after this one, in
///     the same flow, keep publishing into this host and not into another one started in the process since.
/// </remarks>
internal sealed class EventsStart(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        Events.StartHost(services);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
