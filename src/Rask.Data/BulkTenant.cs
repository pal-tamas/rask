using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The tenant column of a per-tenant table, as the bulk writer stamps and checks it in <see cref="AuditingInterceptor" />'s
///     place: a row without a tenant takes the one in flight (none inside <c>Tenant.None()</c>), a row with one must have
///     that one (or be written inside <c>Tenant.Across()</c>).
/// </summary>
internal sealed class BulkTenant(Func<object, object?> read, Action<object, object?> write, IReadOnlyProperty column, string table)
{
    internal void Stamp(object entity)
    {
        var current = read(entity);
        if (current is null || Equals(current, Guid.Empty))
        {
            write(entity, TenantColumn.InFlight(column, table));
            return;
        }

        if (TenantInFlight.IsAcrossTenants)
        {
            return; // set deliberately, on somebody's behalf
        }

        var inFlight = TenantColumn.ValueFor(TenantInFlight.RequiredKey, column.ClrType, table);
        if (!Equals(current, inFlight))
        {
            throw new InvalidOperationException(
                $"'{table}' is bulk inserted with tenant {current} in tenant {inFlight}. A row belongs to the tenant it is " +
                $"written in; insert it there, or inside {TenantInFlight.Named}.Across() when crossing tenants is the point.");
        }
    }
}
