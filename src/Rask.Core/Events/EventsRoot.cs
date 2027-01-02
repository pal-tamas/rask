namespace Rask;

/// <summary>
///     One container's place among those <see cref="Events" /> can publish into when called outside any work: taken when
///     it is built, given back when the container is disposed.
/// </summary>
/// <remarks>
///     Registered as a singleton and resolved by the first <see cref="IEvents" /> the container builds, because
///     the <see cref="IServiceProvider" /> injected into a singleton is the container's root — whatever the
///     container is. A host is served by <see cref="EventsStart" /> too; a browser app and a test's bare
///     <c>ServiceCollection</c> start no hosted services, and are served by this alone.
/// </remarks>
internal sealed class EventsRoot : IDisposable
{
    private volatile bool _gone;

    public EventsRoot(IServiceProvider services)
    {
        Services = services;
        Events.Add(this);
    }

    public IServiceProvider Services { get; }

    /// <summary>The container is disposed, so nothing can be published into it any more.</summary>
    public bool IsGone => _gone;

    public void Dispose()
    {
        _gone = true;
        Events.Remove(this);
    }
}
