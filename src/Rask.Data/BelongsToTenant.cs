using System.ComponentModel;

namespace Rask.Data;

/// <summary>Makes a <see cref="BelongsToTenant{TAggregate}" /> of an id whose type is not the aggregate's own.</summary>
/// <remarks>
///     A typed id converts by itself — <c>Category = categoryId</c> — and so does the aggregate. An aggregate keyed by a plain
///     <see cref="Guid" />, <see cref="int" /> or <see cref="string" /> has its reference made here:
///     <c>Category = BelongsToTenant.Of&lt;Category, Guid&gt;(id)</c>.
/// </remarks>
public static class BelongsToTenant
{
    /// <summary>The reference to the <typeparamref name="TAggregate" /> <paramref name="id" /> names.</summary>
    /// <typeparam name="TAggregate">The aggregate referred to.</typeparam>
    /// <typeparam name="TId">Its key type.</typeparam>
    /// <param name="id">The stored id.</param>
    /// <returns>The reference.</returns>
    public static BelongsToTenant<TAggregate> Of<TAggregate, TId>(TId id)
        where TAggregate : Aggregate<TId>
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        return new BelongsToTenant<TAggregate>(id);
    }

    /// <summary>The reference a stored key makes, or none for none. Called by generated code.</summary>
    /// <typeparam name="TAggregate">The aggregate referred to.</typeparam>
    /// <param name="key">The key, boxed, or null.</param>
    /// <returns>The reference, or null.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static BelongsToTenant<TAggregate>? FromKey<TAggregate>(object? key)
        where TAggregate : class, IAggregate
    {
        if (key is null)
        {
            return null;
        }

        return new BelongsToTenant<TAggregate>(key);
    }
}
