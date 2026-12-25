using System.Diagnostics.CodeAnalysis;

namespace Rask.Core.Querying;

/// <summary>
///     The queries of this process's open pages, by the aggregates they read: a save reaches exactly the ones that
///     read what it wrote, in every session — each reads again in its own session, under its own user and tenant.
/// </summary>
/// <remarks>Held weakly: a page that went without unmounting keeps nothing alive.</remarks>
internal static class LiveQueries
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<Type, List<Held>> ByRead = [];
    private static readonly List<Held> Unknown = [];

    private static volatile int _count;

    /// <summary>Whether any page holds a query: false, and a save walks nothing for them.</summary>
    internal static bool Any => _count > 0;

    /// <summary>How many queries are held: one removed, or found gone, is no longer counted.</summary>
    internal static int Count => _count;

    /// <summary>Whether a query on an open page reads <paramref name="aggregate" />, or one whose reads are not known is open.</summary>
    internal static bool IsRead(Type aggregate)
    {
        lock (Gate)
        {
            return Unknown.Count > 0 || (ByRead.TryGetValue(aggregate, out var queries) && queries.Count > 0);
        }
    }

    internal static void Add(ILiveQuery query, Type[]? reads)
    {
        var held = new Held(query);
        lock (Gate)
        {
            _count++;
            if (reads is null)
            {
                Unknown.Add(held);
                return;
            }

            foreach (var read in reads)
            {
                if (!ByRead.TryGetValue(read, out var queries))
                {
                    ByRead[read] = queries = [];
                }

                queries.Add(held);
            }
        }
    }

    internal static void Remove(ILiveQuery query, Type[]? reads)
    {
        lock (Gate)
        {
            _count--;
            if (reads is null)
            {
                Drop(Unknown, query);
                return;
            }

            foreach (var read in reads)
            {
                if (ByRead.TryGetValue(read, out var queries))
                {
                    Drop(queries, query);
                }
            }
        }
    }

    /// <summary>The queries that read any of <paramref name="types" />, and those whose reads are not known.</summary>
    internal static ILiveQuery[] Reading(IReadOnlyCollection<Type> types)
    {
        var found = new HashSet<ILiveQuery>(ReferenceEqualityComparer.Instance);
        lock (Gate)
        {
            foreach (var type in types)
            {
                if (ByRead.TryGetValue(type, out var queries))
                {
                    Collect(queries, found);
                }
            }

            Collect(Unknown, found);
        }

        return [.. found];
    }

    /// <summary>Every query whose component renders in <paramref name="session" />.</summary>
    internal static ILiveQuery[] Of(object session)
    {
        var found = new HashSet<ILiveQuery>(ReferenceEqualityComparer.Instance);
        lock (Gate)
        {
            foreach (var queries in ByRead.Values)
            {
                Collect(queries, found);
            }

            Collect(Unknown, found);
        }

        return [.. found.Where(query => ReferenceEquals(query.Owner.RenderHandle, session))];
    }

    private static void Collect(List<Held> queries, HashSet<ILiveQuery> into)
    {
        queries.RemoveAll(static held => Gone(held));
        foreach (var held in queries)
        {
            if (held.TryGetTarget(out var query))
            {
                into.Add(query);
            }
        }
    }

    private static void Drop(List<Held> queries, ILiveQuery query) =>
        queries.RemoveAll(held => Gone(held) || (held.TryGetTarget(out var target) && ReferenceEquals(target, query)));

    // Whether the query is gone: its page went without unmounting, and nothing called Remove for it. Counted out once,
    // by whichever list finds it first: left counted, Any stayed true for the rest of the process, and every save walked
    // the lists for nobody.
    private static bool Gone(Held held)
    {
        if (held.TryGetTarget(out _))
        {
            return false;
        }

        if (!held.CountedOut)
        {
            held.CountedOut = true;
            _count--;
        }

        return true;
    }

    // One query, as every list it reads in holds it.
    private sealed class Held(ILiveQuery query)
    {
        private readonly WeakReference<ILiveQuery> _query = new(query);

        public bool CountedOut { get; set; }

        public bool TryGetTarget([NotNullWhen(true)] out ILiveQuery? query) => _query.TryGetTarget(out query);
    }
}
