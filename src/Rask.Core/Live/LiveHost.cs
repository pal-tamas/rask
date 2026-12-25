namespace Rask.Core.Live;

/// <summary>
///     Which host a piece of work belongs to: a singleton of each server host's services, so what one host publishes
///     reaches its own live pages and never another host's in the process.
/// </summary>
internal sealed class LiveHost
{
    /// <summary>The host whose services are <paramref name="services" />, or null for work no host's services run.</summary>
    internal static LiveHost? Of(IServiceProvider? services) => services?.GetService(typeof(LiveHost)) as LiveHost;
}
