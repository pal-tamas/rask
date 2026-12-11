namespace Rask.Core.Querying;

/// <summary>
///     Where a committed save meets the queries that read what it wrote: Rask.Data tells it once per save, and every
///     open page reading one of the aggregates reads again — the session that saved, and every other.
/// </summary>
internal static class QueryChanges
{
    private static long _last;

    /// <summary>One number per save, so a query told twice of the same save reads once.</summary>
    internal static long Next() => Interlocked.Increment(ref _last);

    /// <summary>A save of <paramref name="types" /> (aggregate roots) committed at <paramref name="at" />.</summary>
    internal static void Saved(IReadOnlyCollection<Type> types, long change, DateTimeOffset at)
    {
        if (types.Count == 0)
        {
            return;
        }

        // The tenants' shared results first: a query told next reads again, and must not be handed the one before.
        SharedQueries.Saved(types, at);
        foreach (var query in LiveQueries.Reading(types))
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
