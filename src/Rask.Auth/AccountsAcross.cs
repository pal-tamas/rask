using Rask.Data;

namespace Rask.Auth;

/// <summary>
/// The one way Rask.Auth reads accounts across tenants: an explicit <c>Tenant.Across()</c>, named by its
/// <see cref="AccountReach" />. Everything else — and all generated code (<c>User.Find(id)</c>, an edit form) — reads the
/// accounts of the tenant in flight, as every table of the tenant is read.
/// </summary>
internal static class AccountsAcross
{
    /// <summary>Opens <c>Tenant.Across()</c> for a read of accounts that has to cross tenants for <paramref name="reach" />.</summary>
    /// <param name="reach">Why the read crosses tenants: named at the call, so every crossing is one search away.</param>
    /// <returns>The scope; disposing it restores the tenant in flight.</returns>
    internal static IDisposable For(AccountReach reach)
    {
        _ = reach;
        return TenantInFlight.Across();
    }
}
