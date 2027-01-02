using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>
///     A <see cref="BelongsToMany{TTarget}" /> that holds one at least: a mast's lamps. A save that leaves it empty is refused under it,
///     whatever emptied it, and an entry's list of its name is a required field by itself.
/// </summary>
/// <remarks>
///     <para>
///         Rows stored before the list was said to hold one at least stay as they are: one with none can still be read, archived,
///         restored and deleted, and any other save of it asks for one. <c>ExecuteUpdate</c> writes columns alone and asks nothing.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial class Lamp : Aggregate<LampId>;
///
/// public sealed partial class Mast : Aggregate<MastId>
/// {
///     public BelongsToOneOrMany<Lamp> Lamps { get; } = [];
///
///     public static Task<Mast> Create(CreateRequest r) => Create<Mast>(r);
/// }
///     ]]></code>
/// </example>
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as, beside BelongsTo and HasMany
[CollectionBuilder(typeof(AggregateLists), nameof(AggregateLists.BelongsToOneOrMany))]
public sealed class BelongsToOneOrMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget> : BelongsToMany<TTarget>, IOneOrMany
#pragma warning restore CA1710
    where TTarget : class, IEntity
{
    internal BelongsToOneOrMany()
    {
    }
}
