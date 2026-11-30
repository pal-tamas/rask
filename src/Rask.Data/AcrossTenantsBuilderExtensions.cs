using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     Says that a unique index (or an alternate key) on a tenant's aggregate leaves the tenant out on purpose, and why:
///     <c>builder.HasIndex(u =&gt; u.Username).IsUnique("…").AcrossTenants("a sign-in name is unique across every partner")</c>.
/// </summary>
/// <remarks>
///     <para>
///         Rask adds nothing to an index, so a unique one whose columns leave out <c>TenantId</c> holds across every
///         tenant — one tenant's value refuses another's. RASK197 reports each one on an aggregate that belongs to a
///         tenant; this is the line that says the crossing is the rule, where a reviewer reads it.
///     </para>
///     <para>
///         It is a declaration and nothing else: the index, the model and the migration are exactly what they were. A
///         <c>NoOverlap</c> rule says the same with <see cref="NoOverlapBuilder{TEntity}.AcrossTenants" />.
///     </para>
/// </remarks>
public static class AcrossTenantsBuilderExtensions
{
    /// <summary>Says the index holds across every tenant on purpose, and why.</summary>
    /// <typeparam name="TEntity">The entity the index is on.</typeparam>
    /// <param name="index">The index.</param>
    /// <param name="reason">
    ///     Why the uniqueness spans every tenant, in a few words — required, so the crossing says what it is for.
    /// </param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason" /> is null, empty or white space.</exception>
    public static IndexBuilder<TEntity> AcrossTenants<TEntity>(this IndexBuilder<TEntity> index, string reason)
    {
        AcrossTenants((IndexBuilder)index, reason);
        return index;
    }

    /// <summary>Says the index holds across every tenant on purpose, and why.</summary>
    /// <param name="index">The index.</param>
    /// <param name="reason">Why the uniqueness spans every tenant, in a few words — required.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason" /> is null, empty or white space.</exception>
    public static IndexBuilder AcrossTenants(this IndexBuilder index, string reason)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return index;
    }

    /// <summary>Says the alternate key holds across every tenant on purpose, and why.</summary>
    /// <typeparam name="TEntity">The entity the key is on.</typeparam>
    /// <param name="key">The alternate key.</param>
    /// <param name="reason">Why the uniqueness spans every tenant, in a few words — required.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason" /> is null, empty or white space.</exception>
    public static KeyBuilder<TEntity> AcrossTenants<TEntity>(this KeyBuilder<TEntity> key, string reason)
    {
        AcrossTenants((KeyBuilder)key, reason);
        return key;
    }

    /// <summary>Says the alternate key holds across every tenant on purpose, and why.</summary>
    /// <param name="key">The alternate key.</param>
    /// <param name="reason">Why the uniqueness spans every tenant, in a few words — required.</param>
    /// <returns>The same builder.</returns>
    /// <exception cref="ArgumentException"><paramref name="reason" /> is null, empty or white space.</exception>
    public static KeyBuilder AcrossTenants(this KeyBuilder key, string reason)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        return key;
    }
}
