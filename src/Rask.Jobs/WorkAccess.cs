using System.Security.Claims;
using Rask.Core.Authorization;
using Rask.Data;

namespace Rask.Jobs;

/// <summary>
///     Which work a reader of the bell may see (#1368), decided in their own scope: their own, in their tenant, and their
///     tenant's shared work (<c>.ByTenant()</c>) of every job kind whose handler's <c>[Authorize]</c> admits them — through
///     Rask.Core's one evaluation of an <c>[Authorize]</c> rule (<c>AccessRule</c>), the same an aggregate's write asks.
/// </summary>
/// <remarks>
///     Fails closed: a kind whose policy cannot be decided here — no authorization services, or a policy that throws — is
///     refused, and a reader with no principal (an id alone, as <c>Current.UseUser</c> gives) passes no <c>[Authorize]</c>.
/// </remarks>
internal static class WorkAccess
{
    /// <summary>Who reads in <paramref name="scope" />, or null for nobody signed in.</summary>
    public static async Task<WorkViewer?> Viewer(IServiceProvider scope, CancellationToken cancellationToken)
    {
        if (CurrentUser.UserIdIn(scope) is not { } user)
        {
            return null;
        }

        return new WorkViewer(user, TenantInFlight.KeyIn(scope), await Refused(scope, user, cancellationToken).ConfigureAwait(false));
    }

    // Every registered job kind that declares [Authorize] and does not admit the reader. Their rights are their principal's —
    // only when it IS them: under Current.UseUser(other) the signed-in principal's rights are not that other user's.
    private static async Task<HashSet<string>> Refused(IServiceProvider scope, Guid user, CancellationToken cancellationToken)
    {
        var refused = new HashSet<string>(StringComparer.Ordinal);
        var principal = Db.PrincipalIn(scope) is { } signedIn && PrincipalClaims.In(scope)?.UserId == user ? signedIn : null;
        foreach (var (kind, type) in JobSerializerRegistry.Registered)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (JobRegistry.FindAuthorization(type) is not { } declared)
            {
                continue;
            }

            if (!await Admits(principal, declared, scope).ConfigureAwait(false))
            {
                refused.Add(kind);
            }
        }

        return refused;
    }

    // No principal admits nobody: AccessRule refuses every rule it is asked without one.
    private static ValueTask<bool> Admits(ClaimsPrincipal? principal, RequestAuthorization declared, IServiceProvider scope) =>
        AccessRule.Allows(principal, declared.Rule(), resource: null, scope);
}
