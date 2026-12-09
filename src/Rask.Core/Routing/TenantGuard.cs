using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Authorization;
using Rask.Core.Live;

namespace Rask.Core.Routing;

/// <summary>
///     The page guard <c>services.RequireTenant(chooseAt: …)</c> turns on: a signed-in reader with no tenant in flight —
///     or only the administration tenant it names — is
///     sent to the chooser from any page that does not say <see cref="WithoutTenantAttribute" />, and the links to such a
///     page are not drawn.
/// </summary>
/// <remarks>
///     Asked where <c>[Authorize]</c> is (<see cref="RouteAuthorizationGuard" />), once a page admits its reader: on the
///     first request, a <c>302</c>; on a navigation in an open session, a move that replaces the address. A reader not
///     signed in is not asked — the page's own <c>[Authorize]</c> decides for them — and the chooser itself never sends
///     anybody on.
/// </remarks>
internal static class TenantGuard
{
    private static readonly ConcurrentDictionary<Type, bool> Exempt = new();

    /// <summary>
    ///     Where <paramref name="user" /> is sent instead of the page <paramref name="chain" /> ends in, or
    ///     <see langword="null" /> when they may open it.
    /// </summary>
    /// <param name="services">The request's or the session's services.</param>
    /// <param name="chain">The layouts and the page, outermost first.</param>
    /// <param name="user">The reader.</param>
    internal static string? SendsTo(IServiceProvider services, IReadOnlyList<Type> chain, ClaimsPrincipal user) =>
        services.GetService<TenantRequirement>() is { } required
        && PrincipalRights.IsSignedIn(user)
        && Needs(required, chain)
        && services.GetService<ITenantPresence>() is { } presence
        && !presence.IsIn(services, user, required.Administration)
            ? required.ChooseAt.Path + required.ChooseAt.QueryString   // the host keeps the reader's language
            : null;

    /// <summary>
    ///     Whether a link to <paramref name="url" /> is left out of a menu or nav now: the page it opens would send the
    ///     reader of the work in flight to the chooser.
    /// </summary>
    /// <param name="url">Where the link leads.</param>
    internal static bool Hides(RouteUrl? url)
    {
        if (url is not { PageType: not null } link
            || AmbientServices.Current is not { } services
            || services.GetService<TenantRequirement>() is null
            || !RouteResolver.TryResolve(link.Path, out var chain))
        {
            return false;
        }

        var user = services.GetService<IUserProvider>()?.Current ?? new ClaimsPrincipal(new ClaimsIdentity());
        return SendsTo(services, chain, user) is not null;
    }

    // Every page needs a tenant but the chooser, and those under a [WithoutTenant] along the chain.
    private static bool Needs(TenantRequirement required, IReadOnlyList<Type> chain)
    {
        foreach (var type in chain)
        {
            if (type == required.ChooseAt.PageType
                || Exempt.GetOrAdd(type, static page => page.GetCustomAttribute<WithoutTenantAttribute>(inherit: false) is not null))
            {
                return false;
            }
        }

        return true;
    }
}

/// <summary>That the app's pages need a tenant, and the page an administrator with none chooses one at.</summary>
/// <param name="ChooseAt">The chooser.</param>
/// <param name="Administration">The built-in tenant that counts as none, as the app keys its tenants; or null.</param>
internal sealed record TenantRequirement(RouteUrl ChooseAt, object? Administration = null);
