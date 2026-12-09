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
        Chooser(chooseAt);
        return Require(services, new TenantRequirement(chooseAt));
    }

    /// <summary>
    ///     Makes every page need a tenant, as <see cref="RequireTenant(IServiceCollection, RouteUrl)" /> does, and counts
    ///     <paramref name="administration" /> — the built-in tenant an administrator works in before choosing one — as
    ///     none: there too the pages send the reader to <paramref name="chooseAt" /> and their links are not drawn.
    ///     <c>builder.Services.RequireTenant(chooseAt: Routes.TenantsPage(), administration: 1);</c>
    /// </summary>
    /// <typeparam name="TTenantKey">The tenants' key: a <see cref="Guid" />, an <see cref="int" />, a <see cref="long" />, or a typed id.</typeparam>
    /// <param name="services">The app's services.</param>
    /// <param name="chooseAt">The page a tenant is chosen at — a generated route, so the guard knows it.</param>
    /// <param name="administration">The administration tenant's key.</param>
    /// <returns>The services, to go on registering.</returns>
    public static IServiceCollection RequireTenant<TTenantKey>(this IServiceCollection services, RouteUrl chooseAt, TTenantKey administration)
        where TTenantKey : notnull
    {
        Chooser(chooseAt);
        ArgumentNullException.ThrowIfNull(administration);
        return Require(services, new TenantRequirement(chooseAt, administration));
    }

    private static void Chooser(RouteUrl chooseAt)
    {
        if (string.IsNullOrWhiteSpace(chooseAt.Path))
        {
            throw new ArgumentException("The chooser is a page's route, with a path.", nameof(chooseAt));
        }
    }

    private static IServiceCollection Require(IServiceCollection services, TenantRequirement required)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.RemoveAll<TenantRequirement>();
        services.AddSingleton(required);
        return services;
    }
}
