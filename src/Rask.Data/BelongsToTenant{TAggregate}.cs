using System.ComponentModel;
using System.Globalization;

namespace Rask.Data;

/// <summary>
///     A reference each tenant holds for itself on a row every tenant shares: one product, and each tenant's own category
///     of it. It holds the current tenant's id and nothing else.
/// </summary>
/// <remarks>
///     <code>
/// public sealed class Product : Aggregate&lt;ProductId&gt;, ISharedBy&lt;Tenant&gt;
/// {
///     public ProductName Name { get; private set; }                            // shared by all tenants
///     public BelongsToTenant&lt;ProductCategory&gt;? Category { get; private set; }  // each tenant's own
///
///     public void Classify(ProductCategoryId category) =&gt; Category = category;
/// }
///
/// await Product.Update(id, p =&gt; p.Classify(categoryId));       // writes the current tenant's value only
/// var mine = await Product.Where(p =&gt; p.CategoryId == categoryId);   // the read face: the current tenant's value
///     </code>
///     <para>
///         It goes only on an <see cref="ISharedBy{TTenant}" /> aggregate (RASK224), and is kept on that aggregate's sharing
///         row — <c>ProductSharing (TenantId, ProductId, CategoryId)</c> — never on the shared row itself. A load reads the
///         tenant in flight's value, a tenant that does not use the row reads <see langword="null" />, and a save writes the
///         value for the tenant in flight, recording that the tenant uses the row. A save outside a tenant is refused.
///     </para>
///     <para>
///         The aggregate it names must be one the tenant reads: its own (<see cref="IBelongsTo{TTenant}" />), or a shared one,
///         which it comes to use by naming it.
///     </para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate referred to.</typeparam>
public readonly struct BelongsToTenant<TAggregate> : IEquatable<BelongsToTenant<TAggregate>>
    where TAggregate : class, IAggregate
{
    internal BelongsToTenant(object key) => Key = key;

    /// <summary>The referenced aggregate's id, boxed: what the generated <c>Id</c> unwraps. Read <c>Id</c> instead.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Key { get; }

    /// <summary>Two references to the same row: the same aggregate type and the same id.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator ==(BelongsToTenant<TAggregate> left, BelongsToTenant<TAggregate> right) => left.Equals(right);

    /// <summary>References to different rows: see <see cref="op_Equality" />.</summary>
    /// <param name="left">One reference.</param>
    /// <param name="right">The other.</param>
    public static bool operator !=(BelongsToTenant<TAggregate> left, BelongsToTenant<TAggregate> right) => !left.Equals(right);

    /// <summary>The reference to <paramref name="aggregate" />: its id, and nothing else of it.</summary>
    /// <param name="aggregate">The aggregate referred to. It needs its id already.</param>
    /// <exception cref="ArgumentNullException"><paramref name="aggregate" /> is null.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="aggregate" /> has no id yet.</exception>
#pragma warning disable CA2225 // the id's own conversion is generated into the typed id; Of(id) names it for a key of a plain type
    public static implicit operator BelongsToTenant<TAggregate>(TAggregate aggregate)
#pragma warning restore CA2225
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        return new BelongsToTenant<TAggregate>(KeyOf(aggregate));
    }

    /// <summary>The reference to <paramref name="aggregate" />, or none for none.</summary>
    /// <param name="aggregate">The aggregate referred to, or null.</param>
    /// <exception cref="InvalidOperationException"><paramref name="aggregate" /> has no id yet.</exception>
#pragma warning disable CA2225 // see above
    public static implicit operator BelongsToTenant<TAggregate>?(TAggregate? aggregate)
#pragma warning restore CA2225
    {
        // An if, not ?:, whose null C# would convert through the operator above.
        if (aggregate is null)
        {
            return null;
        }

        return new BelongsToTenant<TAggregate>(KeyOf(aggregate));
    }

    /// <summary>Whether <paramref name="other" /> names the same row.</summary>
    /// <param name="other">The other reference.</param>
    public bool Equals(BelongsToTenant<TAggregate> other) => Equals(Key, other.Key);

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is BelongsToTenant<TAggregate> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => Key?.GetHashCode() ?? 0;

    /// <summary>The id, as the id prints itself.</summary>
    public override string ToString() => Convert.ToString(Key, CultureInfo.InvariantCulture) ?? string.Empty;

    private static object KeyOf(TAggregate aggregate) =>
        (aggregate as IKeyedEntity)?.Key
        ?? throw new InvalidOperationException(
            $"This {typeof(TAggregate).Name} has no id yet, so nothing can refer to it: an integer key is the database's, given on its insert. Save it first, or refer to it by its id.");
}
