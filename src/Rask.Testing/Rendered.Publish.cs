using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Querying;
using Rask.Core.Routing;

namespace Rask.Testing;

public partial class Rendered : ILiveEventHost
{
    // The published events this page's components are still to handle: made on the first publish, as a session's are.
    private LiveDeliveries? _deliveries;

    private LiveDeliveries Deliveries
    {
        get
        {
            if (Volatile.Read(ref _deliveries) is { } deliveries)
            {
                return deliveries;
            }

            var made = new LiveDeliveries(this);
            return Interlocked.CompareExchange(ref _deliveries, made, null) ?? made;
        }
    }

    /// <summary>
    ///     Publishes <paramref name="events" /> to this page as a live page hears them, then returns the new
    ///     <see cref="Html" />: every component on it that handles one (<c>void On(E e)</c>) runs it, and the page renders.
    /// </summary>
    /// <remarks>
    ///     <code>
    ///     var bell = Render(() => LoadNotices, services);
    ///
    ///     await bell.Publish(new LoadMoved(batch, tenant, user));
    ///
    ///     bell.Shows("Betöltés kész");
    ///     </code>
    ///     <para>
    ///         It takes the path a published event takes to an open page: each handler in turn, each with its own
    ///         services and its own failure, then one render for the batch. Events published in one call are one batch and
    ///         one render. A component an earlier handler of the batch takes off the page hears nothing more, and a query
    ///         that reads again on an event (<c>.On&lt;E&gt;()</c>) reads once. Inside a <c>Db.Transaction</c> the page
    ///         hears them once it commits — the transaction's <c>await</c> returns after the render — and never on a
    ///         rollback.
    ///     </para>
    ///     <para>
    ///         Only this page hears them: the handlers that run in memory or from the outbox do not run, and no other page
    ///         does — a test beside this one never hears this one's events. A plain <c>Events.Publish</c> reaches no page
    ///         under test.
    ///     </para>
    /// </remarks>
    /// <param name="events">The events, in the order published.</param>
    /// <returns>The page's markup once its components have handled the events, or as it is while a transaction holds them.</returns>
    public Task<string> Publish(params IEvent[] events)
    {
        ArgumentNullException.ThrowIfNull(events);
        if (events.Any(static e => e is null))
        {
            throw new ArgumentException("Every event published must be one: the list holds a null.", nameof(events));
        }

        return Published([.. events]);
    }

    private async Task<string> Published(IEvent[] events)
    {
        await LiveEvents.AfterCommit(() => Reach(events)).ConfigureAwait(false);
        return Html;
    }

    // Every event queued for this page's listeners before the run starts, so they are one batch; done once it has rendered.
    private Task Reach(IEvent[] events)
    {
        using (Deliveries.Gathering())
        {
            foreach (var e in events)
            {
                LiveEvents.Outdate(e);
                LiveListeners.DeliverOn(this, e);
            }
        }

        return Deliveries.Delivered;
    }

    // The test's own services answer every delivery, as they answer its clicks.
    IServiceProvider ILiveEventHost.EventServices => _services;

    // The test awaits the publish: nothing of the reader's waits behind the batch.
    bool ILiveEventHost.ReaderEventsQueued => false;

    bool ILiveEventHost.HandlingLiveEvents => Volatile.Read(ref _deliveries) is { Handling: true };

    // Queued in the test's flow — its tenant, its database, its user — as a click runs in it.
    void ILiveEventHost.DeliverLiveEvent(Component listener, Func<object, object, Task> handle, object e) =>
        Deliveries.Enqueue(listener, handle, e);

    void ILiveEventHost.OweReadAfterLiveEvents(ILiveQuery query) => Deliveries.OweRead(query);

    // A batch is one event of the page, as a click is: its handlers inside the navigator's handler scope, then one render.
    async Task ILiveEventHost.RunDeliveriesAsync(Func<Task> batch)
    {
        using (((Navigator)_services.GetService(typeof(Navigator))!).EnterHandler())
        {
            await batch().ConfigureAwait(false);
        }

        Render();
    }

    // The test's services are one scope for the whole test: nothing to end between two deliveries.
    void ILiveEventHost.EndEvent()
    {
    }

    bool ILiveEventHost.ListenerStaysThroughRender(Component listener)
    {
        var parents = new Dictionary<Component, Component>(ReferenceEqualityComparer.Instance);
        _root.MapParents(parents);
        return _root.StaysThroughRender(listener, parents);
    }
}
