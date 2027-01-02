namespace Rask.Core.Querying;

/// <summary>
///     Where a committed save meets the queries that read what it wrote: Rask.Data tells it once per save, and every
///     open page of the saved database reading one of the aggregates reads again — the session that saved, and every other
///     of its host — and no page of another host's or another test's.
/// </summary>
internal static class QueryChanges
{
    private static long _last;

    /// <summary>One number per save, so a query told twice of the same save reads once.</summary>
    internal static long Next() => Interlocked.Increment(ref _last);

    /// <summary>The last change there has been.</summary>
    internal static long Latest => Volatile.Read(ref _last);

    /// <summary>A save of <paramref name="types" /> (aggregate roots) committed at <paramref name="at" />.</summary>
    /// <param name="types">The aggregates written.</param>
    /// <param name="change">The save's number (<see cref="Next" />).</param>
    /// <param name="at">When it committed.</param>
    /// <param name="database">The table of the container whose context saved, or null for every page of the process.</param>
    internal static void Saved(IReadOnlyCollection<Type> types, long change, DateTimeOffset at, LiveQueryTable? database = null)
    {
        if (types.Count == 0)
        {
            return;
        }

        LastSaves.Note(types, change);

        // The tenants' shared results first: a query told next reads again, and must not be handed the one before.
        SharedQueries.Saved(types, at);
        foreach (var query in LiveQueries.ReadingSaved(types, database))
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
