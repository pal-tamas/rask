namespace Rask.Core.Querying;

/// <summary>
///     What the generator knows of one <c>Query(…)</c> call site: the aggregates its lambda reads, and the component
///     state it reads them under — its key.
/// </summary>
/// <param name="Reads">The aggregates read; null when not known, and then any save reads it again.</param>
/// <param name="Key">The values the lambda reads off the component; null when it reads none, or they are not known.</param>
internal sealed record QuerySite(Type[]? Reads, Func<Component, object?[]>? Key)
{
    /// <summary>A call site the generator did not describe: no key, and any save reads it again.</summary>
    internal static readonly QuerySite Unknown = new(null, null);

    /// <summary>
    ///     Its results, shared by the sessions of a tenant: set when the generator proved the read depends on the tenant
    ///     alone — no component state, nothing about the user. Null for every other site, whose reads are the session's.
    /// </summary>
    internal SharedQuery? Shared { get; private init; }

    /// <summary>A call site whose read depends on the tenant alone, reading <paramref name="reads" />.</summary>
    internal static QuerySite SharedBy(Type[] reads)
    {
        var shared = new SharedQuery(reads);
        SharedQueries.Add(shared);
        return new QuerySite(reads, null) { Shared = shared };
    }

    internal bool HasKey => Key is not null;

    internal object?[]? KeyOf(Component owner) => Key?.Invoke(owner);

    /// <summary>Whether two keys hold the same values, each compared by its own equality.</summary>
    internal static bool SameKey(object?[]? left, object?[]? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null || left.Length != right.Length)
        {
            return false;
        }

        for (var i = 0; i < left.Length; i++)
        {
            if (!Equals(left[i], right[i]))
            {
                return false;
            }
        }

        return true;
    }
}
