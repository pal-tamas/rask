namespace Rask.Data;

/// <summary>
///     The app's tenant: the aggregate every table's <c>public BelongsTo&lt;Tenant&gt; Tenant { get; }</c> names, and the
///     row <c>Tenant.Current</c> returns — <c>public sealed class Tenant : TenantAggregate&lt;TenantId&gt;</c>.
/// </summary>
/// <remarks>
///     <para>
///         One aggregate per app derives from it, keyed by a <see cref="Guid" />, an <see cref="int" />, a
///         <see cref="long" />, a <see cref="string" /> holding a <see cref="Guid" />, or a typed id over a
///         <see cref="Guid" />, an <see cref="int" /> or a <see cref="long" />. Its tables keep the tenant in that key:
///         a <see cref="string" /> tenant's tables keep the <see cref="Guid" />'s lower-case text.
///     </para>
///     <para>It replaces the retired <c>ITenant</c> marker (RASK351 moves a class onto it).</para>
/// </remarks>
/// <typeparam name="TKey">The tenant's key.</typeparam>
public abstract class TenantAggregate<TKey> : Aggregate<TKey>, ITenant;
