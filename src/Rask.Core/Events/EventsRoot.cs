namespace Rask;

/// <summary>
///     Hands <see cref="Events" /> the provider it opens its scopes from when called outside any work.
/// </summary>
/// <remarks>
///     Registered as a singleton and resolved by the first <see cref="IEvents" /> the container builds, because
///     the <see cref="IServiceProvider" /> injected into a singleton is the container's root — whatever the
///     container is. A host is served by <see cref="EventsStart" /> too; a browser app and a test's bare
///     <c>ServiceCollection</c> start no hosted services, and are served by this alone.
/// </remarks>
internal sealed class EventsRoot
{
    public EventsRoot(IServiceProvider services) => Events.Start(services);
}
