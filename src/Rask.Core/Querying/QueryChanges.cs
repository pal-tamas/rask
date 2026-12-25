namespace Rask.Core.Querying;

/// <summary>
///     Where a committed save meets the queries that read what it wrote: Rask.Data tells it once per save, and every
///     open page of the saving host reading one of the aggregates reads again — the session that saved, and every other
///     of that host. A save no host's work makes reaches every host's.
/// </summary>
internal static class QueryChanges
{
    private static long _last;

    /// <summary>One number per save, so a query told twice of the same save reads once.</summary>
    internal static long Next() => Interlocked.Increment(ref _last);

    /// <summary>A save of <paramref name="types" /> (aggregate roots) committed at <paramref name="at" />.</summary>
    /// <param name="types">The aggregates written.</param>
    /// <param name="change">The save's number (<see cref="Next" />).</param>
    /// <param name="at">When it committed.</param>
    /// <param name="host">The saving host's queries, or null for every host's.</param>
    internal static void Saved(IReadOnlyCollection<Type> types, long change, DateTimeOffset at, LiveQueryTable? host = null)
    {
        if (types.Count == 0)
        {
            return;
        }

        // The tenants' shared results first: a query told next reads again, and must not be handed the one before.
        SharedQueries.Saved(types, at);
        foreach (var query in LiveQueries.Reading(types, host))
        {
            query.Outdated(change, at);
        }
    }

    /// <summary>The session acts for another user or tenant now: nothing its queries hold is theirs to see.</summary>
    internal static void Forget(object session)
    {
        foreach (var query in LiveQueries.Of(session))
        {
            query.Forget();
        }
    }
}
