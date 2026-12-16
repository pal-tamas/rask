namespace Rask.Data;

/// <summary>
///     A context that keeps the tenant read guard's state itself (<see cref="TenantReadState" />), so a row's check is a
///     field read rather than a lookup: Rask's own write and read contexts.
/// </summary>
internal interface ITenantReadGuarded
{
    /// <summary>What the query this context is running expects of its rows.</summary>
    TenantReadState TenantReads { get; }
}
