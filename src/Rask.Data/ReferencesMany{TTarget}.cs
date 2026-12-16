using System.Collections;
using System.ComponentModel;

namespace Rask.Data;

/// <summary>
///     A set of another aggregate's ids, kept in a table of its own: <c>public ReferencesMany&lt;Card&gt; Cards { get; } = [];</c>.
///     Read by everyone and changed only by the aggregate itself (RASK180).
/// </summary>
/// <remarks>
///     <code>
/// public sealed partial class Report : Aggregate&lt;ReportId&gt;
/// {
///     public ReferencesMany&lt;Card&gt; Cards { get; } = [];
///
///     public void Watch(CardId card) =&gt; Cards.Add(card);
/// }
///
/// bool watched = report.Cards.Contains(cardId);                         // no query
/// var reports = await Report.Where(r =&gt; r.Cards.Contains(cardId));      // EXISTS over the table
///     </code>
///     <para>
///         Rask maps it as the table a hand-written link child had — <c>ReportCards</c>, keyed by (<c>ReportId</c>,
///         <c>CardId</c>), in that order — with a foreign key to the owner that goes with it, and one to the target that
///         refuses the delete of a card a report still names. A link child <c>HasMany&lt;ReportCard&gt;</c> of
///         <c>Entity&lt;(Report, Card)&gt;</c> over the same table moves to a <c>ReferencesMany</c> with no migration.
///         <c>b.ReferencesMany(r =&gt; r.Cards).ToTable(…)</c> names another table or column.
///     </para>
///     <para>
///         A set: an id is held once. <see cref="Set(IEnumerable{References{TTarget}})" /> makes it what a form's ids say and
///         writes only the difference — a row kept stays as it is, one added is inserted, one let go is deleted, all in the
///         save of the aggregate.
///     </para>
/// </remarks>
/// <typeparam name="TTarget">The aggregate referred to.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as (ReferencesMany<Card> Cards), as HasMany's
public sealed class ReferencesMany<TTarget> : IReadOnlyCollection<References<TTarget>>
#pragma warning restore CA1710
    where TTarget : class, IEntity
{
    // The ids held, in the order they were added or loaded.
    private readonly List<object> _held = [];

    // The row of each id that has one: loaded by EF Core, or made for an id added once the set was bound to its rows.
    private readonly Dictionary<object, ReferenceRow<TTarget>> _rows = [];

    // The rows of ids let go, kept so that adding one back takes its own row again rather than a second of the same key.
    private readonly Dictionary<object, ReferenceRow<TTarget>> _letGo = [];

    private Func<ReferenceRow<TTarget>>? _make;
    private RowCollection? _view;

    /// <summary>How many ids the set holds.</summary>
    public int Count => _held.Count;

    /// <summary>Whether the set holds <paramref name="target" />'s id: <c>report.Cards.Contains(cardId)</c>. In a query, an <c>EXISTS</c> over its table.</summary>
    /// <param name="target">The id, or the row itself.</param>
    public bool Contains(References<TTarget> target) => target.Key is { } key && _held.Contains(key);

    /// <summary>Adds <paramref name="target" />'s id: from the aggregate that holds the set, and only there (RASK180).</summary>
    /// <param name="target">The id, or the row itself.</param>
    /// <returns>Whether it was added: an id the set holds already is held once.</returns>
    /// <exception cref="ArgumentException"><paramref name="target" /> names no row: <c>default</c>.</exception>
    public bool Add(References<TTarget> target)
    {
        var key = KeyOf(target, nameof(target));
        if (_held.Contains(key))
        {
            return false;
        }

        _held.Add(key);
        if (_letGo.Remove(key, out var row))
        {
            _rows[key] = row;
        }

        return true;
    }

    /// <summary>Lets <paramref name="target" />'s id go — its row is deleted in the aggregate's save: from the aggregate, and only there (RASK180).</summary>
    /// <param name="target">The id, or the row itself.</param>
    /// <returns>Whether the set held it.</returns>
    public bool Remove(References<TTarget> target)
    {
        if (target.Key is not { } key || !_held.Remove(key))
        {
            return false;
        }

        if (_rows.Remove(key, out var row))
        {
            _letGo[key] = row;
        }

        return true;
    }

    /// <summary>Lets every id go: from the aggregate, and only there (RASK180).</summary>
    public void Clear()
    {
        foreach (var key in _held.ToList())
        {
            Remove(new References<TTarget>(key));
        }
    }

    /// <summary>
    ///     Makes the set what <paramref name="targets" /> say, writing only the difference: an id held and given stays as it
    ///     is, one given and not held is added, one held and not given is let go. An id given twice is held once. From the
    ///     aggregate, and only there (RASK180) — its generated <c>Update</c> does it with a form's ids.
    /// </summary>
    /// <param name="targets">The ids the set holds from now on.</param>
    /// <exception cref="ArgumentException">One of <paramref name="targets" /> names no row: <c>default</c>.</exception>
    public void Set(IEnumerable<References<TTarget>> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        // Every id is checked before the set changes: refused ids leave it as it was.
        var given = new List<object>();
        var seen = new HashSet<object>();
        foreach (var target in targets)
        {
            var key = KeyOf(target, nameof(targets));
            if (seen.Add(key))
            {
                given.Add(key);
            }
        }

        foreach (var key in _held.Where(key => !seen.Contains(key)).ToList())
        {
            Remove(new References<TTarget>(key));
        }

        foreach (var key in given)
        {
            Add(new References<TTarget>(key));
        }
    }

    /// <summary>Makes the set what the typed <paramref name="ids" /> say: see <see cref="Set(IEnumerable{References{TTarget}})" />.</summary>
    /// <typeparam name="TId">The target's id type: <c>CardId</c>.</typeparam>
    /// <param name="ids">The ids the set holds from now on.</param>
    /// <exception cref="ArgumentException">One of <paramref name="ids" /> is null.</exception>
    public void Set<TId>(IEnumerable<TId> ids)
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(ids);
        Set(ids.Select(static id => new References<TTarget>(id)).ToList());
    }

    /// <summary>The rows EF Core maps the set to, made for the ids added since. Called by generated code only.</summary>
    /// <param name="make">Makes the row type Rask generated for this set.</param>
    /// <returns>The rows, one per id held.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public ICollection<ReferenceRow<TTarget>> Rows(Func<ReferenceRow<TTarget>> make)
    {
        ArgumentNullException.ThrowIfNull(make);
        _make ??= make;
        return _view ??= new RowCollection(this);
    }

    /// <inheritdoc />
    public IEnumerator<References<TTarget>> GetEnumerator()
    {
        foreach (var key in _held.ToList())
        {
            yield return new References<TTarget>(key);
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private static object KeyOf(References<TTarget> target, string parameter) =>
        target.Key ?? throw new ArgumentException($"A set of {typeof(TTarget).Name} ids holds ids; one of them names no row.", parameter);

    // A row for every id held that has none yet, in the order the ids are held.
    private List<ReferenceRow<TTarget>> Synced()
    {
        var rows = new List<ReferenceRow<TTarget>>(_held.Count);
        foreach (var key in _held)
        {
            if (!_rows.TryGetValue(key, out var row))
            {
                row = _make?.Invoke() ?? throw new InvalidOperationException(
                    $"This set of {typeof(TTarget).Name} ids is not mapped: Rask's generated code binds it to its rows.");
                row.Target = key;
                _rows[key] = row;
            }

            rows.Add(row);
        }

        return rows;
    }

    // What EF Core reads and loads into: the rows, which follow the ids. A row EF Core adds as it loads is an id held.
    private sealed class RowCollection(ReferencesMany<TTarget> set) : ICollection<ReferenceRow<TTarget>>
    {
        public int Count => set._held.Count;

        public bool IsReadOnly => false;

        public void Add(ReferenceRow<TTarget> item)
        {
            ArgumentNullException.ThrowIfNull(item);
            if (item.Target is not { } key)
            {
                throw new InvalidOperationException($"A row of a set of {typeof(TTarget).Name} ids names no row.");
            }

            if (!set._held.Contains(key))
            {
                set._held.Add(key);
            }

            set._letGo.Remove(key);
            set._rows[key] = item;
        }

        public void Clear() => set.Clear();

        public bool Contains(ReferenceRow<TTarget> item) =>
            item?.Target is { } key && set._rows.TryGetValue(key, out var row) && ReferenceEquals(row, item);

        public void CopyTo(ReferenceRow<TTarget>[] array, int arrayIndex) => set.Synced().CopyTo(array, arrayIndex);

        public bool Remove(ReferenceRow<TTarget> item) =>
            Contains(item) && set.Remove(new References<TTarget>(item.Target!));

        public IEnumerator<ReferenceRow<TTarget>> GetEnumerator() => set.Synced().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
