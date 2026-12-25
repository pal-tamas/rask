namespace Rask.Core.Querying;

/// <summary>
///     The queries of the open pages, per host (<see cref="LiveQueryTable" />): a query is held in the table of the host
///     whose work built it, and a save in a host's work reaches that host's — a save no host's work makes, every one.
/// </summary>
internal static class LiveQueries
{
    private static readonly Lock Gate = new();
    private static WeakReference<LiveQueryTable>[] _tables = [];
    private static int _total;

    /// <summary>The table of the pages no host's services built.</summary>
    internal static LiveQueryTable Process { get; } = new();

    /// <summary>Whether any page of any host holds a query: false, and a save walks nothing for them.</summary>
    internal static bool Any => Volatile.Read(ref _total) > 0;

    /// <summary>How many queries are held, in every table.</summary>
    internal static int Count => Volatile.Read(ref _total);

    /// <summary>The table of the host whose services are <paramref name="services" />, else the process's.</summary>
    internal static LiveQueryTable TableOf(IServiceProvider? services) =>
        services?.GetService(typeof(LiveQueryTable)) as LiveQueryTable ?? Process;

    /// <summary>Whether a query on an open page of any host reads <paramref name="aggregate" />.</summary>
    internal static bool IsRead(Type aggregate)
    {
        foreach (var table in Tables())
        {
            if (table.IsRead(aggregate))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Holds <paramref name="query" /> in the table of the work in progress's host, which it hands back.</summary>
    internal static LiveQueryTable Add(ILiveQuery query, Type[]? reads)
    {
        var table = TableOf(Ambient.Services);
        table.Add(query, reads);
        return table;
    }

    /// <summary>Lets go of <paramref name="query" />, in whichever table holds it.</summary>
    internal static void Remove(ILiveQuery query, Type[]? reads)
    {
        foreach (var table in Tables())
        {
            table.Remove(query, reads);
        }
    }

    /// <summary>
    ///     The queries that read any of <paramref name="types" /> — in <paramref name="only" />'s table, or in every one when
    ///     null — and those whose reads are not known.
    /// </summary>
    internal static ILiveQuery[] Reading(IReadOnlyCollection<Type> types, LiveQueryTable? only = null)
    {
        if (only is not null)
        {
            return only.Reading(types);
        }

        List<ILiveQuery> all = [];
        foreach (var table in Tables())
        {
            all.AddRange(table.Reading(types));
        }

        return [.. all];
    }

    /// <summary>Every query whose component renders in <paramref name="session" />, whichever table holds it.</summary>
    internal static ILiveQuery[] Of(object session)
    {
        List<ILiveQuery> all = [];
        foreach (var table in Tables())
        {
            all.AddRange(table.Of(session));
        }

        return [.. all];
    }

    internal static void Know(LiveQueryTable table)
    {
        lock (Gate)
        {
            _tables = [.. _tables.Where(static weak => weak.TryGetTarget(out _)), new WeakReference<LiveQueryTable>(table)];
        }
    }

    internal static void Counted(int by) => Interlocked.Add(ref _total, by);

    private static IEnumerable<LiveQueryTable> Tables()
    {
        foreach (var weak in Volatile.Read(ref _tables))
        {
            if (weak.TryGetTarget(out var table))
            {
                yield return table;
            }
        }
    }
}
