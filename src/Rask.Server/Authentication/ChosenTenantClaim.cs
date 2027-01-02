using System.Security.Claims;
using Rask.Data;

namespace Rask.Server.Authentication;

/// <summary>
/// The <c>rask:tenant</c> claim a tenant choice puts on the app's own principal, told apart from one the app's sign-in
/// wrote by its issuer.
/// </summary>
internal static class ChosenTenantClaim
{
    /// <summary>The issuer of a claim a choice added.</summary>
    internal const string Issuer = "Rask.TenantChoice";

    /// <summary>The tenant a choice put on <paramref name="principal" />, or <see langword="null" /> for none.</summary>
    internal static string? Of(ClaimsPrincipal principal) => principal.FindFirst(IsChosen)?.Value;

    /// <summary>
    /// <paramref name="principal" /> acting in <paramref name="tenant" /> (a claim value): a copy, every other
    /// <c>rask:tenant</c> claim removed from it. <see langword="null" /> removes only the one a choice added, so a tenant
    /// the app's sign-in names stays.
    /// </summary>
    internal static ClaimsPrincipal With(ClaimsPrincipal principal, string? tenant)
    {
        var identities = principal.Identities.Select(static identity => identity.Clone()).ToList();
        Predicate<Claim> replaced = tenant is null ? IsChosen : IsTenant;
        foreach (var identity in identities)
        {
            foreach (var claim in identity.Claims.Where(claim => replaced(claim)).ToList())
            {
                identity.RemoveClaim(claim);
            }
        }

        if (tenant is not null && identities.Find(static identity => identity.IsAuthenticated) is { } signedIn)
        {
            signedIn.AddClaim(new Claim(TenantInFlight.ClaimType, tenant, ClaimValueTypes.String, Issuer));
        }

        return new ClaimsPrincipal(identities);
    }

    private static bool IsTenant(Claim claim) => string.Equals(claim.Type, TenantInFlight.ClaimType, StringComparison.Ordinal);

    private static bool IsChosen(Claim claim) =>
        IsTenant(claim) && string.Equals(claim.Issuer, Issuer, StringComparison.Ordinal);
}
