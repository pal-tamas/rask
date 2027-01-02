using System.Security.Claims;
using Rask.Core.Routing;

namespace Rask.Data;

/// <summary>
///     Whether a reader has a tenant now, for the page guard <c>services.RequireTenant(…)</c> turns on: an explicit
///     <c>Tenant.Use</c>, else the app's resolver, else the reader's own tenant claim — the order the tenant in flight is
///     read in (<see cref="TenantInFlight.Key" />), asked of the reader the guard is asking about. The administration
///     tenant <c>RequireTenant</c> names counts as none.
/// </summary>
internal sealed class TenantPresence : ITenantPresence
{
    /// <inheritdoc />
    public bool IsIn(IServiceProvider services, ClaimsPrincipal user, object? administration) =>
        InFlight(services, user) is { } tenant && tenant != Guid.Empty && tenant != TenantColumn.Carried(administration);

    private static Guid? InFlight(IServiceProvider services, ClaimsPrincipal user)
    {
        if (TenantInFlight.Explicit is { } used)
        {
            return used;
        }

        if (ResolvedTenant.For(services) is { } resolved)
        {
            return resolved.Tenant;
        }

        return CurrentUser.FromClaim(user.FindFirst(TenantInFlight.ClaimType)?.Value, CurrentRows.NumberedTenant);
    }
}
