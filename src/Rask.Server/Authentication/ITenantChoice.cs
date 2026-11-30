using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Rask.Server.Authentication;

/// <summary>The tenant choice <c>MapRaskTenantChoice</c> mapped, whatever the app knows a tenant as.</summary>
internal interface ITenantChoice
{
    /// <summary>Whether <paramref name="user" /> may choose a tenant to act in: signed in, and allowed by the rules.</summary>
    bool MayChoose(ClaimsPrincipal user);

    /// <summary>Chooses the tenant <paramref name="value" /> names for the request's user; the status that answers it.</summary>
    Task<int> Choose(HttpContext context, string? value);

    /// <summary><paramref name="principal" /> with the tenant the request's <c>rask-tenant</c> cookie keeps, when it still may.</summary>
    ValueTask<ClaimsPrincipal> Transform(HttpContext context, ClaimsPrincipal principal);

    /// <summary>
    /// <paramref name="fresh" />, the principal a live session is about to act under, in the tenant its sign-in chose
    /// last — or, when nothing was chosen since, the one <paramref name="held" /> was in.
    /// </summary>
    ClaimsPrincipal? Follow(ClaimsPrincipal held, ClaimsPrincipal? fresh);
}
