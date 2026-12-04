namespace Rask.Data;

/// <summary>A shared row whose tenant's own values a save writes: the aggregate, the tenant, and the row as it holds them.</summary>
/// <param name="Aggregate">The shared aggregate.</param>
/// <param name="Tenant">The tenant whose values they are.</param>
/// <param name="Entity">The row, whose key and values are read as they are written.</param>
internal sealed record TenantValueWrite(Type Aggregate, Guid Tenant, object Entity);
