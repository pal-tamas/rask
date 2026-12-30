using System.ComponentModel;
using System.Globalization;

namespace Rask.Data;

/// <summary>
///     A reference to another aggregate: the row keeps its id, and nothing of the other is loaded or saved with this one. It is
///     required, or optional with a <c>?</c>.
/// </summary>
/// <remarks>
///     <para>
///         Set it from the other's id or from the other itself. <c>order.Customer.Id</c> is the id, with no query. A form binds it as
///         the id, to a select over <c>Customer.Choices(c => c.Name)</c>.
///     </para>
///     <para><b>Which word</b></para>
///     <list type="table">
///         <listheader><term>Declare</term><description>The other row is</description></listheader>
///         <item><term><c>BelongsTo&lt;Customer> Customer { get; private set; }</c></term><description>another aggregate, or a part of one; this row holds its id</description></item>
///         <item><term><c>BelongsToMany&lt;Tag> Tags { get; } = [];</c></term><description><see cref="BelongsToMany{TTarget}">any number of them</see>, in a table with no class</description></item>
///         <item><term><c>BelongsToOneOrMany&lt;Tag> Tags { get; } = [];</c></term><description>the same, one at least</description></item>
///         <item><term><c>HasMany&lt;OrderLine> Lines { get; } = [];</c></term><description>a <see cref="HasMany{TChild}">part of this one</see>, any number of them</description></item>
///         <item><term><c>HasOneOrMany&lt;OrderLine> Lines { get; } = [];</c></term><description>the same, one at least</description></item>
///         <item><term><c>HasOne&lt;Invoice> Invoice { get; }</c></term><description>the one row that refers to this one, by a reference or a list that is unique; for reading only</description></item>
///         <item><term><c>BelongsToThrough&lt;Shelf, Placement> Shelf { get; }</c></term><description>reached through a row that names both and says more; for reading only</description></item>
///     </list>
///     <para><b>When the other is deleted</b></para>
///     <para>
///         The delete is refused while a row still names it, with a sentence made of the two names. Say another with
///         <c>b.Reference(o => o.Customer).OnDelete(DeleteBehavior.NoAction, "…")</c>, or let an optional one go with
///         <c>.ClearsOnDelete()</c>. A delete never takes rows of another aggregate with it: delete those first, each by its own
///         <c>Delete</c>.
///     </para>
///     <para>
///         Tables you have already, where the key of a part says <c>NO ACTION</c> too, say it once for the context, in
///         <c>ConfigureConventions</c>: <c>c.DeleteBehavior(children: DeleteBehavior.ClientCascade, others: DeleteBehavior.Restrict)</c>.
///         A part still goes with its aggregate.
///     </para>
///     <para>
///         A reference to a row that is not there is refused under its field, "No such customer.", in the app's language and with the name its
///         <c>[Display]</c> gives it. Do not look first.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Looking for the customer's name on the order. The aggregate knows the id alone; read the name through a query, as above.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial record PersonName(string Value) : Text(Value, MaxLength: 100);
///
/// public sealed partial class Customer : Aggregate<CustomerId>
/// {
///     public PersonName Name { get; private set; }
///
///     public static Task<Customer> Create(PersonName name) => Create<Customer>(() => new Customer { Name = name });
///
///     public new void Delete() => base.Delete();
/// }
///
/// public sealed partial class Courier : Aggregate<CourierId>
/// {
///     public PersonName Name { get; private set; }
///
///     public static Task<Courier> Create(CreateRequest r) => Create<Courier>(r);
///
///     public new void Delete() => base.Delete();
/// }
///
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public BelongsTo<Customer> Customer { get; private set; }
///     public BelongsTo<Courier>? Courier { get; private set; }
///
///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
///
///     public void HandTo(CourierId courier) => Courier = courier;
///
///     public static void Configure(EntityTypeBuilder<Order> b) => b.Reference(o => o.Courier).ClearsOnDelete();
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var ada = await Customer.Create(PersonName.Create("Ada"));
///
/// var hers = await Order.Where(o => o.Customer == ada.Id);
/// var waiting = await Order.Where(o => o.Courier == null).Select(o => o.Customer.Name);
///     ]]></code>
/// </example>
/// <page address="references" title="References" group="Data" order="8" steps="none" search="Foreign keys between DDD aggregates in EF Core" description="A reference to another aggregate: the row keeps its id, and nothing of the other is loaded or saved with it. What a delete does, and which word to use." />
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
public readonly struct BelongsTo<TTarget> : IEquatable<BelongsTo<TTarget>>, IHeldReference
    where TTarget : class, IEntity
{
    internal BelongsTo(object key) => Key = key;

    /// <summary>The referenced row's id, boxed: what the generated <c>Id</c> unwraps. Read <c>Id</c> instead.</summary>
    /// <remarks>Null only on a required reference that was never set: <c>default</c>.</remarks>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Key { get; }

    /// <summary>Two references to the same row: the same type and the same id.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(BelongsTo<TTarget> left, BelongsTo<TTarget> right) => left.Equals(right);

    /// <summary>References to different rows: see <see cref="op_Equality" />.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(BelongsTo<TTarget> left, BelongsTo<TTarget> right) => !left.Equals(right);

    /// <summary>The reference to <paramref name="target" />: its id, and nothing else of it.</summary>
    /// <param name="target">The row referred to. It needs its id already, which a new one has from its factory.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target" /> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="target" /> has no id yet: an integer key before its insert.</exception>
#pragma warning disable CA2225 // the id's own conversion is generated into the typed id; Of(id) names it for a key of a plain type
    public static implicit operator BelongsTo<TTarget>(TTarget target)
#pragma warning restore CA2225
    {
        ArgumentNullException.ThrowIfNull(target);
        return new BelongsTo<TTarget>(KeyOf(target));
    }

    /// <summary>The reference to <paramref name="target" />, or none for none.</summary>
    /// <param name="target">The row referred to, or null.</param>
    /// <exception cref="InvalidOperationException"><paramref name="target" /> has no id yet: an integer key before its insert.</exception>
#pragma warning disable CA2225 // see above
    public static implicit operator BelongsTo<TTarget>?(TTarget? target)
#pragma warning restore CA2225
    {
        // An if, not ?:, whose null C# would convert through the operator above.
        if (target is null)
        {
            return null;
        }

        return new BelongsTo<TTarget>(KeyOf(target));
    }

    /// <summary>Whether <paramref name="other" /> names the same row.</summary>
    /// <param name="other">The other reference.</param>
    public bool Equals(BelongsTo<TTarget> other) => Equals(Key, other.Key);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is BelongsTo<TTarget> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Key?.GetHashCode() ?? 0;

    /// <summary>The id, as the id prints itself: <c>42</c>, <c>3e18ad13-…</c>.</summary>
    public override string ToString() => Convert.ToString(Key, CultureInfo.InvariantCulture) ?? string.Empty;

    private static object KeyOf(TTarget target) =>
        (target as IKeyedEntity)?.Key
        ?? throw new InvalidOperationException(
            $"This {typeof(TTarget).Name} has no id yet, so nothing can refer to it: an integer key is the database's, given on its insert. Save it first, or refer to it by its id.");
}
