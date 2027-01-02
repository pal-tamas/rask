namespace Rask.Core.Querying;

/// <summary>
///     What the generator knows of one <c>Query(…)</c> call site: the aggregates its lambda reads, and the component
///     state it reads them under — its key.
/// </summary>
/// <param name="Reads">The aggregates read; null when not known, and then any save reads it again.</param>
/// <param name="Key">The values the lambda reads off the component; null when it reads none, or they are not known.</param>
internal sealed record QuerySite(Type[]? Reads, Func<Component, object?[]>? Key)
{
    // The queries whose values are being read on this thread, each inside the one before it.
    [ThreadStatic]
    private static List<(Component Owner, QuerySite Site)>? _asking;

    private static List<(Component Owner, QuerySite Site)> Asking() => _asking ??= [];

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

    internal object?[]? KeyOf(Component owner, string member)
    {
        if (Key is not { } key)
        {
            return null;
        }

        // Another query's rows may be among the values, which are asked for by its own. Two that read each other, or one that reads itself by a way
        // the build doesn't see (RASK398), would go on until the stack is full, and that no catch stops: the whole app would be gone.
        var asking = Asking();
        foreach (var (component, site) in asking)
        {
            if (ReferenceEquals(component, owner) && ReferenceEquals(site, this))
            {
                throw new InvalidOperationException(
                    $"The query {owner.GetType().Name}.{member} reads its own rows, by way of another query or a class of the app's, so whether it has to be read again can't be told. "
                    + "Read what the rows are made from, or keep the last ones in a field.");
            }
        }

        asking.Add((owner, this));
        try
        {
            return key(owner);
        }
        finally
        {
            asking.RemoveAt(asking.Count - 1);
        }
    }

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
