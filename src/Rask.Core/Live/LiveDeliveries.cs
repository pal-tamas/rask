using Rask.Core.Diagnostics;
using Rask.Core.Querying;

namespace Rask.Core.Live;

/// <summary>
///     The published events a session's components are still to handle (<see cref="LiveListeners" />), and the run that
///     hands them over: in the order published, in batches — every handler queued, one after another under the
///     session's lock, then one render.
/// </summary>
/// <remarks>
///     <para>
///         One delivery per lock and render fell behind without end once a render took longer than the events came:
///         TA, 2026-12-22, a 4000-record pump download published a record every few milliseconds, each render of the
///         pumps page took 1-2.6 s, and an event that mattered reached the page 45 s after it was published. A batch
///         draws what its handlers changed once, so a page is never more than one batch behind what was published.
///     </para>
///     <para>
///         A batch runs at most <see cref="PerBatch" /> handlers, and ends after the one in progress when the reader
///         presses something: a press waits for that handler and one render, never for the rest. A query a batch's events read again on (<c>.On&lt;E&gt;()</c>) is read once, after the
///         batch's last handler and before its render, however many of them it hears (<see cref="OweRead" />).
///     </para>
/// </remarks>
internal sealed class LiveDeliveries(ILiveEventHost session)
{
    /// <summary>The most handlers one batch runs.</summary>
    internal const int PerBatch = 64;

    private readonly Lock _gate = new();
    private readonly Queue<Delivery> _queued = new();

    // The run handing the queue over, or the last one; replaced only when a run starts on an empty queue.
    private Task _running = Task.CompletedTask;
    private bool _draining;

    // The queries the batch's events outdated, each read once as the batch's handlers are done. Under _gate.
    private List<ILiveQuery>? _owedReads;
    private volatile bool _handling;

    /// <summary>Completes once every event queued so far has been handed over.</summary>
    internal Task Delivered
    {
        get
        {
            lock (_gate)
            {
                return _running;
            }
        }
    }

    /// <summary>A batch's handlers are running: a query its events outdate is read once they are done.</summary>
    internal bool Handling => _handling;

    // Open Gathering() scopes: while any is, what is queued waits for the last to end, and is one run's.
    private int _gathering;

    /// <summary>
    ///     Queues <paramref name="e" /> for <paramref name="listener" />, behind every delivery queued before it. The run
    ///     starts in the caller's flow, never inline on its thread: a live session has suppressed the flow, so it starts
    ///     with none of the publisher's; a page under test starts it in the test's own.
    /// </summary>
    internal void Enqueue(Component listener, Func<object, object, Task> handle, object e)
    {
        lock (_gate)
        {
            _queued.Enqueue(new Delivery(listener, handle, e));
            if (_gathering == 0)
            {
                StartUnderGate();
            }
        }
    }

    /// <summary>
    ///     Holds the run back until the returned scope ends, so every delivery queued inside it is in the queue before the
    ///     run takes the first: events published together are one batch.
    /// </summary>
    /// <returns>The scope; its end starts the run.</returns>
    internal IDisposable Gathering()
    {
        lock (_gate)
        {
            _gathering++;
        }

        return new GatheringScope(this);
    }

    private void EndGathering()
    {
        lock (_gate)
        {
            if (--_gathering == 0 && _queued.Count > 0)
            {
                StartUnderGate();
            }
        }
    }

    private void StartUnderGate()
    {
        if (_draining)
        {
            return;
        }

        _draining = true;
        _running = Task.Run(DrainAsync, CancellationToken.None);
    }

    /// <summary>
    ///     Reads <paramref name="query" /> again once the batch's handlers are done, before its render — once, however
    ///     many of its events it hears.
    /// </summary>
    internal void OweRead(ILiveQuery query)
    {
        lock (_gate)
        {
            _owedReads ??= [];
            if (!_owedReads.Contains(query))
            {
                _owedReads.Add(query);
            }
        }
    }

    private async Task DrainAsync()
    {
        while (AnyQueued())
        {
            // Whether the host ran the batch it was handed: one it refused — the session ended, its reader may no longer
            // be pushed to — is dropped, as a delivery the host refused always was.
            var ran = false;
            try
            {
                await session.RunDeliveriesAsync(() =>
                {
                    ran = true;
                    return RunBatchAsync();
                }).ConfigureAwait(false);
            }
#pragma warning disable CA1031 // A batch whose render fails must not stop the next one: reported.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                Report(ex);
            }

            if (!ran)
            {
                DropBatch();
            }
        }
    }

    // Under the session's lock, as one event of the session's: the deliveries queued, one after another and each
    // isolated, then the reads the handlers owed; the host renders once after it. Taken one at a time, so one queued
    // while the batch runs joins it, and a press that comes waits for the handler in progress and the render, never for
    // the rest of the batch.
    private async Task RunBatchAsync()
    {
        _handling = true;
        try
        {
            for (var handled = 0; handled < PerBatch && TakeNext(first: handled == 0) is { } delivery; handled++)
            {
                // Each event's services are its own — a DbContext per delivery, as when each was an event of its own —
                // and the last one's stay for the render, as they always did.
                if (handled > 0)
                {
                    session.EndEvent();
                }

                try
                {
                    await delivery.Listener.HandleLiveEvent(delivery.Handle, delivery.Event, session.EventServices)
                        .ConfigureAwait(false);
                }
#pragma warning disable CA1031 // One page's delivery that fails must not stop the next one: reported.
                catch (Exception ex)
#pragma warning restore CA1031
                {
                    Report(ex);
                }

                if (session.ReaderEventsQueued)
                {
                    break;
                }
            }
        }
        finally
        {
            _handling = false;
        }

        await ReadOwedAsync().ConfigureAwait(false);
    }

    private async Task ReadOwedAsync()
    {
        ILiveQuery[] owed;
        lock (_gate)
        {
            if (_owedReads is not { Count: > 0 } reads)
            {
                return;
            }

            owed = [.. reads];
            reads.Clear();
        }

        try
        {
            await Task.WhenAll(owed.Select(static query => query.ReadOwed())).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // A read lands its fault on its query; one that escapes must not stop the render.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Report(ex);
        }
    }

    // The run goes on while anything is queued; it ends, under the gate, on a queue it found empty — so an event queued
    // after that starts a run of its own, and Delivered never completes with one still waiting.
    private bool AnyQueued()
    {
        lock (_gate)
        {
            if (_queued.Count > 0)
            {
                return true;
            }

            _draining = false;
            return false;
        }
    }

    // The next delivery — unless an earlier handler of the batch may have taken its component off the page. Before
    // batches every delivery was rendered before the next ran, and the render that hid a component unmounted it, so its
    // later deliveries found it torn down and were dropped. In a batch nothing renders between handlers: a component
    // hidden by an earlier one is still mounted, and its handler would run, saves, toasts and all, for a component
    // about to leave. So a delivery under a component a handler has changed ends the batch: it is the first of the next
    // one, after the render, which drops it if that render removed its component (Component.HandleLiveEvent).
    // Only this run takes from the queue, and Enqueue only adds behind: what was peeked is what is dequeued.
    private Delivery? TakeNext(bool first)
    {
        Delivery delivery;
        lock (_gate)
        {
            if (!_queued.TryPeek(out delivery))
            {
                return null;
            }
        }

        if (!first && !session.ListenerStaysThroughRender(delivery.Listener))
        {
            return null;
        }

        lock (_gate)
        {
            return _queued.Dequeue();
        }
    }

    // What a batch the host refused would have handled: dropped.
    private void DropBatch()
    {
        lock (_gate)
        {
            var dropped = Math.Min(_queued.Count, PerBatch);
            for (var i = 0; i < dropped; i++)
            {
                _queued.Dequeue();
            }
        }
    }

    private static void Report(Exception ex) =>
        RaskDiagnostics.Report(RaskLogLevel.Error, "Rask.Live", "Rask Live: delivering a published event threw", ex);

    private sealed class GatheringScope(LiveDeliveries deliveries) : IDisposable
    {
        private int _ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _ended, 1) == 0)
            {
                deliveries.EndGathering();
            }
        }
    }

    private readonly record struct Delivery(Component Listener, Func<object, object, Task> Handle, object Event);
}
