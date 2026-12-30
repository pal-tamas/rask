using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>
///     The parts an aggregate holds: an order's lines. They are loaded, saved and deleted with it, everyone reads them, and only the
///     aggregate changes them.
/// </summary>
/// <remarks>
///     <para>
///         A part is an <see cref="Entity{TId}" />. Declare the list <c>{ get; } = [];</c> and that is the whole mapping: the build makes
///         its table, its key to the aggregate and <c>OrderLineRow</c>, what a form posts for one line.
///     </para>
///     <para><b>One at least</b></para>
///     <para>
///         <c>HasOneOrMany&lt;OrderLine></c> is the same list where none is refused: "This field is required." under it, whatever emptied it,
///         and a form marks it and says so at its first submit.
///     </para>
///     <para><b>Writing the whole list</b></para>
///     <para>
///         The aggregate's <c>Update</c> takes the parts as rows, as a form shows them. A row with the <c>Id</c> of a part changes that
///         part, a row without one adds a part, and a part that is in no row is deleted. Leave the rows out and the parts stay.
///     </para>
///     <para><b>Rules</b></para>
///     <para>
///         A rule of one part is written on the part, in its value objects and its own <c>Saving()</c> and <c>Deleting()</c>; what it
///         refuses is told at that row of the form. A rule over all of them is the aggregate's: a part has no write of its own, so
///         nothing can go round it.
///     </para>
///     <para><b>Reading and order</b></para>
///     <para>
///         A list of orders comes without their lines until you say <c>Include(o => o.Lines)</c>. A part can also be read on its own,
///         as <c>OrderLine</c> is above. The database promises no order: where the place of a part matters, say
///         <c>b.InOrder(o => o.Lines)</c> in the aggregate's <c>Configure</c>.
///     </para>
///     <para>
///         Two rows that name one part are refused. A row whose <c>Id</c> is no part of this aggregate adds a new one: it never reaches a part of
///         another.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Posting only the rows the reader changed. The rows are the whole list, so the others are deleted. Show every part in the
///         form, or write a step for one of them, as <c>AddLine</c> is.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial record ItemName(string Value) : Text(Value, MaxLength: 100);
/// public sealed partial record Pieces(int Value) : Integer(Value, Min: 1, Max: 1000);
///
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public ItemName Reference { get; private set; }
///     public HasMany<OrderLine> Lines { get; } = [];
///
///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
///
///     public void Update(UpdateRequest r) => base.Update(r);
///
///     public void AddLine(ItemName product, Pieces quantity)
///     {
///         Conflict.When(Lines.Count >= 50, "An order has at most 50 lines.");
///         Lines.Add(OrderLine.Of(product, quantity));
///     }
///
///     public static void Configure(EntityTypeBuilder<Order> b) => b.InOrder(o => o.Lines);
/// }
///
/// public sealed partial class OrderLine : Entity<OrderLineId>
/// {
///     public ItemName Product { get; private set; }
///     public Pieces Quantity { get; private set; }
///
///     internal static OrderLine Of(ItemName product, Pieces quantity) => new() { Product = product, Quantity = quantity };
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var orders = await Order.Where(o => o.Lines.Any()).Include(o => o.Lines);
/// await Order.AddLine(orders[0].Id, ItemName.Create("Rope"), Pieces.Create(2));
///
/// var large = await OrderLine.Where(l => l.Quantity.Value > 100).Select(l => l.Order.Reference);
///     ]]></code>
/// </example>
/// <page address="children" title="Parts of an aggregate" group="Data" order="7" steps="none" members="HasMany" search="One-to-many child rows in EF Core, saved as a whole" />
/// <typeparam name="TChild">The part: an <see cref="Entity{TId}" /> that is not an aggregate.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as (HasMany<Pistol> Pistols), decided in the relationships plan; "ChildCollection" says the mechanism
[CollectionBuilder(typeof(AggregateLists), nameof(AggregateLists.HasMany))]
public class HasMany<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild>
#pragma warning restore CA1710
    : IReadOnlyList<TChild>, ICollection<TChild>
    where TChild : class, IEntity
{
    private readonly List<TChild> _held = [];

    internal HasMany()
    {
    }

    // Where each child EF Core loaded was stored, while it loads them in: what Add orders them by (InOrder only).
    private Dictionary<TChild, int>? _loaded;

    /// <summary>How many children there are.</summary>
    public int Count => _held.Count;

    bool ICollection<TChild>.IsReadOnly => false;

    /// <summary>The child at <paramref name="index" />.</summary>
    /// <param name="index">The position.</param>
    public TChild this[int index] => _held[index];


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

        _held.Add(item);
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
    public bool Remove(TChild item) => _held.Remove(item);

    /// <summary>Lets go of every child <paramref name="match" /> picks: from the aggregate, and only there (RASK180).</summary>
    /// <param name="match">Which children go.</param>
    /// <returns>How many went.</returns>
    public int RemoveAll(Func<TChild, bool> match)
    {
        ArgumentNullException.ThrowIfNull(match);
        return _held.RemoveAll(child => match(child));
    }

    /// <summary>Lets go of every child: from the aggregate, and only there (RASK180).</summary>
    public void Clear()
    {
        _held.Clear();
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
    public IEnumerator<TChild> GetEnumerator() => _held.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    bool ICollection<TChild>.Contains(TChild item) => _held.Contains(item);

    void ICollection<TChild>.CopyTo(TChild[] array, int arrayIndex) => _held.CopyTo(array, arrayIndex);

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
        foreach (var child in _held)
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
        foreach (var child in _held)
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
