using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Keeps each <see cref="BelongsToTenant{TAggregate}" /> off its aggregate's own table — its value is the sharing row's —
///     and refuses one on an aggregate the tenants do not share, which has no sharing row to keep it on.
/// </summary>
internal static class TenantValueProperties
{
    /// <summary>Ignores every <c>BelongsToTenant</c> of the entities <paramref name="entityTypes" /> lists.</summary>
    /// <exception cref="InvalidOperationException">One is declared on an aggregate that is not <see cref="ISharedBy{TTenant}" />.</exception>
    internal static void Ignore(ModelBuilder modelBuilder, List<IMutableEntityType> entityTypes)
    {
        if (!TenantValues.Any)
        {
            return;
        }

#pragma warning disable S3267 // ClrType's trimmer annotation survives a local, not a Select projection
        foreach (var entityType in entityTypes)
        {
            var clrType = entityType.ClrType;
            foreach (var declaration in TenantValues.Of(clrType))
            {
                if (!ConventionRegistry.IsShared(clrType))
                {
                    throw new InvalidOperationException(
                        $"'{clrType.Name}.{declaration.Property}' is a BelongsToTenant, which each tenant keeps on its sharing row of a " +
                        $"shared aggregate, and '{clrType.Name}' is not shared: declare it ': ISharedBy<Tenant>', or make the " +
                        "reference a BelongsTo (RASK224).");
                }

                modelBuilder.Entity(clrType).Ignore(declaration.Property);
            }
        }
#pragma warning restore S3267
    }
}
