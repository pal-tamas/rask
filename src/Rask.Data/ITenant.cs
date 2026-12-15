namespace Rask.Data;

/// <summary>
///     Says which of the app's aggregates is its tenant: the row <c>Tenant.Current</c> returns.
/// </summary>
/// <remarks>
///     <para>
///         Nothing to implement — the interface is the declaration, read by the build:
///         <code>
/// public sealed class Tenant : Aggregate&lt;int&gt;, ITenant { public new void Delete() =&gt; base.Delete(); … }
///         </code>
///         and from then on <c>Tenant.Current</c> is that tenant's read face (<c>TenantRead?</c>), with
///         <c>Tenant.Current?.Id</c> in the aggregate's own key type; <see langword="null" /> when the work belongs to
///         no tenant.
///     </para>
///     <para>
///         One aggregate per app says it, and its key is a <see cref="Guid" />, an <see cref="int" />, a
///         <see cref="long" />, a <see cref="string" /> holding a <see cref="Guid" />, or a typed id over a
///         <see cref="Guid" />, an <see cref="int" /> or a <see cref="long" /> (<c>Aggregate&lt;TenantId&gt;</c>) —
///         the one its <see cref="IBelongsTo{TTenant}" /> tables keep in <c>TenantId</c>, so a typed tenant's tables keep a
///         <c>TenantId?</c> (declared, or a shadow column <c>IBelongsTo&lt;Tenant&gt;</c> gives them). The build refuses anything else. A typed
///         tenant reads <c>Tenant.Current?.Id</c> as its id and opens with <c>Tenant.Use(tenantId)</c>.
///     </para>
///     <para>
///         The tenant scopes are on the same type: <c>Tenant.Use(id)</c> in its own key and <c>tenant.Use()</c> (generated),
///         <c>Tenant.Across()</c> and <c>Tenant.None()</c> (<see cref="TenantScopes" />), and <c>Tenant.Current</c>.
///     </para>
///     <para>
///         The row is read through a cache the framework fills as each request, live event and background job
///         starts, so reading it is not a query; a save of the tenant drops what the cache held. To change it, load
///         the aggregate — <c>var tenant = await Tenant.Find(Tenant.Current!.Id);</c> — and save that.
///     </para>
/// </remarks>
public interface ITenant;
