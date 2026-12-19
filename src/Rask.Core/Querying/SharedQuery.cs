namespace Rask.Core.Querying;

/// <summary>
///     One call site's results as a tenant's sessions share them: one per tenant, kept while a query on an open page
///     holds it and dropped when the last one lets go.
/// </summary>
/// <param name="reads">The aggregates the site reads: a save of one outdates its results.</param>
internal sealed class SharedQuery(Type[] reads)
{
    private readonly Lock _gate = new();
    private readonly Dictionary<SharedKey, SharedResult> _results = [];

    internal Type[] Reads { get; } = reads;

    /// <summary>How many tenants' results are kept now.</summary>
    internal int Count
    {
        get
        {
            lock (_gate)
            {
                return _results.Count;
            }
        }
    }

    /// <summary>The result for <paramref name="key" />, held by <paramref name="holder" /> until it lets go.</summary>
    internal SharedResult Hold(SharedKey key, object holder)
    {
        lock (_gate)
        {
            if (!_results.TryGetValue(key, out var result))
            {
                _results[key] = result = new SharedResult();
            }

            result.Hold(holder);
            return result;
        }
    }

    /// <summary><paramref name="holder" /> lets go of <paramref name="result" />: dropped, with its read, when nobody holds it.</summary>
    internal void Release(SharedKey key, SharedResult result, object holder)
    {
        lock (_gate)
        {
            if (result.Release(holder) && _results.TryGetValue(key, out var kept) && ReferenceEquals(kept, result))
            {
                _results.Remove(key);
                result.Stop();
            }
        }
    }

    /// <summary>A save it reads committed at <paramref name="at" />; a result whose holders are all gone is dropped on the way.</summary>
    internal void Outdate(DateTimeOffset at)
    {
        lock (_gate)
        {
            List<SharedKey>? unheld = null;
            foreach (var (key, result) in _results)
            {
                if (result.IsHeld)
                {
                    result.Outdate(at);
                }
                else
                {
                    (unheld ??= []).Add(key);
                }
            }

            foreach (var key in unheld ?? [])
            {
                if (_results.Remove(key, out var gone))
                {
                    gone.Stop();
                }
            }
        }
    }

    /// <summary>
    ///     <paramref name="e" /> was published at <paramref name="at" />: each result a query holding it hears the event
    ///     for is out of date.
    /// </summary>
    /// <remarks>
    ///     The holders are asked outside every lock: a query takes its own lock, then this one, as it holds a result.
    /// </remarks>
    internal void Published(object e, DateTimeOffset at)
    {
        SharedResult[] results;
        lock (_gate)
        {
            if (_results.Count == 0)
            {
                return;
            }

            results = [.. _results.Values];
        }

        foreach (var result in results.Where(result => result.HeardBy(e)))
        {
            result.Outdate(at);
        }
    }
}
