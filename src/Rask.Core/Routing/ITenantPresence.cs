using System.Security.Claims;

namespace Rask.Core.Routing;

/// <summary>
///     Whether a tenant is in flight for a reader — what the tenant guard asks. Rask.Data answers it, since the tenant is
///     its: an explicit <c>Tenant.Use</c>, the app's resolver, or the reader's tenant claim.
/// </summary>
internal interface ITenantPresence
{
    /// <summary>
    ///     Whether <paramref name="user" />, working through <paramref name="services" />, has a tenant now — one that is
    ///     not <paramref name="administration" />, the built-in tenant an administrator works in before choosing one.
    /// </summary>
    /// <param name="services">The request's or the session's services.</param>
    /// <param name="user">The reader.</param>
    /// <param name="administration">The administration tenant's key as the app keeps it, or null for none.</param>
    bool IsIn(IServiceProvider services, ClaimsPrincipal user, object? administration);
}
