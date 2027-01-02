using System.Diagnostics.CodeAnalysis;

namespace Rask.Core.Querying;

/// <summary>
///     The queries of one host's open pages, by the aggregates they read: a save in that host's work reaches exactly the
///     ones that read what it wrote, in every session of it — each reads again in its own session, under its own user and
///     tenant — and never the pages of another host in the process, which read another database.
/// </summary>
/// <remarks>
///     A singleton of the host's services. A test's database has one as well, which the pages the test renders in memory
///     hold their queries in, so tests side by side never read each other's pages again; and the process has one
///     (<see cref="LiveQueries.Process" />), for the pages neither built. Held weakly: a page that went without unmounting
///     keeps nothing alive.
/// </remarks>
internal sealed class LiveQueryTable
{
    /// <summary>A table, known to the process: a query's page is found in whichever holds it.</summary>
    public LiveQueryTable() => LiveQueries.Know(this);

    private readonly Lock _gate = new();
    private readonly Dictionary<Type, List<Held>> _byRead = [];
    private readonly List<Held> _unknown = [];

    private LiveQueryTable[] _readers = [];
    private int _count;

    /// <summary>
    ///     Whether a save of this database reaches every page of the process: a test database the whole process is pointed at,
    ///     one test at a time.
    /// </summary>
    internal bool IsWholeProcess { get; init; }

    /// <summary>Whether it is a test database's: no save but its own is any of its pages'.</summary>
    internal bool IsTestDatabase { get; init; }

    /// <summary>
    ///     Whether it is a data container's that serves no pages of its own — wired by hand beside a host, or a page's in the
    ///     browser: nothing says whose pages read its database, so its saves reach every one that is no test database's.
    /// </summary>
    internal bool IsLoose { get; set; }

    /// <summary>The hosts that opened this test database in their work: their pages read it, so its saves reach them.</summary>
    internal LiveQueryTable[] Readers => Volatile.Read(ref _readers);

    /// <summary>A context of this test database is being opened: the host whose work opens it reads it from here on.</summary>
    internal void Opening()
    {
        if (LiveQueries.HostTable(Ambient.Services) is not { } host || ReferenceEquals(host, this))
        {
            return;
        }

        lock (_gate)
        {
            if (!_readers.Contains(host))
            {
                Volatile.Write(ref _readers, [.. _readers, host]);
            }
        }
    }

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
        // It reads nothing a save writes: in no list, so never told and never counted.
        if (reads is [])
        {
            return;
        }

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

    /// <summary>Lets go of <paramref name="query" />, if it is held here: one of another table is that table's to count.</summary>
    internal void Remove(ILiveQuery query, Type[]? reads)
    {
        lock (_gate)
        {
            var held = false;
            if (reads is null)
            {
                held = Drop(_unknown, query);
            }

            foreach (var read in reads ?? [])
            {
                held |= _byRead.TryGetValue(read, out var queries) && Drop(queries, query);
            }

            if (held)
            {
                Interlocked.Decrement(ref _count);
                LiveQueries.Counted(-1);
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

    // Whether the query was in the list.
    private bool Drop(List<Held> queries, ILiveQuery query)
    {
        queries.RemoveAll(Gone);
        return queries.RemoveAll(held => held.TryGetTarget(out var target) && ReferenceEquals(target, query)) > 0;
    }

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
