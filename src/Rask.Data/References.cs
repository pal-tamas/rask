using System.ComponentModel;

namespace Rask.Data;

/// <summary>Makes a <see cref="References{TTarget}" /> of an id whose type is not the target's own.</summary>
/// <remarks>
///     A typed id converts by itself — <c>Vehicle = vehicleId</c> — and so does the aggregate: <c>Vehicle = vehicle</c>.
///     An aggregate (or child) keyed by a plain <see cref="Guid" />, <see cref="int" /> or <see cref="string" /> has no type to carry
///     that conversion, so its reference is made here: <c>Quarry = References.Of&lt;Quarry, Guid&gt;(quarryId)</c>.
/// </remarks>
public static class References
{
    /// <summary>The reference to the <typeparamref name="TTarget" /> <paramref name="id" /> names.</summary>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, referred to.</typeparam>
    /// <typeparam name="TId">Its key type.</typeparam>
    /// <param name="id">The stored id.</param>
    /// <returns>The reference.</returns>
    public static References<TTarget> Of<TTarget, TId>(TId id)
        where TTarget : Entity<TId>
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(id);
        return new References<TTarget>(id);
    }

    /// <summary>The reference a stored key makes, or none for none. Called by generated code.</summary>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, referred to.</typeparam>
    /// <param name="key">The key, boxed, or null.</param>
    /// <returns>The reference, or null.</returns>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static References<TTarget>? FromKey<TTarget>(object? key)
        where TTarget : class, IEntity
    {
        if (key is null)
        {
            return null;
        }

        return new References<TTarget>(key);
    }
}
