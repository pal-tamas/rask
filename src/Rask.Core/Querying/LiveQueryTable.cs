using System.Diagnostics.CodeAnalysis;

namespace Rask.Core.Querying;

/// <summary>
///     The queries of one host's open pages, by the aggregates they read: a save in that host's work reaches exactly the
///     ones that read what it wrote, in every session of it — each reads again in its own session, under its own user and
///     tenant — and never the pages of another host in the process, which read another database.
/// </summary>
/// <remarks>
///     A singleton of the host's services; the process has one too (<see cref="LiveQueries.Process" />), for the pages no
///     host's services built — a test's in-memory render. Held weakly: a page that went without unmounting keeps nothing
///     alive.
/// </remarks>
internal sealed class LiveQueryTable
{
    /// <summary>A table, known to the process so a save no host's work makes still reaches every page.</summary>
    public LiveQueryTable() => LiveQueries.Know(this);

    private readonly Lock _gate = new();
    private readonly Dictionary<Type, List<Held>> _byRead = [];
    private readonly List<Held> _unknown = [];

    private int _count;

    /// <summary>Whether any page holds a query: false, and a save walks nothing for them.</summary>
    internal bool Any => Volatile.Read(ref _count) > 0;

    /// <summary>How many queries are held: one removed, or found gone, is no longer counted.</summary>
    internal int Count => Volatile.Read(ref _count);

    /// <summary>Whether a query on an open page here reads <paramref name="aggregate" />, or one whose reads are not known is open.</summary>
    internal bool IsRead(Type aggregate)
    {
        lock (_gate)
        {
            return _unknown.Count > 0 || (_byRead.TryGetValue(aggregate, out var queries) && queries.Count > 0);
        }
    }

    internal void Add(ILiveQuery query, Type[]? reads)
    {
        var held = new Held(query);
        lock (_gate)
        {
            Interlocked.Increment(ref _count);
            LiveQueries.Counted(1);
            if (reads is null)
            {
                _unknown.Add(held);
                return;
            }

            foreach (var read in reads)
            {
                if (!_byRead.TryGetValue(read, out var queries))
                {
                    _byRead[read] = queries = [];
                }

                queries.Add(held);
            }
        }
    }

    internal void Remove(ILiveQuery query, Type[]? reads)
    {
        lock (_gate)
        {
            Interlocked.Decrement(ref _count);
            LiveQueries.Counted(-1);
            if (reads is null)
            {
                Drop(_unknown, query);
                return;
            }

            foreach (var read in reads)
            {
                if (_byRead.TryGetValue(read, out var queries))
                {
                    Drop(queries, query);
                }
            }
        }
    }

    /// <summary>The queries that read any of <paramref name="types" />, and those whose reads are not known.</summary>
    internal ILiveQuery[] Reading(IReadOnlyCollection<Type> types)
    {
        var found = new HashSet<ILiveQuery>(ReferenceEqualityComparer.Instance);
        lock (_gate)
        {
            foreach (var type in types)
            {
                if (_byRead.TryGetValue(type, out var queries))
                {
                    Collect(queries, found);
                }
            }

            Collect(_unknown, found);
        }

        return [.. found];
    }

    /// <summary>Every query whose component renders in <paramref name="session" />.</summary>
    internal ILiveQuery[] Of(object session)
    {
        var found = new HashSet<ILiveQuery>(ReferenceEqualityComparer.Instance);
        lock (_gate)
        {
            foreach (var queries in _byRead.Values)
            {
                Collect(queries, found);
            }

            Collect(_unknown, found);
        }

        return [.. found.Where(query => ReferenceEquals(query.Owner.RenderHandle, session))];
    }

    private void Collect(List<Held> queries, HashSet<ILiveQuery> into)
    {
        queries.RemoveAll(Gone);
        foreach (var held in queries)
        {
            if (held.TryGetTarget(out var query))
            {
                into.Add(query);
            }
        }
    }

    private void Drop(List<Held> queries, ILiveQuery query) =>
        queries.RemoveAll(held => Gone(held) || (held.TryGetTarget(out var target) && ReferenceEquals(target, query)));

    // Whether the query is gone: its page went without unmounting, and nothing called Remove for it. Counted out once,
    // by whichever list finds it first: left counted, Any stayed true for the rest of the process, and every save walked
    // the lists for nobody.
    private bool Gone(Held held)
    {
        if (held.TryGetTarget(out _))
        {
            return false;
        }

        if (!held.CountedOut)
        {
            held.CountedOut = true;
            Interlocked.Decrement(ref _count);
            LiveQueries.Counted(-1);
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
