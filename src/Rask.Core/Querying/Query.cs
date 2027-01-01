using System.Runtime.CompilerServices;
using Rask.Core.Live;
using Rask.Core.Querying;

namespace Rask.Core;

/// <summary>
///     What a component reads, declared as a member. It is read once and kept, and read again by itself as soon as anybody saves what it
///     shows.
/// </summary>
/// <remarks>
///     <para>
///         Write it once, as a member with <c>=></c>, and read it in <c>Render</c> as often as you like. Nothing is loaded in a hook, and
///         nothing is told that the data is old.
///     </para>
///     <list type="table">
///         <listheader><term>It is read again when</term><description></description></listheader>
///         <item><term>a value it uses changes</term><description><c>Page</c> above: the notes before stay on screen until the new ones are here</description></item>
///         <item><term>a <c>Note</c> is saved</term><description>on this page, by another user or in a job</description></item>
///         <item><term>an event is published</term><description><c>.On&lt;PricesImported&gt;()</c>, for a query over a service of yours</description></item>
///         <item><term>you ask</term><description><c>Notes.Reload()</c></description></item>
///     </list>
///     <para><b>What it says</b></para>
///     <list type="table">
///         <listheader><term>Read</term><description>You get</description></listheader>
///         <item><term><c>Notes.Data</c></term><description>the notes, or <c>null</c> before the first are here</description></item>
///         <item><term><c>Notes.State</c></term><description><c>Pending</c>, <c>Failed</c> or <c>Loaded</c>, one at a time</description></item>
///         <item><term><c>Notes.IsFetching</c></term><description>whether a read is on its way, the first or a later one</description></item>
///         <item><term><c>await Notes</c></term><description>the notes, in a handler</description></item>
///     </list>
///     <para>
///         Where an empty list will do while it loads, write <c>Notes.Data ?? []</c>. A first request waits for its queries, so the page
///         arrives with its rows and "Loading…" is seen only after a move inside the app. <c>Loaded</c> also says
///         <c>IsPlaceholder</c>, when these are still the rows of the value before, and <c>Error</c>, when reading them again failed.
///     </para>
///     <para>
///         A query takes what the read answers: an aggregate's <c>Where(…)</c>, a task, or a value. A call that is not Rask's gets the
///         token: <c>Query(ct => rates.Load(ct))</c>.
///     </para>
///     <code source="QueryParcelsDemo.cs">https://rask.sh/docs/guides/query/</code>
///     <para><b>The common mistake</b></para>
///     <para>
///         Changing the rows it answered. Several open pages may hold the same ones. Save through the aggregate, and every page reads them
///         again.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record NoteText(string Value) : Text(Value, MaxLength: 500);
///
/// public sealed partial class Note : Aggregate<NoteId>
/// {
///     public Moment CreatedAt { get; }
///     public NoteText Text { get; private set; }
///
///     public static Task<Note> Create(CreateRequest r) => Create<Note>(r);
/// }
///
/// [Route("/notes")]
/// public sealed partial class NotesPage : Component
/// {
///     [QueryParam] public int Page { get; set; } = 1;
///
///     private Query<List<NoteRead>> Notes => Query(() =>
///         Note.OrderByDescending(n => n.CreatedAt).Skip((Page - 1) * 20).Take(20));
///
///     protected override Component? Render() => Notes.State switch
///     {
///         Pending => P["Loading…"],
///         Failed => P["The notes could not be read."],
///         Loaded<List<NoteRead>> notes => Ul[notes.Data.Select(n => Li.Key(n.Id)[n.Text])],
///     };
/// }
///     ]]></code>
/// </example>
/// <typeparam name="T">What the query reads.</typeparam>
/// <page address="query" title="Queries" group="Data" order="6" steps="none" description="Read data in a C# component as a member: kept, keyed by the values it uses, and read again by itself when anybody saves what it shows." search="Queries in C# components: data that stays current" />
public sealed class Query<T> : IQueryLoad, ILiveQuery
{
    private const int Attempts = 3;

    private readonly Component _owner;

    // The live session the query was made in, whose work its reads are: null outside one.
    private readonly LiveSessionBase? _session;

    // The page whose published events it hears: the session, or a page under test. Null outside one.
    private readonly ILiveEventHost? _host;
    private readonly QuerySite _site;
    private readonly string _member;
    private readonly LiveQueryTable _table;
    private readonly Func<CancellationToken, Task<T>> _read;
    private readonly QueryReaders _readers = new();
    private readonly Lock _gate = new();
    private QueryCell _cell;
    private QueryCell? _previous;
    private Dictionary<Type, Func<object, bool>>? _on;
    private (SharedKey Key, SharedResult Result)? _held;
    private long _advancedIn;
    private bool _gone;

    // A render drew whether a read is on its way: such a page is drawn as one begins, not only as its rows land.
    private bool _fetchingShown;

    // What the owner's last render drew from it and when that arrived, and the aggregates its last read loaded by hand:
    // what the page showed, for an entry its event calls with no version (ShownVersions). One reference per change.
    private object? _shown;
    private long _shownAt;

    // The rows drawn before those: what a question asked over them is judged by once the page has drawn others.
    private object? _shownBefore;
    private ShownNote[]? _notes;
    private List<ShownNote>? _reading;
    private LoadedFrom? _loaded;

    internal Query(Component owner, QuerySite site, string member, Func<CancellationToken, Task<T>> read)
    {
        _owner = owner;
        var handle = (LiveRenderContext.CurrentSync ?? LiveRenderContext.Current)?.Handle;
        _session = handle as LiveSessionBase;
        _host = handle as ILiveEventHost;
        _site = site;
        _member = member;
        _read = read;
        _cell = new QueryCell(site.KeyOf(owner, member));
        _table = LiveQueries.Add(this, site.Reads);
    }

    /// <summary>What was read, or <c>default</c> until the first read lands — the rows before while a new key loads.</summary>
    public T? Data
    {
        get
        {
            var cell = Touch();
            if (cell.HasData)
            {
                Showing(cell.Data);
                return (T?)cell.Data;
            }

            if (_previous is { HasData: true } previous)
            {
                Showing(previous.Data);
                return (T?)previous.Data;
            }

            return default;
        }
    }

    /// <summary>
    ///     What it holds: <see cref="Pending" /> until the first read lands, then <see cref="Loaded{T}" /> — the rows before
    ///     (<see cref="Loaded{T}.IsPlaceholder" />) while a new key loads — or <see cref="Failed" /> when there are none to show.
    /// </summary>
    public QueryState<T> State
    {
        get
        {
            var cell = Touch();
            if (cell.HasData)
            {
                Showing(cell.Data);
                return LoadedOf(cell.Data, isPlaceholder: false, cell.Error);
            }

            if (_previous is { HasData: true } previous)
            {
                Showing(previous.Data);
                return LoadedOf(previous.Data, isPlaceholder: true, cell.Error);
            }

            return cell.Error is { } error ? new Failed(error) : Pending.Instance;
        }
    }

    bool IQueryLoad.IsLoading => Touch() is { HasData: false, Error: null } && _previous is not { HasData: true };

    bool IQueryLoad.IsPlaceholder => IsPlaceholder;

    /// <summary>What is on screen is the rows before: the read for the new values is on its way.</summary>
    internal bool IsPlaceholder => !Touch().HasData && _previous is { HasData: true };

    // The values the lambda read, as one object while they stay: another one is another question, and so another answer.
    internal object Question => _cell;

    /// <summary>Whatever the last read threw, or null. A failed reread keeps the rows it had beside it.</summary>
    internal Exception? Error => Touch().Error;

    /// <summary>A read is on its way — the first, or one refreshing rows already on screen.</summary>
    public bool IsFetching
    {
        get
        {
            _fetchingShown |= LiveRenderContext.CurrentSync is not null;
            return Touch().InFlight is not null;
        }
    }

    /// <summary>
    ///     Reads again when <typeparamref name="TEvent" /> is published — the events that change what a service
    ///     answers: <c>Query(() =&gt; board.Statuses()).On&lt;PrinterBoardChanged&gt;()</c>. Chain one per event.
    /// </summary>
    /// <typeparam name="TEvent">The event that changes what this query reads.</typeparam>
    /// <returns>This query.</returns>
    public Query<T> On<TEvent>() => Hear(typeof(TEvent), static _ => true);

    /// <summary>
    ///     Reads again when a <typeparamref name="TEvent" /> that <paramref name="when" /> picks is published:
    ///     <c>.On&lt;DeliveryImported&gt;(e =&gt; e.Delivery == Id)</c>.
    /// </summary>
    /// <typeparam name="TEvent">The event that changes what this query reads.</typeparam>
    /// <param name="when">Which of them do.</param>
    /// <returns>This query.</returns>
    public Query<T> On<TEvent>(Func<TEvent, bool> when)
    {
        ArgumentNullException.ThrowIfNull(when);
        return Hear(typeof(TEvent), e => when((TEvent)e));
    }

    /// <summary>Reads again now, whatever it holds, and shows the new rows when they land.</summary>
    /// <returns>The read, to wait for.</returns>
    public Task Reload()
    {
        var cell = Advance();
        cell.Outdate();
        var reading = Fetch(cell);
        _readers.RenderAll();
        return reading;
    }

    /// <summary>The rows as they are now — read first if they are not there or out of date: <c>var rows = await Rows;</c>.</summary>
    /// <returns>An awaiter of the rows.</returns>
    public TaskAwaiter<T> GetAwaiter() => Settled().GetAwaiter();

    private async Task<T> Settled()
    {
        var cell = Advance();
        if (cell.Stale || cell.InFlight is not null)
        {
            await Fetch(cell).ConfigureAwait(false);
        }

        if (cell.Error is { } error && !cell.HasData)
        {
            throw error;
        }

        return (T)cell.Data!;
    }

    private Query<T> Hear(Type e, Func<object, bool> when)
    {
        lock (_gate)
        {
            (_on ??= [])[e] = when;
        }

        return this;
    }

    bool ILiveQuery.Hears(object e)
    {
        Func<object, bool>? when;
        lock (_gate)
        {
            if (_on is null || !_on.TryGetValue(e.GetType(), out when))
            {
                return false;
            }
        }

        return when(e);
    }

    Component ILiveQuery.Owner => _owner;

    object? ILiveQuery.Drawn => Data;

    object? ILiveQuery.Shown => _shown;

    long ILiveQuery.ShownAt => _shownAt;

    object? ILiveQuery.ShownBefore => _shownBefore;

    object? ILiveQuery.Held => _cell.HasData ? _cell.Data : null;

    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Asked only whether the page would still show the same: a read that fails cannot say so.")]
    async Task<object?> ILiveQuery.ReadHere()
    {
        using var page = PageReads.None();
        try
        {
            return await _read(_owner.LifetimeTokenInternal).ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    IReadOnlyList<ShownNote>? ILiveQuery.Notes => _notes;

    IReadOnlyList<Type>? ILiveQuery.Reads => _site.Reads;

    void ILiveQuery.Note(ShownNote note)
    {
        lock (_gate)
        {
            (_reading ??= []).Add(note);
        }
    }

    // The same case as long as it says the same, so a render that reads it again makes nothing.
    private Loaded<T> LoadedOf(object? data, bool isPlaceholder, Exception? error)
    {
        if (_loaded is { } made && ReferenceEquals(made.From, data) && made.Case.IsPlaceholder == isPlaceholder && ReferenceEquals(made.Case.Error, error))
        {
            return made.Case;
        }

        var loaded = new Loaded<T>((T)data!) { IsPlaceholder = isPlaceholder, Error = error };
        _loaded = new LoadedFrom(data, loaded);
        return loaded;
    }

    private sealed record LoadedFrom(object? From, Loaded<T> Case);

    // Drawn in a render: the rows the page shows now. Written only when they change, so a render of the same rows pays a
    // reference compare.
    private void Showing(object? data)
    {
        if (!ReferenceEquals(data, _shown) && LiveRenderContext.CurrentSync is not null)
        {
            _shownBefore = _shown;
            _shown = data;
            _shownAt = System.Diagnostics.Stopwatch.GetTimestamp();
        }
    }

    // The loads the read that just landed made by hand (UpdateRequest.Of, Find inside the lambda) are the ones it shows.
    private void Landed()
    {
        lock (_gate)
        {
            _notes = _reading?.ToArray();
            _reading = null;
        }
    }

    void ILiveQuery.Outdated(long change, DateTimeOffset at)
    {
        var cell = _cell;
        if (!_gone && cell.Outdate(change, at) && !ReadsBeforeDrawing(cell))
        {
            _readers.RenderAll(saved: true);
        }
    }

    // Whether the page is drawn once for the save, when the new rows are there: it shows the ones the cell holds, and a
    // render now would draw them again. Not where the last rows were not drawn — nobody shows the query any more, or the
    // page is held back —: the render it owes, or the next one, reads if it shows it.
    private bool ReadsBeforeDrawing(QueryCell cell)
    {
        if (_fetchingShown || _session is not { MayReadBeforeDrawing: true } session)
        {
            return false;
        }

        // The read on its way began before the save: it lands out of date, and the render that draws it reads again.
        if (cell.InFlight is not null)
        {
            return true;
        }

        if (cell.Data is not { } rows || !ReferenceEquals(rows, _shown))
        {
            return false;
        }

        session.ReadBeforeDrawing(this);
        return true;
    }

    Task ILiveQuery.ReadOutdated()
    {
        // Another question by now is asked by the render that shows it, which Advance has asked for.
        var cell = Advance();
        return !_gone && cell is { Stale: true, HasData: true } ? Fetch(cell) : Task.CompletedTask;
    }

    void ILiveQuery.LeaveToTheNextRender() => _readers.MarkAll();

    Task ILiveQuery.Heard(DateTimeOffset at)
    {
        var cell = Advance();
        if (_gone || !cell.Outdate(0, at))
        {
            return Task.CompletedTask;
        }

        // Heard in a batch of its session's deliveries: read once, as the batch's handlers are done, however many of its
        // events the query hears (LiveDeliveries).
        if (_host is { HandlingLiveEvents: true } host)
        {
            host.OweReadAfterLiveEvents(this);
            return Task.CompletedTask;
        }

        var reading = Fetch(cell);
        _readers.RenderAll();
        return reading;
    }

    Task ILiveQuery.ReadOwed()
    {
        var cell = Advance();
        if (_gone || !cell.Stale)
        {
            return Task.CompletedTask;
        }

        var reading = Fetch(cell);
        _readers.RenderAll();
        return reading;
    }

    void ILiveQuery.Forget()
    {
        _cell.Forget();
        _previous = null;
        _readers.RenderAll();
    }

    void ILiveQuery.Leave()
    {
        _gone = true;
        _cell.Stop();
        _table.Remove(this, _site.Reads);
        _readers.Clear();
        LetGo();
    }

    // A read in a render: the key followed, the reader noted, a fetch started when the cell owes one, and a server
    // render waits for a cell with nothing true to show — none yet, or out of date after a save.
    private QueryCell Touch()
    {
        var cell = Advance();
        if (_gone)
        {
            return cell;
        }

        var reader = _readers.Reading(out var pass);
        if (cell.Stale && cell.InFlight is null)
        {
            _ = Fetch(cell);
        }

        // Only now: rows that came back inside the fetch are the ones this very render draws, and need no other render.
        if (reader is not null)
        {
            reader.LastReadIn = pass;
        }

        if ((!cell.HasData || cell.Stale) && cell.InFlight is { } reading)
        {
            LiveRenderContext.AwaitBeforeFirstPaint(reading, _owner);
        }

        return cell;
    }

    // The values the lambda reads, once per render pass: other ones move the query to a cell of their own, and the
    // rows it had stay on screen until the new ones land.
    private QueryCell Advance()
    {
        LiveRenderContext.RenderOwner(out var pass);
        if (_gone || !_site.HasKey || (pass != 0 && pass == _advancedIn))
        {
            return _cell;
        }

        _advancedIn = pass;
        var key = _site.KeyOf(_owner, _member);
        var cell = _cell;
        if (QuerySite.SameKey(cell.Key, key))
        {
            return cell;
        }

        cell.Stop();
        _previous = cell.HasData ? cell : _previous;
        _cell = new QueryCell(key);
        _readers.RenderAll();
        return _cell;
    }

    // A read is the session's work wherever it was asked for — a render, a save's notice in a job's Tenant.Use(other), a
    // Reload from a handler inside Tenant.Across() — so it starts as the session and in its services (EnterWorkScope).
    private Task Fetch(QueryCell cell)
    {
        if (_gone)
        {
            return Task.CompletedTask;
        }

        // Ambient only while the read starts: what it runs after its first wait keeps the flow it was started in.
        var work = _session?.EnterWorkScope();
        try
        {
            return SpawnedWork.Start(static state => state.Cell.Begin(state.Query.Read, state.Query._owner.LifetimeTokenInternal), (Cell: cell, Query: this));
        }
        finally
        {
            work?.Dispose();
        }
    }

    // Up to three attempts for a fault the next attempt may not meet; a refusal or a cancellation is the answer.
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Design",
        "CA1031:Do not catch general exception types",
        Justification = "Whatever the read threw belongs on the query as Error, for the component to render; escaping would "
                        + "fault a fetch nobody awaits.")]
    private async Task Read(QueryCell cell, int generation, CancellationToken token)
    {
        var again = cell.TakeAgain();
        for (var attempt = 1; attempt <= Attempts; attempt++)
        {
            try
            {
                var (rows, readSince) = await ReadOnce(again, token).ConfigureAwait(false);
                Landed();
                cell.Succeeded(rows, generation, readSince);
                break;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                cell.Abandoned(generation);
                return;
            }
            catch (Exception error) when (attempt >= Attempts || !QueryRetry.IsWorthIt(error))
            {
                cell.Failed(error, generation);
                break;
            }
            catch (Exception)
            {
                if (!await QueryRetry.Wait(attempt, token).ConfigureAwait(false))
                {
                    cell.Abandoned(generation);
                    return;
                }
            }
        }

        if (ReferenceEquals(cell, _cell) && cell.HasData)
        {
            _previous = null;
        }

        _readers.RenderAll(cell.ForASave);
    }

    // One attempt: the tenant's shared result when the site's read depends on the tenant alone and there is one to
    // share it with, else this session's own read. With when the read that brought the rows began.
    private async Task<(T Rows, DateTimeOffset ReadSince)> ReadOnce(bool again, CancellationToken token)
    {
        if (_site.Shared is { } shared && SharedQueries.KeyNow(shared.Reads) is { } key)
        {
            var (value, since) = await Held(shared, key).Get(Boxed, again, token).ConfigureAwait(false);
            return ((T)value!, since);
        }

        var readSince = Clock.Now;
        using (Ambient.Enter(token))
        using (QueryReads.Enter(this))
        {
            return (await _read(token).ConfigureAwait(false), readSince);
        }
    }

    // A tenant's shared read is no session's: run on no page, a Find inside it notes nothing for whichever session's flow
    // started it.
    private async Task<object?> Boxed(CancellationToken token)
    {
        using (Ambient.Enter(token))
        using (PageReads.None())
        {
            return await _read(token).ConfigureAwait(false);
        }
    }

    // The tenant's result this query holds — another one's let go when the session now reads in another tenant.
    private SharedResult Held(SharedQuery shared, SharedKey key)
    {
        (SharedKey Key, SharedResult Result)? before;
        SharedResult result;
        lock (_gate)
        {
            if (_held is { } held && held.Key == key)
            {
                return held.Result;
            }

            before = _held;
            result = shared.Hold(key, this);
            _held = (key, result);
        }

        if (before is { } previous)
        {
            shared.Release(previous.Key, previous.Result, this);
        }

        return result;
    }

    private void LetGo()
    {
        (SharedKey Key, SharedResult Result)? held;
        lock (_gate)
        {
            (held, _held) = (_held, null);
        }

        if (held is { } let && _site.Shared is { } shared)
        {
            shared.Release(let.Key, let.Result, this);
        }
    }
}
