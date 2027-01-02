namespace Rask.Data;

/// <summary>
///     The app's user that belongs to a tenant without being partitioned like a table of the tenant: it says
///     <see cref="IUser" /> and <see cref="IBelongsTo{TTenant}" />, and its rows are not stamped from the tenant in flight,
///     because an administrator's row belongs to no tenant.
/// </summary>
/// <remarks>
///     <para>
///         It is filtered all the same, on the write side and the read face alike: inside a tenant an account of another
///         tenant is not there — <c>User.FindOrDefault(id)</c> answers null, <c>User.Find(id)</c> and an edit form answer
///         <c>NotFound</c> — <c>Tenant.Across()</c> reads every account and <c>Tenant.None()</c> the accounts of no
///         tenant (<see cref="TenantColumn.BuildAccountFilter" />). The read guard watches the table like any table of the
///         tenant (<see cref="TenantTables.Watches" />).
///     </para>
///     <para>
///         Sign-in finds an account before it knows its tenant, so Rask.Auth opens <c>Tenant.Across()</c> around exactly the
///         reads that have to — named, each one, by its reason — and no generated code ever does.
///     </para>
/// </remarks>
internal static class AccountTenancy
{
    /// <summary>
    ///     Whether the account type <paramref name="entity" /> says which tenant it belongs to — <c>IBelongsTo&lt;Tenant&gt;</c>,
    ///     partitioned or not. One that does not is an account of no tenant: it never carries a tenant, whatever its
    ///     <c>TenantId</c> column holds, because nothing keeps its rows apart (RASK375).
    /// </summary>
    /// <param name="entity">An account type.</param>
    internal static bool Declares(Type entity) => ConventionRegistry.TenantOf(entity) is not null;

    /// <summary>Whether <paramref name="entity" /> is the app's user of a tenant: <see cref="IUser" />, a tenant named, not partitioned.</summary>
    /// <param name="entity">An entity type, or a read face's write type.</param>
    internal static bool Is(Type entity) =>
        typeof(IUser).IsAssignableFrom(entity)
        && !ConventionRegistry.IsPerTenant(entity)
        && ConventionRegistry.TenantOf(entity) is not null;
}
