using Rask.Data;

namespace Rask.Caching;

/// <summary>
///     A cache key made the tenant in flight's own: <c>{tenant:N}:{key}</c>, or the key as it is when no tenant is in flight.
/// </summary>
/// <remarks>
///     A tenant cannot form another tenant's key, so two tenants never share an entry — in the store, or in the load
///     two callers that miss together share (<see cref="TypedCache" />).
/// </remarks>
internal static class CacheTenant
{
    /// <summary><paramref name="key" /> in the tenant in flight.</summary>
    internal static string Scoped(string key) =>
        TenantInFlight.Key is { } tenant ? string.Concat(tenant.ToString("N"), ":", key) : key;
}
