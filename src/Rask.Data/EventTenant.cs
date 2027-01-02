using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     The tenant an event a save raised belongs to: the tenant of the aggregate that raised it, so its handlers run there
///     — in memory after the commit, from the outbox, or as a job — whatever scope the save ran in.
/// </summary>
/// <remarks>
///     A save never moves a row between tenants, and saves one only in its own tenant or under <c>Tenant.Across()</c>; so the
///     row's own column names the tenant the change was made in, and under <c>Tenant.Across()</c> — an administrator fixing a
///     partner's row — it is the one thing that still does.
/// </remarks>
internal static class EventTenant
{
    /// <summary>
    ///     The tenant <paramref name="entry" />'s row belongs to, as the <see cref="Guid" /> the framework carries — or
    ///     <see langword="null" /> when its table is not partitioned by tenant, or the row has none yet (an insert the stamp
    ///     has not reached, which then takes the tenant in flight).
    /// </summary>
    /// <param name="entry">The tracked aggregate that raised the events.</param>
    internal static Guid? Own(EntityEntry entry)
    {
        if (!ConventionRegistry.IsPerTenant(entry.Metadata.ClrType) || entry.Metadata.FindProperty(Columns.TenantId) is not { } column)
        {
            return null;
        }

        return TenantColumn.Carried(entry.Property(column.Name).CurrentValue) is { } tenant && tenant != Guid.Empty ? tenant : null;
    }

    /// <summary>
    ///     <see cref="Own" />, else the tenant in flight: what a stored event records, so its handler runs where the change
    ///     was made.
    /// </summary>
    /// <param name="entry">The tracked aggregate that raised the events.</param>
    internal static Guid? Of(EntityEntry entry) => Own(entry) ?? TenantInFlight.Key;
}
