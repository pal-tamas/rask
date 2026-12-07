namespace Rask.Data;

/// <summary>
///     The tenant scopes, on the app's own tenant — the aggregate that says <see cref="ITenant" />:
///     <c>Tenant.Across()</c>, <c>Tenant.None()</c>, <c>Tenant.IsAcrossTenants</c> and <c>Tenant.ClaimType</c>.
/// </summary>
/// <remarks>
///     <c>Tenant.Use(id)</c>, which takes the tenant's own key, <c>tenant.Use()</c> and <c>Tenant.Current</c> are generated
///     onto the same aggregate by the build, as they name its key and its read face.
/// </remarks>
public static class TenantScopes
{
    // An extension block's type parameter is not a generic type's: the members are called on the app's tenant type
    // (Tenant.Across()), with TTenant inferred from it, which is the one call shape CA1000 asks for.
#pragma warning disable CA1000
    extension<TTenant>(TTenant)
        where TTenant : ITenant
    {
        /// <summary>The claim the signed-in principal carries its tenant on: <c>rask:tenant</c>.</summary>
        public static string ClaimType => TenantInFlight.ClaimType;

        /// <summary>Whether the work in flight deliberately spans tenants — see <c>Across()</c>.</summary>
        public static bool IsAcrossTenants => TenantInFlight.IsAcrossTenants;

        /// <summary>
        ///     Lets the work in flight see every tenant, until the returned scope is disposed.
        /// </summary>
        /// <returns>A scope that restores the previous tenant.</returns>
        /// <remarks>
        ///     The one deliberate way across a tenant boundary. <c>IgnoreQueryFilters()</c> is NOT: it means
        ///     "include soft-deleted rows" and leaves the tenant filter exactly where it is. A block rather than a
        ///     per-query call, so crossing a boundary is one greppable thing a reviewer can find; one query across is
        ///     <c>X.Across(reason)</c>.
        /// </remarks>
        public static IDisposable Across() => TenantInFlight.Across();

        /// <summary>Clears the tenant for the duration of the returned scope.</summary>
        /// <returns>A scope that restores the previous tenant.</returns>
        /// <remarks>
        ///     <para>
        ///         For work that belongs to no tenant: an administrator's row, a test, or the sign-in that has to find a user
        ///         before it can know their tenant. It clears the signed-in user's tenant and the resolver's as well as an
        ///         explicit one: inside it there is no tenant, so <c>Tenant.Current</c> is null and a tenant-scoped read throws.
        ///     </para>
        ///     <para>
        ///         A tenant-scoped row inserted inside it with no <c>TenantId</c> of its own keeps none —
        ///         <c>using (Tenant.None()) await User.Create(name, password);</c> is an administrator. Every tenant's read
        ///         leaves such a row out and <c>Tenant.Across()</c> reads it. A table whose <c>TenantId</c> is required
        ///         (<c>IsRequired()</c>, <c>[Required]</c>) refuses the insert (RASK267 where the build can see it).
        ///     </para>
        /// </remarks>
        public static IDisposable None() => TenantInFlight.None();
    }
#pragma warning restore CA1000
}
