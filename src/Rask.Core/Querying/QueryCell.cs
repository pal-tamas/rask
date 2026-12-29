namespace Rask.Core.Querying;

/// <summary>
///     What a query holds for one key — the rows of page 2 under one filter — and the fetch bringing them.
/// </summary>
/// <remarks>
///     A failed refetch keeps the data it had: a working page is not blanked because the network blinked. A fetch
///     belongs to the generation it started in, so one that lands after the cell was forgotten changes nothing.
/// </remarks>
internal sealed class QueryCell(object?[]? key)
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _fetching;
    private long _lastChange;
    private bool _again;

    // One more for every save that outdates the cell, and the count when the fetch on its way began: a fetch that lands
    // after a save it may have missed brings rows that are out of date.
    private int _version;
    private int _fetchedAt;

    /// <summary>The values the query read for this cell; null when its call site has none (or is not known).</summary>
    public object?[]? Key { get; } = key;

    public object? Data { get; private set; }

    public bool HasData { get; private set; }

    public Exception? Error { get; private set; }

    /// <summary>The fetch running now, for a reader to wait on; null when none is.</summary>
    public Task? InFlight { get; private set; }

    /// <summary>What it holds is known to be out of date: a save it read, a reload asked for.</summary>
    public bool Stale { get; private set; } = true;

    /// <summary>When the last fetch that landed began: every write committed before it is in its rows.</summary>
    public DateTimeOffset? ReadSince { get; private set; }

    /// <summary>Whether what last outdated it was a save, rather than a reload or an event: whose doing the read that follows is.</summary>
    public bool ForASave { get; private set; }

    public int Generation { get; private set; }

    /// <summary>
    ///     Marks the cell stale for save <paramref name="change" /> at <paramref name="at" />, unless it already read
    ///     it — begun after the commit, or told of the same save before. True when it now owes a fetch.
    /// </summary>
    public bool Outdate(long change, DateTimeOffset at)
    {
        lock (_gate)
        {
            if (change != 0)
            {
                if (change <= _lastChange)
                {
                    return false;
                }

                _lastChange = change;
            }

            if (!Stale && ReadSince is { } since && since > at)
            {
                return false;
            }

            (Stale, ForASave) = (true, change != 0);
            _version++;
            return true;
        }
    }

    /// <summary>Marks the cell stale whatever it read: a reload.</summary>
    public void Outdate()
    {
        lock (_gate)
        {
            (Stale, _again, ForASave) = (true, true, false);
        }
    }

    /// <summary>Whether a reload asked for the read starting now: a result shared with other sessions is not enough.</summary>
    public bool TakeAgain()
    {
        lock (_gate)
        {
            var again = _again;
            _again = false;
            return again;
        }
    }

    /// <summary>Drops what the cell holds: the session acts for another user now.</summary>
    public void Forget()
    {
        lock (_gate)
        {
            Generation++;
            Cancel();
            (Data, HasData, Error, InFlight, Stale) = (null, false, null, null, true);
        }
    }

    /// <summary>
    ///     Starts <paramref name="fetch" /> unless one is running; returns what is in flight either way. The
    ///     completion is registered before the work starts, so a fetch that finishes synchronously cannot leave the
    ///     cell looking busy for ever.
    /// </summary>
    public Task Begin(Func<QueryCell, int, CancellationToken, Task> fetch, CancellationToken lifetime)
    {
        TaskCompletionSource done;
        CancellationTokenSource cancellation;
        int generation;
        lock (_gate)
        {
            if (InFlight is { } running)
            {
                return running;
            }

            done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            (_fetching, InFlight, generation, _fetchedAt) = (cancellation, done.Task, Generation, _version);
        }

        _ = Run(fetch, generation, done, cancellation.Token);
        return done.Task;
    }

    private async Task Run(Func<QueryCell, int, CancellationToken, Task> fetch, int generation, TaskCompletionSource done, CancellationToken token)
    {
        try
        {
            await fetch(this, generation, token).ConfigureAwait(false);
        }
        finally
        {
            done.TrySetResult();
        }
    }

    public void Succeeded(object? data, int generation, DateTimeOffset readSince)
    {
        lock (_gate)
        {
            if (generation != Generation)
            {
                return;
            }

            // A save told while the fetch was on its way may not be in its rows: shown, and read again.
            (Data, HasData, Error, ReadSince, Stale, InFlight) = (data, true, null, readSince, _version != _fetchedAt, null);
            Release();
        }
    }

    public void Failed(Exception error, int generation)
    {
        lock (_gate)
        {
            if (generation != Generation)
            {
                return;
            }

            (Error, Stale, InFlight) = (error, _version != _fetchedAt, null);
            Release();
        }
    }

    /// <summary>The fetch stopped because nothing waits for it: no error to show, and the cell still owes one.</summary>
    public void Abandoned(int generation)
    {
        lock (_gate)
        {
            if (generation != Generation)
            {
                return;
            }

            InFlight = null;
            Release();
        }
    }

    /// <summary>Stops the fetch in flight: the component that showed it has left the page.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            Cancel();
        }
    }

    private void Cancel()
    {
        var fetching = _fetching;
        _fetching = null;
        if (fetching is null)
        {
            return;
        }

        try
        {
            fetching.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // It finished between the read and here.
        }

        fetching.Dispose();
    }

    private void Release()
    {
        var fetching = _fetching;
        _fetching = null;
        fetching?.Dispose();
    }
}
