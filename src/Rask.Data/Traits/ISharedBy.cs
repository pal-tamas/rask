namespace Rask.Data;

/// <summary>
///     The aggregate's rows are shared by the tenants: one row for all of them, which each tenant reads once it uses it —
///     <c>Product : Aggregate&lt;ProductId&gt;, ISharedBy&lt;Tenant&gt;</c>, the counterpart of
///     <see cref="IBelongsTo{TTenant}" />.
/// </summary>
/// <remarks>
///     <para>
///         The table keeps no tenant. Rask keeps a table beside it — <c>ProductSharing (TenantId, ProductId)</c> — with a
///         row for each tenant that uses each product, written by the save that first makes a row of the tenant's name
///         it (a <see cref="BelongsTo{TAggregate}" />), in the same transaction. Read in a tenant, the aggregate is the
///         rows that tenant uses; inside <see cref="Tenant.Across" />, or with no tenant at all, every row.
///     </para>
///     <para>
///         A reference to a shared row crosses no tenant boundary, so a tenant may name any of them: that is how it comes
///         to use one. Deleting a shared row deletes its uses with it; a tenant's row that still names it refuses the delete.
///     </para>
///     <para>
///         A shared row changes every tenant's, so its writes ask the role <c>admin</c> — as an
///         <c>[Authorize(Roles = "admin")]</c> on the aggregate would — unless the aggregate's own <c>[Authorize]</c> says
///         otherwise; so do <c>ShareWith</c> and <c>StopSharingWith</c>. An interface cannot carry <c>[Authorize]</c>, so
///         this default is Rask's own, read by the generator that writes the entries.
///     </para>
/// </remarks>
/// <typeparam name="TTenant">The app's tenant aggregate.</typeparam>
#pragma warning disable CA1040 // a marker: the interface IS the declaration, read by the generator
#pragma warning disable S2326 // the type argument IS the declaration, read by the generator
public interface ISharedBy<TTenant>
    where TTenant : class, IAggregate;
#pragma warning restore S2326
#pragma warning restore CA1040
