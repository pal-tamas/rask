using System.ComponentModel;
using System.Runtime.CompilerServices;
using Rask.Core.Querying;

namespace Rask.Core;

public partial class Component
{
    // One query or command per call site, for the component's life: the property it is declared in is read as often as
    // Render likes, and every read is the same one.

    /// <summary>
    ///     What this component reads, kept fresh by itself: <c>Query&lt;List&lt;string&gt;&gt; Names =&gt; Query(() =&gt; board.Names());</c>.
    ///     The same call site gives the same query for the component's life.
    /// </summary>
    /// <typeparam name="T">What the query reads.</typeparam>
    /// <param name="read">The read — run on the first look at the query, and again when what it reads changes.</param>
    /// <param name="member">Filled in by the compiler.</param>
    /// <param name="line">Filled in by the compiler.</param>
    /// <returns>The query.</returns>
    protected Query<T> Query<T>(Func<T> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Site<Query<T>>(member, line) ?? Keep(member, line, _ => Task.FromResult(read()));
    }

    /// <summary>What this component reads, kept fresh by itself: <c>Query&lt;Driver&gt; Item =&gt; Query(() =&gt; Driver.Find(Id));</c>.</summary>
    /// <inheritdoc cref="Query{T}(Func{T}, string, int)" />
    protected Query<T> Query<T>(Func<Task<T>> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Site<Query<T>>(member, line) ?? Keep(member, line, _ => read());
    }

    /// <summary>What this component reads, with the read's cancellation: <c>Query(ct =&gt; feed.Latest(ct))</c>.</summary>
    /// <inheritdoc cref="Query{T}(Func{T}, string, int)" />
    protected Query<T> Query<T>(Func<CancellationToken, Task<T>> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Site<Query<T>>(member, line) ?? Keep(member, line, read);
    }

    /// <summary>
    ///     What this component reads from a read face, kept fresh by itself:
    ///     <c>Query&lt;List&lt;DriverRead&gt;&gt; Drivers =&gt; Query(() =&gt; Driver.Where(d =&gt; d.Active));</c>.
    /// </summary>
    /// <inheritdoc cref="Query{T}(Func{T}, string, int)" />
    [OverloadResolutionPriority(1)]
    protected Query<T> Query<T>(Func<IRead<T>> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(read);
        return Site<Query<T>>(member, line) ?? Keep(member, line, ct => read().Run(ct));
    }

    /// <summary>
    ///     A write this component sends, with its state to show: <c>Command Close =&gt; Command(() =&gt; Periods.StartClosing(Id, v));</c>.
    ///     The same call site gives the same command for the component's life.
    /// </summary>
    /// <param name="run">The write — an entry.</param>
    /// <param name="member">Filled in by the compiler.</param>
    /// <param name="line">Filled in by the compiler.</param>
    /// <returns>The command.</returns>
    protected Command Command(Func<Task> run, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Site<Command>(member, line) ?? Remember(member, line, new Command(run));
    }

    /// <summary>A write this component sends per argument: <c>Command&lt;PeriodId&gt; Delete =&gt; Command((PeriodId id) =&gt; Periods.Delete(id));</c>.</summary>
    /// <typeparam name="TArg">What each send is about.</typeparam>
    /// <inheritdoc cref="Command(Func{Task}, string, int)" />
    protected Command<TArg> Command<TArg>(Func<TArg, Task> run, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
        where TArg : notnull
    {
        ArgumentNullException.ThrowIfNull(run);
        return Site<Command<TArg>>(member, line) ?? Remember(member, line, new Command<TArg>(run));
    }

    /// <summary>A write this component sends per argument that answers with what it made.</summary>
    /// <typeparam name="TArg">What each send is about.</typeparam>
    /// <typeparam name="TResult">What a send answers with.</typeparam>
    /// <inheritdoc cref="Command(Func{Task}, string, int)" />
    [OverloadResolutionPriority(1)]
    protected Command<TArg, TResult> Command<TArg, TResult>(Func<TArg, Task<TResult>> run, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0)
        where TArg : notnull
    {
        ArgumentNullException.ThrowIfNull(run);
        return Site<Command<TArg, TResult>>(member, line) ?? Remember(member, line, new Command<TArg, TResult>(run));
    }

    /// <summary>
    ///     Reads again every query of this component that named <paramref name="e" />'s type with <c>.On&lt;E&gt;()</c> —
    ///     machinery: the generated registration hands it the events those queries name.
    /// </summary>
    /// <param name="e">The event published.</param>
    /// <returns>The reads.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public Task ReloadOn(object e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (_live is not { } live || Volatile.Read(ref live.Queries) is not { } queries)
        {
            return Task.CompletedTask;
        }

        ILiveQuery[] hearing;
        lock (queries)
        {
            hearing = [.. queries.All.Where(query => query.Hears(e))];
        }

        if (hearing.Length == 0)
        {
            return Task.CompletedTask;
        }

        // Not a reload: a result the tenant's sessions share was outdated as the event was published (SharedQueries), so
        // the sessions hearing it read it once between them, and a query that read since reads nothing more.
        var at = Clock.Now;
        return Task.WhenAll(hearing.Select(query => query.Heard(at)));
    }

    private T? Site<T>(string member, int line)
        where T : class
    {
        if (_live is not { } live || Volatile.Read(ref live.Queries) is not { } queries)
        {
            return null;
        }

        lock (queries)
        {
            return queries.Sites.TryGetValue((member, line), out var kept) ? (T)kept : null;
        }
    }

    /// <summary>
    ///     A query the framework declares for a component of its own, describing the call site itself — what the
    ///     generator writes for an app's.
    /// </summary>
    internal Query<T> Query<T>(QuerySite site, Func<CancellationToken, Task<T>> read, [CallerMemberName] string member = "", [CallerLineNumber] int line = 0) =>
        Site<Query<T>>(member, line) ?? Keep(member, line, read, site);

    private Query<T> Keep<T>(string member, int line, Func<CancellationToken, Task<T>> read, QuerySite? site = null)
    {
        var query = new Query<T>(this, site ?? QuerySites.Find(GetType(), member, line), read);
        var queries = Held();
        Query<T> kept;
        lock (queries)
        {
            kept = queries.Sites.TryGetValue((member, line), out var held) ? (Query<T>)held : query;
            if (ReferenceEquals(kept, query))
            {
                queries.Sites[(member, line)] = query;
                queries.All.Add(query);
            }
        }

        if (!ReferenceEquals(kept, query))
        {
            ((ILiveQuery)query).Leave();
        }

        return kept;
    }

    private T Remember<T>(string member, int line, T made)
        where T : class
    {
        var queries = Held();
        lock (queries)
        {
            if (queries.Sites.TryGetValue((member, line), out var kept))
            {
                return (T)kept;
            }

            queries.Sites[(member, line)] = made;
            return made;
        }
    }

    // The component left the page: its queries stop reading, and nothing reaches them any more.
    private void LeaveQueries()
    {
        if (_live is not { } live || Volatile.Read(ref live.Queries) is not { } queries)
        {
            return;
        }

        ILiveQuery[] leaving;
        lock (queries)
        {
            leaving = [.. queries.All];
            queries.All.Clear();
        }

        foreach (var query in leaving)
        {
            query.Leave();
        }
    }

    private ComponentQueries Held()
    {
        var live = Live;
        return Volatile.Read(ref live.Queries) ?? Interlocked.CompareExchange(ref live.Queries, new ComponentQueries(), null) ?? live.Queries;
    }

    // What a component's Query(…) and Command(…) calls keep: the one made at each call site, and the queries among
    // them, to stop when the component leaves.
    private sealed class ComponentQueries
    {
        public Dictionary<(string Member, int Line), object> Sites { get; } = [];

        public List<ILiveQuery> All { get; } = [];
    }
}
