using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Rask.Core.Routing;

/// <summary>Turns on the tenant guard: every page needs a tenant in flight.</summary>
public static class RaskTenantGuardServiceCollectionExtensions
{
    /// <summary>
    ///     Makes every page need a tenant: a signed-in reader with none in flight — an administrator who has not chosen a
    ///     partner — is sent to <paramref name="chooseAt" /> before the page is built, and a menu or nav link to such a
    ///     page is not drawn. A page that is opened with no tenant says <see cref="WithoutTenantAttribute" />; the chooser
    ///     never needs one. <c>builder.Services.RequireTenant(chooseAt: Routes.TenantsPage());</c>
    /// </summary>
    /// <param name="services">The app's services.</param>
    /// <param name="chooseAt">The page a tenant is chosen at — a generated route, so the guard knows it.</param>
    /// <returns>The services, to go on registering.</returns>
    /// <remarks>
    ///     Asked where <c>[Authorize]</c> is: a <c>302</c> on the first request, a navigation that replaces the address in
    ///     an open session. Rails: a <c>before_action</c> that redirects without <c>ActsAsTenant.current_tenant</c> ·
    ///     Laravel: the tenancy route middleware.
    /// </remarks>
    public static IServiceCollection RequireTenant(this IServiceCollection services, RouteUrl chooseAt)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(chooseAt.Path, nameof(chooseAt));
        services.RemoveAll<TenantRequirement>();
        services.AddSingleton(new TenantRequirement(chooseAt));
        return services;
    }
}
