using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>
///     The parts of an aggregate that has one at least: an order's lines, where an order of none is no order. A
///     <see cref="HasMany{TChild}" /> in everything else.
/// </summary>
/// <remarks>
///     <para>
///         A save that would leave it empty is refused under it, "This field is required.", whatever emptied it: a <c>Create</c> given
///         no rows, a step that removed the last one. An entry's list of its name is a required field by itself: the form's label marks
///         it, and its first submit says it with the other fields.
///     </para>
///     <para>
///         Rows stored before the list was said to hold one at least stay as they are: one with none can still be read, archived,
///         restored and deleted, and any other save of it asks for one. <c>ExecuteUpdate</c> writes columns alone and asks nothing.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Order : Aggregate<OrderId>
/// {
///     public HasOneOrMany<OrderLine> Lines { get; } = [];
///
///     public static Task<Order> Create(CreateRequest r) => Create<Order>(r);
///
///     public void Update(UpdateRequest r) => base.Update(r);
/// }
///
/// public sealed partial class OrderLine : Entity<OrderLineId>
/// {
///     public int Quantity { get; private set; }
/// }
///     ]]></code>
/// </example>
/// <typeparam name="TChild">The part: an <see cref="Entity{TId}" /> that is not an aggregate.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as, beside HasMany
[CollectionBuilder(typeof(AggregateLists), nameof(AggregateLists.HasOneOrMany))]
public sealed class HasOneOrMany<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild> : HasMany<TChild>, IOneOrMany
#pragma warning restore CA1710
    where TChild : class, IEntity
{
    internal HasOneOrMany()
    {
    }
}
