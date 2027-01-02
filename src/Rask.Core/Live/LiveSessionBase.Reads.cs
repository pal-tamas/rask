using System.Diagnostics.CodeAnalysis;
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
    ///     the page is told of does. So does a save made while the page is drawn: a page saved faster than it can be shown is
    ///     told by exactly these, and slowed.
    /// </summary>
    internal bool MayReadBeforeDrawing =>
        (!InHandlerScope || _startingReads) && HasReader && LiveRenderContext.CurrentSync is null && HookOfThisPage is null;

    /// <summary>Whether somebody is there to draw for: a page between two connections reads when the next one attaches.</summary>
    private protected virtual bool HasReader => true;

    /// <summary>
    ///     Reads <paramref name="query" /> again as soon as no handler has the session, in the page's turn: what its lambda
    ///     reads off the page is never halfway through a change. What several saves outdate meanwhile is read once.
    /// </summary>
    internal void ReadBeforeDrawing(ILiveQuery query)
    {
        List<ILiveQuery> mine;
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

            _outdated = mine = [query];
        }

        // The session's work, as each of its renders is (RequestRender), and none of the save's.
        _ = SpawnedWork.StartFor(_who, static state => state.Session.ReadOutdatedAsync(state.Mine), (Session: this, Mine: mine));
    }

    /// <summary>
    ///     Runs <paramref name="read" /> while no handler has the session, for a reader who may still be sent something; else
    ///     <paramref name="leave" />, and the page's next render reads.
    /// </summary>
    /// <param name="read">Starts the reads, and does not wait for them.</param>
    /// <param name="leave">Leaves them to the page's next render.</param>
    private protected virtual Task RunReadsAsync(Func<Task> read, Action leave) => read();

    // Its own queries only: what another save outdates once these are being read is that save's to read, and left here it
    // would wait for a render nobody asked for.
    private async Task ReadOutdatedAsync(List<ILiveQuery> mine)
    {
        try
        {
            await RunReadsAsync(() => StartReadsAsync(mine), () => LeaveReads(mine)).ConfigureAwait(false);
        }
        finally
        {
            // Of a session that ended meanwhile, or whose reader could not be asked about: kept, they would take every later
            // save's reads with them.
            LeaveReads(mine);
            await DrawWhatTheReadsAskedForAsync().ConfigureAwait(false);
        }
    }

    // What answered at once, or could not be asked, wants its render while the reads were being started: one for all of it.
    private async Task DrawWhatTheReadsAskedForAsync()
    {
        // The other half of the handoff at _pendingRenderInScope.
        Interlocked.MemoryBarrier();
        if (_pendingRenderInScope)
        {
            _pendingRenderInScope = false;
            await RequestRender().ConfigureAwait(false);
        }
    }

    private void LeaveReads(List<ILiveQuery> mine)
    {
        foreach (var query in TakeOutdated(mine))
        {
            query.LeaveToTheNextRender();
        }
    }

    // At once where the page's turn is free, else on a thread of its own: this one is the saver's, which may hold what the
    // code whose turn it is waits for.
    private Task StartReadsAsync(List<ILiveQuery> mine) => StartsReadsHere(mine) ? Task.CompletedTask : StartReadsApartAsync(mine);

    private bool StartsReadsHere(List<ILiveQuery> mine)
    {
        using var turn = PageTurn.TryTake(_turn, "a read");
        if (turn.Missed)
        {
            return false;
        }

        BeginReads(mine);
        return true;
    }

    private async Task StartReadsApartAsync(List<ILiveQuery> mine)
    {
        await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        using var turn = PageTurn.Take(_turn, by: null, "a read");
        BeginReads(mine);
    }

    private void BeginReads(List<ILiveQuery> mine)
    {
        // The saver's context is no place for what the reads go on to do: another page's handler would take its turn for them.
        var saver = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            var reading = Task.WhenAll(TakeOutdated(mine).Select(BeginRead));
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

    // A question that throws — a value its lambda reads off the page — is asked again by a render, whose fault it then is.
    [SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Whatever the page's own code threw is met again, and shown, by the render asked for here.")]
    private Task BeginRead(ILiveQuery query)
    {
        try
        {
            return query.ReadOutdated();
        }
        catch (Exception)
        {
            query.LeaveToTheNextRender();
            _pendingRenderInScope = true;
            return Task.CompletedTask;
        }
    }

    // Once: what is taken is read or left, and a save after it begins a list of its own.
    private ILiveQuery[] TakeOutdated(List<ILiveQuery> mine)
    {
        lock (_outdatedGate)
        {
            if (ReferenceEquals(_outdated, mine))
            {
                _outdated = null;
            }

            ILiveQuery[] taken = [.. mine];
            mine.Clear();
            return taken;
        }
    }
}
