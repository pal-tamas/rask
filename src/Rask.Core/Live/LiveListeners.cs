using System.Runtime.CompilerServices;

namespace Rask.Core.Live;

/// <summary>
///     The mounted components of this process's live pages that handle a published event (they implement
///     <c>IEventHandler&lt;T&gt;</c>), and the delivery that hands each one the event in its own session.
/// </summary>
/// <remarks>
///     Weakly held, so a page that went without unmounting keeps nothing alive. An app none of whose components handle
///     an event never gets past <see cref="LiveEvents.Any" />, so mounting and unmounting cost it one read.
/// </remarks>
internal static class LiveListeners
{
    private static readonly ConditionalWeakTable<Component, LiveEvents.Listener[]> Listening = new();

    /// <summary>A component has mounted: one that handles an event starts hearing it.</summary>
    internal static void Mounted(Component component)
    {
        if (LiveEvents.Any && LiveEvents.Of(component.GetType()) is { } listeners)
        {
            Listening.AddOrUpdate(component, listeners);
        }
    }

    /// <summary>A component has unmounted: it hears nothing more.</summary>
    internal static void Unmounted(Component component)
    {
        if (LiveEvents.Any)
        {
            Listening.Remove(component);
        }
    }

    /// <summary>
    ///     Hands <paramref name="e" /> to the components mounted on <paramref name="page" /> that handle it, and to no other
    ///     page: a page under test hears what its test publishes to it, never what a test beside it publishes.
    /// </summary>
    /// <param name="page">The page whose listeners hear it.</param>
    /// <param name="e">The event.</param>
    internal static void DeliverOn(ILiveEventHost page, object e)
    {
        foreach (var (component, listeners) in Listening)
        {
            if (component.IsTornDown || !ReferenceEquals(component.RenderHandle, page))
            {
                continue;
            }

            foreach (var listener in listeners.Where(listener => listener.Event == e.GetType()))
            {
                page.DeliverLiveEvent(component, listener.Handle, e);
            }
        }
    }

    /// <summary>
    ///     Hands <paramref name="e" /> to every listener mounted in a live session of the publishing host
    ///     (<see cref="LiveEvents.Deliver" />) — of every host, for a publish no host's work makes.
    /// </summary>
    /// <param name="e">The event.</param>
    internal static void Deliver(object e)
    {
        var publisher = LiveHost.Of(Ambient.Services);
        foreach (var (component, listeners) in Listening)
        {
            if (component.IsTornDown || component.RenderHandle is not LiveSessionBase session
                || (publisher is not null && !ReferenceEquals(LiveHost.Of(session.Services), publisher)))
            {
                continue;
            }

            foreach (var listener in listeners.Where(listener => listener.Event == e.GetType()))
            {
                session.DeliverLiveEvent(component, listener.Handle, e);
            }
        }
    }
}
