using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server.Authentication;

/// <summary>
/// Puts the tenant a <c>rask-tenant</c> cookie keeps on the app's own principal, as a <c>rask:tenant</c> claim, on every
/// request — the half of <c>TenantChoiceOptions.Cookie</c> that reads the choice back.
/// </summary>
/// <remarks>
/// ASP.NET asks one <see cref="IClaimsTransformation" />, the one registered last. This one is registered by
/// <c>AddRask</c> and runs every other one registered (before it, or after) first, so an app's own keeps working beside it.
/// An app's registered after <c>AddRask</c> replaces this one; <c>MapRaskTenantChoice</c> then refuses to start with a
/// cookie it could not read.
/// </remarks>
internal sealed class TenantChoiceClaims(IServiceProvider services, TenantChoices choices, IHttpContextAccessor http)
    : IClaimsTransformation
{
    /// <inheritdoc />
    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        foreach (var other in services.GetServices<IClaimsTransformation>().Where(static other => other is not TenantChoiceClaims))
        {
            principal = await other.TransformAsync(principal).ConfigureAwait(false);
        }

        return choices.Mapped is { } choice && http.HttpContext is { } context
            ? await choice.Transform(context, principal).ConfigureAwait(false)
            : principal;
    }
}
