using Microsoft.Extensions.DependencyInjection;

namespace Rask.Data;

/// <content>Where the tenant comes from, when it is not the signed-in user's claim.</content>
public static partial class RaskDataServiceCollectionExtensions
{
    /// <summary>
    ///     Says where the tenant of a request or a live session comes from — a host name, a header, a route
    ///     value, the app's own request service — in place of the signed-in user's <c>rask:tenant</c> claim.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="resolve">
    ///     Returns the tenant for the scope it is handed — a request's services, or a live session's — or
    ///     <see langword="null" /> when the work belongs to none. It must not read <c>Tenant.Current</c>, which is
    ///     the answer to this very question.
    /// </param>
    /// <returns>The same service collection.</returns>
    /// <remarks>
    ///     <para>
    ///         <code>
    /// builder.Services.AddRaskTenant(sp =&gt; sp.GetRequiredService&lt;ICurrentRequest&gt;().TenantId);
    ///         </code>
    ///     </para>
    ///     <para>
    ///         A request asks once, as it starts. A live session asks again at every event it takes — a connection
    ///         attaching, a handler, a navigation — so a user who chose another tenant in another tab works in it from
    ///         this tab's next action; between events the answer is held. The tenant in flight, every tenant filter and
    ///         every insert stamp then use it. An explicit <c>Tenant.Use</c> or <c>Tenant.Across</c> still wins, so a
    ///         background job goes on running in the tenant its row recorded.
    ///     </para>
    ///     <para>
    ///         <b>Once registered, it decides.</b> The claim is no longer the source: a signed-in user with no
    ///         tenant claim works in the resolved tenant, and one whose claim names a DIFFERENT tenant is
    ///         refused with a <see cref="Forbidden" /> the moment the tenant is read.
    ///     </para>
    ///     <para>
    ///         <b>When it names no tenant</b> a tenant-scoped table reads as EMPTY and a write to one is
    ///         refused with a <see cref="MissingTenantException" /> — never an exception on a read, and never
    ///         every tenant's rows. Without a resolver nothing changes: a read with no tenant still throws.
    ///     </para>
    ///     <para>
    ///         One that named a tenant when a page opened and names none at a later event, for the same user on the same
    ///         page, has read something only the page's first request carried. Reading the tenant then throws a
    ///         <see cref="MissingTenantException" /> that says so, instead of reading an empty table. A user who signed out,
    ///         or a page that navigated to an address with no tenant in it, is taken at the resolver's word.
    ///     </para>
    ///     <para>
    ///         The scope it is handed is the one <see cref="Db.UseScope" /> made ambient. A live session's
    ///         scope is not a request's, so read the request through <c>IHttpContextAccessor</c> rather than
    ///         through a scoped object a middleware filled in.
    ///     </para>
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     A resolver is already registered, or the resolver reads the tenant it is asked for.
    /// </exception>
    public static IServiceCollection AddRaskTenant(this IServiceCollection services, Func<IServiceProvider, Guid?> resolve)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(resolve);

        if (services.Any(static d => d.ServiceType == typeof(TenantResolver)))
        {
            throw new InvalidOperationException(
                "A tenant resolver is already registered. AddRaskTenant is called once: two resolvers would " +
                "make which tenant a request belongs to depend on the order of two lines of startup.");
        }

        services.AddSingleton(new TenantResolver(resolve));
        services.AddScoped<ResolvedTenant>();

        return services;
    }

    /// <summary>
    ///     Says where the tenant of a request or a live session comes from, for an app that numbers its tenants.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="resolve">
    ///     Returns the tenant's number — the value its rows hold in <c>TenantId</c> — or
    ///     <see langword="null" /> when the work belongs to none. An <c>int?</c> is returned as it is.
    /// </param>
    /// <returns>The same service collection.</returns>
    /// <remarks>
    ///     Exactly <see cref="AddRaskTenant(IServiceCollection, Func{IServiceProvider, Guid?})" />, with the
    ///     number carried the way <c>Tenant.Use(id)</c> carries it. Number tenants from one: tenant 0 reads as no tenant.
    /// </remarks>
    /// <exception cref="InvalidOperationException">A resolver is already registered.</exception>
    public static IServiceCollection AddRaskTenant(this IServiceCollection services, Func<IServiceProvider, long?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);

        return services.AddRaskTenant(sp => resolve(sp) is { } number ? TenantNumber.ToGuid(number) : (Guid?)null);
    }
}
