using Rask.Core.Querying;

namespace Rask.Core.Live;

/// <summary>What a save outdated, read before the page is drawn for it.</summary>
internal abstract partial class LiveSessionBase
{
    private readonly Lock _outdatedGate = new();

    // The queries saves outdated, waiting for the page to be free to read them; null when no such read is coming.
    private List<ILiveQuery>? _outdated;

    /// <summary>
    ///     Whether what a save outdates here may be read first and the page drawn once, as the rows land. Not while a handler
    ///     has the session — the render that ends it shows the reader what they saved —, nor when the page's own walk or hook
    ///     saved, whose renders <see cref="RenderPace" /> counts, nor with nobody to draw for: those draw first, as anything
    ///     the page is told of does.
    /// </summary>
    internal bool MayReadBeforeDrawing =>
        !InHandlerScope && HasReader && LiveRenderContext.CurrentSync is null && HookOfThisPage is null;

    /// <summary>Whether somebody is there to draw for: a page between two connections reads when the next one attaches.</summary>
    private protected virtual bool HasReader => true;

    /// <summary>
    ///     Reads <paramref name="query" /> again as soon as no handler has the session, in the page's turn: what its lambda
    ///     reads off the page is never halfway through a change. What several saves outdate meanwhile is read once.
    /// </summary>
    internal void ReadBeforeDrawing(ILiveQuery query)
    {
        lock (_outdatedGate)
        {
            if (_outdated is { } waiting)
            {
                if (!waiting.Contains(query))
                {
                    waiting.Add(query);
                }

                return;
            }

            _outdated = [query];
        }

        // The session's work, as each of its renders is (RequestRender), and none of the save's.
        _ = SpawnedWork.StartFor(_who, static session => session.ReadOutdatedAsync(), this);
    }

    /// <summary>
    ///     Runs <paramref name="read" /> while no handler has the session, for a reader who may still be sent something; else
    ///     <paramref name="leave" />, and the page's next render reads.
    /// </summary>
    /// <param name="read">Starts the reads, and does not wait for them.</param>
    /// <param name="leave">Leaves them to the page's next render.</param>
    private protected virtual Task RunReadsAsync(Func<Task> read, Action leave) => read();

    private async Task ReadOutdatedAsync()
    {
        await RunReadsAsync(StartReadsAsync, LeaveReads).ConfigureAwait(false);

        // Of a session that ended meanwhile.
        LeaveReads();

        // What answered at once asked for its render while the reads were being started: one for all of it. The other half of
        // the handoff at _pendingRenderInScope.
        Interlocked.MemoryBarrier();
        if (_pendingRenderInScope)
        {
            _pendingRenderInScope = false;
            await RequestRender().ConfigureAwait(false);
        }
    }

    private void LeaveReads()
    {
        foreach (var query in TakeOutdated())
        {
            query.LeaveToTheNextRender();
        }
    }

    // At once where the page's turn is free, else on a thread of its own: this one is the saver's, which may hold what the
    // code whose turn it is waits for.
    private Task StartReadsAsync() => StartsReadsHere() ? Task.CompletedTask : StartReadsApartAsync();

    private bool StartsReadsHere()
    {
        using var turn = PageTurn.TryTake(_turn, "a read");
        if (turn.Missed)
        {
            return false;
        }

        StartReads();
        return true;
    }

    private async Task StartReadsApartAsync()
    {
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        using var turn = PageTurn.Take(_turn, by: null, "a read");
        StartReads();
    }

    private void StartReads()
    {
        // The saver's context is no place for what the reads go on to do: another page's handler would take its turn for them.
        var saver = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var reading = Task.WhenAll(TakeOutdated().Select(static query => query.ReadOutdated()));
            if (!reading.IsCompleted)
            {
                // They may be using what they resolved from the event's scope.
                Volatile.Write(ref _readsStillRunning, reading);
            }
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(saver);
        }
    }

    private ILiveQuery[] TakeOutdated()
    {
        lock (_outdatedGate)
        {
            var taken = _outdated;
            _outdated = null;
            return taken is null ? [] : [.. taken];
        }
    }
}
