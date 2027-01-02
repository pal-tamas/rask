using System.Security.Claims;

namespace Rask.Data;

/// <summary>
///     Who may choose a tenant to act in, as the host that maps a tenant choice keeps it: the seam behind
///     <c>Current.MayChooseTenant</c>. Registered by the host; without it nobody may.
/// </summary>
internal interface ITenantChoiceRules
{
    /// <summary>Whether <paramref name="principal" /> may choose a tenant to act in now.</summary>
    bool MayChoose(ClaimsPrincipal principal);
}
