namespace Rask.Core.Querying;

/// <summary>
///     What one call site read for one tenant, shared by every query of that tenant's sessions that holds it: read once
///     after a save outdates it, however many pages show it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Single flight.</b> A query that finds the result out of date starts the one read, and every other that asks
///         meanwhile waits for that same read. A failed read is handed to those waiting and kept by none: the next one to
///         ask reads again.
///     </para>
///     <para>
///         <b>A minute at most.</b> A result older than that is read again by the next page that opens.
///     </para>
///     <para>
///         <b>Held weakly.</b> A query holds it while its page is open; a page that went without leaving keeps nothing
///         alive, and a result nobody holds is dropped with the read on its way.
///     </para>
/// </remarks>
internal sealed class SharedResult
{
    // A write this process hears nothing of, raw SQL or the container before it while a deploy hands over, outdates no result here. A page that
    // opens later than this reads again for all of them; the pages already open stay as they are until a save tells them.
    private static readonly TimeSpan KeptFor = TimeSpan.FromMinutes(1);

    private readonly Lock _gate = new();
    private readonly List<WeakReference<object>> _holders = [];
    private object? _value;
    private bool _hasValue;
    private bool _stale;
    private DateTimeOffset _readSince;
    private SharedRead? _reading;

    /// <summary>Whether a query that is still alive holds it.</summary>
    internal bool IsHeld
    {
        get
        {
            lock (_gate)
            {
                _holders.RemoveAll(static held => !held.TryGetTarget(out _));
                return _holders.Count > 0;
            }
        }
    }

    internal void Hold(object holder)
    {
        lock (_gate)
        {
            if (!_holders.Exists(held => held.TryGetTarget(out var target) && ReferenceEquals(target, holder)))
            {
                _holders.Add(new WeakReference<object>(holder));
            }
        }
    }

    /// <summary>Lets go of it for <paramref name="holder" />: true when nobody holds it now.</summary>
    internal bool Release(object holder)
    {
        lock (_gate)
        {
            _holders.RemoveAll(held => !held.TryGetTarget(out var target) || ReferenceEquals(target, holder));
            return _holders.Count == 0;
        }
    }

    /// <summary>Whether a query that holds it reads again on <paramref name="e" /> (<c>.On&lt;E&gt;()</c>).</summary>
    internal bool HeardBy(object e)
    {
        object[] holders;
        lock (_gate)
        {
            holders = [.. _holders.Select(static held => held.TryGetTarget(out var target) ? target : null).OfType<object>()];
        }

        // Asked outside the lock: a query takes its own lock to answer.
        return holders.Any(holder => holder is ILiveQuery query && query.Hears(e));
    }

    /// <summary>A save it reads, or an event a holder reads again on, at <paramref name="at" />: a result read before it, and a read begun before it, are out of date.</summary>
    internal void Outdate(DateTimeOffset at)
    {
        lock (_gate)
        {
            if (_reading is { } reading && reading.Began <= at)
            {
                reading.Outdated = true;
            }

            if (_hasValue && _readSince <= at)
            {
                _stale = true;
            }
        }
    }

    /// <summary>Dropped: the read on its way stops, and what it held goes.</summary>
    internal void Stop()
    {
        lock (_gate)
        {
            _reading?.Cancel();
            _reading = null;
            (_value, _hasValue) = (null, false);
        }
    }

    /// <summary>
    ///     The result, with when the read that brought it began: the one kept when it is up to date and
    ///     <paramref name="again" /> does not ask for a new read, else the read on its way, else a new one
    ///     <paramref name="read" /> runs.
    /// </summary>
    /// <param name="read">The site's read, run in the flow of the query that starts it — its session, its tenant.</param>
    /// <param name="again">A reload: what is kept is not enough.</param>
    /// <param name="cancellationToken">Stops this query waiting; the read goes on while another waits for it.</param>
    internal async Task<(object? Value, DateTimeOffset ReadSince)> Get(Func<CancellationToken, Task<object?>> read, bool again, CancellationToken cancellationToken)
    {
        var (kept, joined, starts) = KeptOrJoined(again);
        if (joined is not { } reading)
        {
            return kept;
        }

        if (starts)
        {
            _ = Run(reading, read);
        }

        try
        {
            var value = await reading.Answer.WaitAsync(cancellationToken).ConfigureAwait(false);
            return (value, reading.Began);
        }
        finally
        {
            Leave(reading);
        }
    }

    // What is kept, when it is up to date and no new read is asked for; else the read on its way that has not missed a save, or
    // a new one this query starts, and either way it waits for it. Asked in one step: between two, another query's read could
    // start and land, and this one would read again what is up to date.
    private ((object? Value, DateTimeOffset ReadSince) Kept, SharedRead? Joined, bool Starts) KeptOrJoined(bool again)
    {
        lock (_gate)
        {
            if (!again && _hasValue && !_stale && Clock.Now - _readSince < KeptFor)
            {
                return ((_value, _readSince), null, false);
            }

            var starts = _reading is not { Outdated: false, IsCancelled: false };
            if (starts)
            {
                _reading = new SharedRead(Clock.Now, new CancellationTokenSource());
            }

            var reading = _reading!;
            reading.Waiters++;
            return (default, reading, starts);
        }
    }

    // A query stops waiting: the read stops with the last one, unless it has landed.
    private void Leave(SharedRead reading)
    {
        lock (_gate)
        {
            reading.Waiters--;
            if (reading.Waiters > 0 || reading.Answer.IsCompleted)
            {
                return;
            }

            reading.Cancel();
            if (ReferenceEquals(_reading, reading))
            {
                _reading = null;
            }
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Whatever the read threw is handed to the queries waiting for it, each to show as its Error; escaping "
                        + "would fault a task nobody awaits.")]
    private async Task Run(SharedRead reading, Func<CancellationToken, Task<object?>> read)
    {
        try
        {
            var value = await read(reading.Token).ConfigureAwait(false);
            lock (_gate)
            {
                if (ReferenceEquals(_reading, reading))
                {
                    _reading = null;
                }

                // Kept unless it was dropped meanwhile, or a read begun later already landed.
                if (!reading.IsCancelled && (!_hasValue || _readSince <= reading.Began))
                {
                    (_value, _hasValue, _readSince, _stale) = (value, true, reading.Began, reading.Outdated);
                }
            }

            reading.Land(value);
        }
        catch (Exception error)
        {
            lock (_gate)
            {
                if (ReferenceEquals(_reading, reading))
                {
                    _reading = null;
                }
            }

            reading.Fail(error);
        }
        finally
        {
            reading.Ended();
        }
    }
}
