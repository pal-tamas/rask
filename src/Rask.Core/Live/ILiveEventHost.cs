using Rask.Core.Querying;

namespace Rask.Core.Live;

/// <summary>
///     What a page's components hear published events through (<see cref="LiveListeners" />, <see cref="LiveDeliveries" />):
///     a live session, or a page under test (Rask.Testing's <c>Rendered</c>), so a test hands an event over the same run.
/// </summary>
internal interface ILiveEventHost
{
    /// <summary>The services of the delivery in progress.</summary>
    IServiceProvider EventServices { get; }

    /// <summary>The reader's own events wait their turn: a batch of deliveries ends early for them.</summary>
    bool ReaderEventsQueued { get; }

    /// <summary>A batch of published events is being handled: a query they outdate is read once its handlers are done.</summary>
    bool HandlingLiveEvents { get; }

    /// <summary>Queues <paramref name="e" /> for <paramref name="listener" />, mounted on this page, behind what was queued before it.</summary>
    /// <param name="listener">The component that hears it.</param>
    /// <param name="handle">Its handler.</param>
    /// <param name="e">The event.</param>
    void DeliverLiveEvent(Component listener, Func<object, object, Task> handle, object e);

    /// <summary>Reads <paramref name="query" /> once the batch of published events in progress has been handled.</summary>
    /// <param name="query">The query an event of the batch outdated.</param>
    void OweReadAfterLiveEvents(ILiveQuery query);

    /// <summary>Runs a batch of deliveries as one event of the page: its handlers, then one render.</summary>
    /// <param name="batch">The batch's handlers.</param>
    /// <returns>The batch and its render.</returns>
    Task RunDeliveriesAsync(Func<Task> batch);

    /// <summary>Ends the delivery in progress, before the batch's next one: its services are disposed.</summary>
    void EndEvent();

    /// <summary>Whether <paramref name="listener" /> is sure to be on the page after the render the batch owes.</summary>
    /// <param name="listener">The component the next delivery is for.</param>
    /// <returns><c>false</c> when a component above it has changed, and the render decides.</returns>
    bool ListenerStaysThroughRender(Component listener);
}
