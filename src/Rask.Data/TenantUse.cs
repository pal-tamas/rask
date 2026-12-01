namespace Rask.Data;

/// <summary>One use to record: a tenant uses a row of a shared aggregate.</summary>
/// <param name="Aggregate">The aggregate that says <see cref="ISharedBy{TTenant}" />.</param>
/// <param name="Tenant">The tenant, as the framework carries it.</param>
/// <param name="Id">The shared row's key.</param>
internal readonly record struct TenantUse(Type Aggregate, Guid Tenant, object Id);
