using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Rask.Data;

/// <summary>
///     The children an aggregate holds, read by everyone and changed only by the aggregate itself (RASK180): its own
///     verbs add and remove them one by one, and its generated <c>Update</c> alone makes them what a form's rows say
///     (RASK309).
/// </summary>
/// <remarks>
///     <code>
/// public sealed class Supply : Aggregate&lt;SupplyId&gt;, IUpdatable
/// {
///     public HasMany&lt;SupplyPart&gt; Parts { get; } = [];
///
///     public void Spare(SupplyPart part) =&gt; Parts.Add(part);
/// }
///
/// await Supply.Update(id, version, …, parts: [new SupplyPartRow(…, Id: kept), new SupplyPartRow(…)]);
///     </code>
///     <para>
///         The generated <c>Update</c> takes the children as rows of a generated <c>{Child}Row</c>, as Rails'
///         <c>accepts_nested_attributes_for</c> does: a row whose <c>Id</c> is a child's writes that child, a row with none
///         adds one, a child no row names goes. Nothing else writes the whole list — a hand-written one is RASK309.
///     </para>
///     <para>
///         Declared <c>{ get; } = [];</c>, the one way (RASK201 reports <c>= new()</c> and a <c>partial</c>
///         declaration, and its quick-fix writes <c>= []</c>). A collection expression with children in it —
///         <c>= [SupplyPart.Spare()]</c> — starts the aggregate with them; starting the property so from another type is
///         RASK180's.
///     </para>
///     <para>
///         It is the collection EF Core maps — the property's own backing field — so the aggregate declares no private
///         <c>List&lt;T&gt;</c> and no read-only view of it, and moving from that pair to a <c>HasMany</c> is no
///         migration: the navigation keeps its name and the child its foreign key. EF Core loads into it and tracks it as
///         any collection of children: a child added is inserted, one changed is updated, one let go is deleted, all in
///         the save of the aggregate, and the save's domain step asks each its rules under its row —
///         <c>Parts[1].Quantity</c>.
///     </para>
///     <para>
///         A store keeps no order of its own, so the children load in whatever order it returns them. Where the order
///         is the data — the lines of a document — say so in the aggregate's <c>Configure</c>:
///         <c>b.InOrder(s =&gt; s.Parts)</c> stores each child's place (<see cref="Columns.Position" />) and loads them
///         back in it.
///     </para>
///     <para>
///         <b>Another aggregate's rows</b> — <c>public HasMany&lt;Transaction&gt; Transactions { get; } = [];</c>, where each
///         <c>Transaction</c> names this aggregate by its <c>BelongsTo&lt;TransactionFile&gt;</c> — are its <b>dependents</b>:
///         never loaded into it, held or saved by it, but asked as a query (<c>await Transactions.Count(t =&gt; …)</c>,
///         <c>Any</c>, <c>Where</c>, in SQL and under the tenant in flight), and deleted with it when it is deleted — their
///         rules asked first, then the database's cascade. Such a <c>HasMany</c> holds no rows: adding to it, or reading it as a list, throws.
///     </para>
/// </remarks>
/// <typeparam name="TChild">The child: an <see cref="Entity{TId}" /> that is not an aggregate — or the dependent aggregate.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as (HasMany<Pistol> Pistols), decided in the relationships plan; "ChildCollection" says the mechanism
public sealed class HasMany<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild>
#pragma warning restore CA1710
    : IReadOnlyList<TChild>, ICollection<TChild>
    where TChild : class, IEntity
{
    private readonly List<TChild> _held = [];

    // Where each child EF Core loaded was stored, while it loads them in: what Add orders them by (InOrder only).
    private Dictionary<TChild, int>? _loaded;

    // The aggregate this HasMany of dependents is on, and the rows that name it: set as the aggregate is made.
    private object? _owner;
    private object? _dependents;

    /// <summary>How many children there are.</summary>
    /// <exception cref="InvalidOperationException">The rows are another aggregate's, held by none: ask <c>await Count()</c>.</exception>
    public int Count => Held.Count;

    bool ICollection<TChild>.IsReadOnly => false;

    /// <summary>The child at <paramref name="index" />.</summary>
    /// <param name="index">The position.</param>
    public TChild this[int index] => Held[index];

    /// <summary>What queries the dependents of the aggregate this is on; null for a HasMany of children.</summary>
    internal object? Dependents => _dependents;

    /// <summary>The aggregate this HasMany of dependents is on; null for a HasMany of children.</summary>
    internal object? Owner => _owner;

    // The children — of a HasMany of children: another aggregate's rows are queried, never held.
    private List<TChild> Held => _owner is null
        ? _held
        : throw new InvalidOperationException(
            $"{_owner.GetType().Name} holds no {typeof(TChild).Name}: each is an aggregate of its own that names it. Ask them " +
            $"as a query — await Count(…), Any(…), Where(…) — and make each through {typeof(TChild).Name}'s own writes.");

    /// <summary>Adds <paramref name="item" />: from the aggregate that holds these children, and only there (RASK180).</summary>
    /// <param name="item">The child.</param>
    public void Add(TChild item)
    {
        ArgumentNullException.ThrowIfNull(item);

        // A child EF Core loads goes where it was stored (Columns.Position, under InOrder), whatever order the rows came back in.
        if (ChildPositions.Take(item) is { } position)
        {
            _loaded ??= new Dictionary<TChild, int>(ReferenceEqualityComparer.Instance);
            var at = _held.FindIndex(held => _loaded.TryGetValue(held, out var other) && other > position);
            _loaded[item] = position;
            _held.Insert(at < 0 ? _held.Count : at, item);
            return;
        }

        Held.Add(item);
    }

    /// <summary>Adds each of <paramref name="children" />, in their order: from the aggregate, and only there (RASK180).</summary>
    /// <param name="children">The children.</param>
    public void Add(IEnumerable<TChild> children)
    {
        ArgumentNullException.ThrowIfNull(children);

        foreach (var child in children.ToList())
        {
            Add(child);
        }
    }

    /// <summary>Lets <paramref name="item" /> go — it is deleted in the aggregate's save: from the aggregate, and only there (RASK180).</summary>
    /// <param name="item">The child.</param>
    /// <returns>Whether it was held.</returns>
    public bool Remove(TChild item) => Held.Remove(item);

    /// <summary>Lets go of every child <paramref name="match" /> picks: from the aggregate, and only there (RASK180).</summary>
    /// <param name="match">Which children go.</param>
    /// <returns>How many went.</returns>
    public int RemoveAll(Func<TChild, bool> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        return Held.RemoveAll(child => match(child));
    }

    /// <summary>Lets go of every child: from the aggregate, and only there (RASK180).</summary>
    public void Clear()
    {
        Held.Clear();
        _loaded = null;
    }

    /// <summary>
    ///     Makes the children what <paramref name="rows" /> say, in their order: a row whose key is a child's <c>Id</c>
    ///     updates that child, any other row adds one, and a child no row names is let go. The generated <c>Update</c>'s
    ///     alone (<see cref="GeneratedModelWrites.Children{TChild, TRow}" />): no hand-written code writes a whole list.
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     Two rows name the same key — the rows are refused rather than one child updated twice; or a key is not of the
    ///     children's id type.
    /// </exception>
    internal void Set<TRow>(IEnumerable<TRow> rows, Func<TRow, object?> key, Func<TRow, TChild> add, Action<TChild, TRow> update)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(add);
        ArgumentNullException.ThrowIfNull(update);

        // Every key is checked before any child is touched: refused rows leave the children as they were.
        var held = HeldBy(static child => (child as IKeyedEntity)?.Key);
        var specs = rows.Select(row => (Spec: row, Id: key(row))).ToList();
        if (ForeignKey(specs, held) is { } foreign)
        {
            throw new ArgumentException(foreign, nameof(key));
        }

        ThrowOnKeyNamedTwice(specs, nameof(rows));
        Replace(specs, held, add, update);
    }

    /// <summary>
    ///     Makes a link what <paramref name="ids" /> say — the children that each name one row of another aggregate: a
    ///     child whose key is among the ids stays, an id no child holds adds one, and a child whose key is not among them
    ///     is let go. The generated <c>Update</c>'s alone (<see cref="GeneratedModelWrites.Links{TChild, TKey}" />).
    /// </summary>
    /// <exception cref="ArgumentException">An id is given twice or is <see langword="null" />, or two children hold one.</exception>
    internal void Set<TKey>(IEnumerable<TKey> ids, Func<TChild, TKey> childKey, Func<TKey, TChild> add)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(childKey);
        ArgumentNullException.ThrowIfNull(add);

        var rows = ids.Select(static id => (Spec: id, Id: (object?)id)).ToList();
        if (rows.Exists(static row => row.Id is null))
        {
            throw new ArgumentException($"A link to {typeof(TChild).Name} names the other side's id; one of the ids is null.", nameof(ids));
        }

        ThrowOnKeyNamedTwice(rows, nameof(ids));
        Replace(rows, HeldOnce(childKey), add, static (_, _) => { });
    }

    /// <inheritdoc />
    public IEnumerator<TChild> GetEnumerator() => Held.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    bool ICollection<TChild>.Contains(TChild item) => Held.Contains(item);

    void ICollection<TChild>.CopyTo(TChild[] array, int arrayIndex) => Held.CopyTo(array, arrayIndex);

    /// <summary>Makes this the HasMany of the dependents of <paramref name="owner" />, which <paramref name="rows" /> queries.</summary>
    /// <exception cref="InvalidOperationException">It was started with rows: another aggregate's are never held.</exception>
    internal void Bind(object owner, object rows)
    {
        if (_held.Count > 0)
        {
            throw new InvalidOperationException(
                $"{owner.GetType().Name} starts with no {typeof(TChild).Name}: each is an aggregate of its own, made through its own " +
                $"writes and naming {owner.GetType().Name} by its BelongsTo. Declare the HasMany '= [];'.");
        }

        (_owner, _dependents) = (owner, rows);
    }

    // The rows' children in their order, and those no row named let go.
    private void Replace<TSpec>(
        List<(TSpec Spec, object? Id)> rows,
        Dictionary<object, TChild> unmatched,
        Func<TSpec, TChild> add,
        Action<TChild, TSpec> update)
    {
        var kept = new List<TChild>(rows.Count);
        foreach (var (spec, id) in rows)
        {
            if (id is not null && unmatched.Remove(id, out var held))
            {
                update(held, spec);
                kept.Add(held);
                continue;
            }

            kept.Add(add(spec) ?? throw new InvalidOperationException($"The Update made no {typeof(TChild).Name} of a row."));
        }

        _held.Clear();
        _held.AddRange(kept);
        _loaded = null;
    }

    private Dictionary<object, TChild> HeldBy(Func<TChild, object?> key)
    {
        var held = new Dictionary<object, TChild>();
        foreach (var child in Held)
        {
            if (key(child) is { } id)
            {
                held[id] = child;
            }
        }

        return held;
    }

    // The children by a key of their own, which two of them holding would leave one unmatched.
    private Dictionary<object, TChild> HeldOnce<TKey>(Func<TChild, TKey> childKey)
    {
        var held = new Dictionary<object, TChild>();
        foreach (var child in Held)
        {
            if ((object?)childKey(child) is { } id && !held.TryAdd(id, child))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Two {typeof(TChild).Name} children hold the same key, '{id}'."),
                    nameof(childKey));
            }
        }

        return held;
    }

    // A key of another type than the children's ids would match none of them and replace every child.
    private static string? ForeignKey<TSpec>(List<(TSpec Spec, object? Id)> rows, Dictionary<object, TChild> held)
    {
        if (held.Keys.FirstOrDefault()?.GetType() is not { } idType ||
            rows.FirstOrDefault(r => r.Id is not null && r.Id.GetType() != idType).Id is not { } foreign)
        {
            return null;
        }

        return $"A row's key is a {foreign.GetType().Name}, but the {typeof(TChild).Name} children's ids are " +
               $"{idType.Name}s: return the child's own Id from the key.";
    }

    // A key named twice would update one child twice, or link to one row twice.
    private static void ThrowOnKeyNamedTwice<TSpec>(List<(TSpec Spec, object? Id)> rows, string parameter)
    {
        var named = new HashSet<object>();
        if (rows.FirstOrDefault(r => r.Id is not null && !named.Add(r.Id)).Id is { } twice)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Two rows name the same {typeof(TChild).Name}, '{twice}'."), parameter);
        }
    }
}
