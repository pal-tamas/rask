using System.Runtime.CompilerServices;
using Rask.Core.Forms;
using Rask.Core.Querying;
using Rask.Values;

namespace Rask.Core.Live;

/// <summary>
///     What one page showed of the aggregates it reads: the rows its queries handed their components, the aggregates its
///     hooks and handlers loaded by hand, and the versions its own writes saved at — the version an entry its event calls
///     with no version is checked against.
/// </summary>
/// <remarks>
///     <para>
///         Nothing is copied as the page renders: a query keeps a reference to the rows its last render drew, and the walk
///         that finds a version (<see cref="ShownScan" />) runs only when an entry asks. When the page shows one aggregate
///         twice — a dialog over the list it was opened from — the handler's own component and its ancestors are asked
///         first, then the rest of the page, the latest read first: a dialog opened at version 4 over a list that shows 5
///         is refused.
///     </para>
///     <para>
///         The page's own writes are remembered (at most <see cref="OwnWrites" />) until a render shows that version or a
///         later one, so a second click before the list has read the first save again is not refused.
///     </para>
/// </remarks>
internal sealed partial class ShownVersions
{
    /// <summary>How many of its own writes a page remembers.</summary>
    internal const int OwnWrites = 256;

    // The most aggregates one component's notes hold: a component that loads in a loop keeps its latest.
    private const int NotesPerComponent = 64;

    // A page is its render handle — a live session, a test's page; components rendered with none share one.
    private static readonly ConditionalWeakTable<object, ShownVersions> Pages = new();
    private static readonly object NoHandle = new();

    private readonly Lock _gate = new();

    // What each component of the page loaded by hand — in a hook, or in a handler once it ended.
    private readonly ConditionalWeakTable<Component, List<ShownNote>> _notes = new();

    // The page's own writes, oldest first, and what the reader was told is stored now — with what it held, to compare later.
    private readonly Dictionary<(Type, object), (RowVersion Version, StoredFields? Told)> _own = [];
    private readonly Queue<(Type, object)> _ownOrder = new();

    // The components whose loads the last refusal found stale: what the reader may reload.
    private List<Component>? _reread;

    /// <summary>The page <paramref name="component" /> is on.</summary>
    internal static ShownVersions Of(Component component) => Pages.GetValue(PageOf(component), static _ => new ShownVersions());

    /// <summary>Every load made by hand on the page <paramref name="component" /> is on; none, and nothing made for it, where nobody asked or loaded before.</summary>
    internal static List<(Component Component, ShownNote Note)> NotesOn(Component component) => Pages.TryGetValue(PageOf(component), out var page) ? page.AllNotes() : [];

    /// <summary>
    ///     What the reader had before them when they sent a form without the page's runtime, while it is taken: the page was drawn again for it, and what it shows
    ///     by now is newer. A write is checked against the older of the two. Null for every other event.
    /// </summary>
    internal ShownRows? ShownBefore { get; set; }

    /// <summary>Notes a load <paramref name="component" /> made by hand.</summary>
    internal static void Note(Component component, ShownNote note) => Of(component).Noted(component, note);

    /// <summary>The components whose loads the last refusal on <paramref name="component" />'s page found stale, taken once.</summary>
    internal static List<Component>? TakeReread(Component component)
    {
        var page = Of(component);
        lock (page._gate)
        {
            (var reread, page._reread) = (page._reread, null);
            return reread;
        }
    }

    /// <summary>
    ///     The version of the aggregate keyed <paramref name="key" /> the page showed, asked by a handler of
    ///     <paramref name="owner" /> on the page rooted at <paramref name="root" /> — <paramref name="then" />, when the
    ///     handler answers a question asked over it — and null when it never showed it.
    /// </summary>
    internal RowVersion? Shown(Component owner, Component? root, Type aggregate, Type? face, object key, ShownThen? then = null)
    {
        var handle = PageOf(owner);
        var queries = LiveQueries.Reading([aggregate]).Where(q => ReferenceEquals(PageOf(q.Owner), handle)).ToList();
        var parents = new Dictionary<Component, Component>(ReferenceEqualityComparer.Instance);
        root?.MapParents(parents);

        var found = FromOwnerUp(owner, parents, queries, aggregate, face, key, then) ?? Latest(queries, null, aggregate, face, key, then);
        return WithOwnWrites(aggregate, key, found?.Version);
    }

    /// <summary>
    ///     The page's own write saved the aggregate at <paramref name="version" />: known at once, for the writes after it in
    ///     one transaction, and known no more when that transaction rolls back.
    /// </summary>
    internal void Saved(Type aggregate, object key, RowVersion version)
    {
        (RowVersion Version, StoredFields? Told)? before;
        lock (_gate)
        {
            before = _own.TryGetValue((aggregate, key), out var known) ? known : null;
            Own(aggregate, key, version);
        }

        SpawnedWork.OnceOver(committed =>
        {
            if (!committed)
            {
                TakeBack(aggregate, key, before);
            }
        });
    }

    private void TakeBack(Type aggregate, object key, (RowVersion Version, StoredFields? Told)? before)
    {
        lock (_gate)
        {
            if (before is { } known)
            {
                Own(aggregate, key, known.Version, known.Told);
            }
            else
            {
                _own.Remove((aggregate, key));
            }
        }
    }

    /// <summary>
    ///     A write checked against what the page showed was refused: every query of the page reading the aggregate reads it
    ///     again, its next try is checked against <paramref name="current" />, and the components that loaded it by hand
    ///     are kept for the reader's reload. Refused inside a transaction of the app's own, all of it waits for that
    ///     transaction's end (<see cref="SpawnedWork.OnceOver" />).
    /// </summary>
    internal void Refused(Component on, Type aggregate, object key, RowVersion? current, StoredFields? told = null) =>
        SpawnedWork.OnceOver(_ => RefusedNow(on, aggregate, key, current, told));

    private void RefusedNow(Component on, Type aggregate, object key, RowVersion? current, StoredFields? told)
    {
        var handle = PageOf(on);
        List<Component> loaded = [];
        lock (_gate)
        {
            if (current is { } now)
            {
                Own(aggregate, key, now, told);
            }

            foreach (var (component, notes) in _notes)
            {
                if (notes.Exists(n => n.Is(aggregate, key)))
                {
                    loaded.Add(component);
                }
            }

            _reread = loaded;
        }

        foreach (var query in LiveQueries.Reading([aggregate]).Where(q => ReferenceEquals(PageOf(q.Owner), handle)))
        {
            _ = query.Reload();
        }
    }

    private static object PageOf(Component component) => component.RenderHandle ?? NoHandle;

    private void Noted(Component component, ShownNote note)
    {
        lock (_gate)
        {
            var notes = _notes.GetValue(component, static _ => []);
            notes.RemoveAll(n => n.Is(note.Aggregate, note.Key));
            if (notes.Count >= NotesPerComponent)
            {
                notes.RemoveAt(0);
            }

            notes.Add(note);
        }
    }

    // The handler's component, then each ancestor: the first that shows the aggregate answers, its latest read.
    private ShownNote? FromOwnerUp(
        Component owner, Dictionary<Component, Component> parents, List<ILiveQuery> queries, Type aggregate, Type? face,
        object key, ShownThen? then)
    {
        for (Component? at = owner; at is not null; at = parents.GetValueOrDefault(at))
        {
            if (Latest(queries, at, aggregate, face, key, then) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    // The latest the page — or only `of`, when given — shows of the aggregate: in its queries' rows, the loads their reads
    // made, and the loads its components made by hand.
    private ShownNote? Latest(List<ILiveQuery> queries, Component? of, Type aggregate, Type? face, object key, ShownThen? then)
    {
        ShownNote? latest = null;
        foreach (var query in queries)
        {
            if (of is not null && !ReferenceEquals(query.Owner, of))
            {
                continue;
            }

            var projected = query.Reads is [var only] && only == aggregate;
            var drawn = then?.Of(query) ?? ShownThen.Drawn.By(query);
            if (ShownScan.Find(drawn.Shown, aggregate, face, key, projected) is { } version)
            {
                latest = Later(latest, new ShownNote(aggregate, key, version, drawn.At));
            }

            foreach (var note in drawn.Notes ?? [])
            {
                latest = note.Is(aggregate, key) ? Later(latest, note) : latest;
            }
        }

        foreach (var (component, note) in NotesOf(aggregate, key, then))
        {
            latest = of is null || ReferenceEquals(component, of) ? Later(latest, note) : latest;
        }

        return latest;
    }

    private static ShownNote Later(ShownNote? best, ShownNote candidate) =>
        best is { } held && held.At >= candidate.At ? held : candidate;

    // The page's own write wins until the page shows that version or a later one.
    private RowVersion? WithOwnWrites(Type aggregate, object key, RowVersion? shown)
    {
        lock (_gate)
        {
            if (!_own.TryGetValue((aggregate, key), out var known))
            {
                return shown;
            }

            var own = known.Version;

            if (shown is { } seen && seen >= own)
            {
                _own.Remove((aggregate, key));
                return seen;
            }

            return own;
        }
    }

    private void Own(Type aggregate, object key, RowVersion version, StoredFields? told = null)
    {
        if (_own.TryAdd((aggregate, key), (version, told)))
        {
            _ownOrder.Enqueue((aggregate, key));
            while (_ownOrder.Count > OwnWrites && _ownOrder.TryDequeue(out var oldest))
            {
                _own.Remove(oldest);
            }

            return;
        }

        _own[(aggregate, key)] = (version, told);
    }
}
