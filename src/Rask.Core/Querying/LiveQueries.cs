namespace Rask.Core.Querying;

/// <summary>
///     The queries of the open pages, per host (<see cref="LiveQueryTable" />): a query is held in the table of the host
///     whose work built it, else of the database a test bound to its flow, and a save reaches the pages reading the
///     database it wrote.
/// </summary>
internal static class LiveQueries
{
    private static readonly Lock Gate = new();
    private static WeakReference<LiveQueryTable>[] _tables = [];
    private static int _total;

    /// <summary>The table of the pages no host's services built, in a flow no test bound a database to.</summary>
    internal static LiveQueryTable Process { get; } = new();

    /// <summary>Whether any page of any host holds a query: false, and a save walks nothing for them.</summary>
    internal static bool Any => Volatile.Read(ref _total) > 0;

    /// <summary>How many queries are held, in every table.</summary>
    internal static int Count => Volatile.Read(ref _total);

    /// <summary>
    ///     The table of the database a test bound to the flow in progress, or null outside such a test. Set once by
    ///     Rask.Data, which knows; null without it.
    /// </summary>
    internal static Func<LiveQueryTable?> OfTestDatabase { get; set; } = static () => null;

    /// <summary>
    ///     The table of the host whose services are <paramref name="services" />, else of the database the flow's test bound,
    ///     else the process's.
    /// </summary>
    internal static LiveQueryTable TableOf(IServiceProvider? services) => HostTable(services) ?? OfTestDatabase() ?? Process;

    /// <summary>
    ///     The table a host being built holds its pages' queries in: its own, or — built in the flow of a test that started a
    ///     database — that database's, so what the test saves reaches the host's pages, however the host opens it.
    /// </summary>
    internal static LiveQueryTable ForHost() => OfTestDatabase() ?? new LiveQueryTable();

    /// <summary>The table of a container the data layer is added to, until a host is (<see cref="ForHost" />).</summary>
    internal static LiveQueryTable ForContainer() => OfTestDatabase() ?? new LiveQueryTable { IsLoose = true };

    /// <summary>The table <paramref name="services" /> hold, or null when they are no host's.</summary>
    internal static LiveQueryTable? HostTable(IServiceProvider? services) =>
        services?.GetService(typeof(LiveQueryTable)) as LiveQueryTable;

    /// <summary>Whether a query on an open page of any host reads <paramref name="aggregate" />.</summary>
    internal static bool IsRead(Type aggregate) => Tables().Any(table => table.IsRead(aggregate));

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

    /// <summary>The queries that read any of <paramref name="types" />, in every table, and those whose reads are not known.</summary>
    internal static ILiveQuery[] Reading(IReadOnlyCollection<Type> types) => Reading(Tables(), types);

    /// <summary>
    ///     The queries a save of <paramref name="types" /> outdates, made in the work in progress through a context of
    ///     <paramref name="database" />'s.
    /// </summary>
    /// <param name="types">The aggregates written.</param>
    /// <param name="database">The table of the container whose context saved, or null for every page of the process.</param>
    internal static ILiveQuery[] ReadingSaved(IReadOnlyCollection<Type> types, LiveQueryTable? database)
    {
        // A host's own save, as every save of an app is: one table, and nothing to gather.
        var host = HostTable(Ambient.Services);
        return ReferenceEquals(host, database) && database is { Readers: [], IsWholeProcess: false, IsLoose: false } && !Process.Any
            ? database.Reading(types)
            : Reading(Told(host, database), types);
    }

    private static ILiveQuery[] Reading(IEnumerable<LiveQueryTable> tables, IReadOnlyCollection<Type> types) =>
        [.. tables.SelectMany(table => table.Reading(types))];

    // The saved database's own pages, the hosts' reading it, those of the saving host — or of the test's flow, when no
    // host's work saves — and the pages nothing says the database of, which may read any.
    private static IEnumerable<LiveQueryTable> Told(LiveQueryTable? host, LiveQueryTable? database)
    {
        if (database is null or { IsWholeProcess: true })
        {
            return Tables();
        }

        if (database.IsLoose)
        {
            return Tables().Where(static table => !table.IsTestDatabase);
        }

        return ((LiveQueryTable[])[database, .. database.Readers, host ?? TableOf(null), Process]).Distinct();
    }

    /// <summary>Every query whose component renders in <paramref name="session" />, whichever table holds it.</summary>
    internal static ILiveQuery[] Of(object session) => [.. Tables().SelectMany(table => table.Of(session))];

    internal static void Know(LiveQueryTable table)
    {
        lock (Gate)
        {
            _tables = [.. _tables.Where(static weak => weak.TryGetTarget(out _)), new WeakReference<LiveQueryTable>(table)];
        }
    }

    internal static void Counted(int by) => Interlocked.Add(ref _total, by);

    private static IEnumerable<LiveQueryTable> Tables() =>
        Volatile.Read(ref _tables).Select(static weak => weak.TryGetTarget(out var table) ? table : null).OfType<LiveQueryTable>();
}
