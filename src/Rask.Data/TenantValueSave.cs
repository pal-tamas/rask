using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Rask.Cqrs;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     Before a save: each <see cref="PerTenant{TAggregate}" /> the save changes, for the tenant in flight — refused with
///     no tenant to write it for, refused when it names a row the tenant does not read, and, when it names a shared row, that
///     row's use recorded as any reference records it.
/// </summary>
/// <remarks>
///     The aggregate a value names is asked through its own filters, as a tenant's reference is (<see cref="ReferencedTenantCheck" />):
///     a tenant's own row must be the tenant in flight's, a shared one only there. The values themselves are written after the
///     save's own commands, inside its transaction (<see cref="TenantSharingWrite" />).
/// </remarks>
internal static class TenantValueSave
{
    /// <summary>The rows whose values the save writes, once each is asked; the shared rows they name, as uses.</summary>
    /// <exception cref="InvalidOperationException">A value changes with no tenant in flight.</exception>
    /// <exception cref="RaskValidationException">A value names a row the tenant does not read.</exception>
    internal static async Task<List<TenantValueWrite>> CollectAsync(DbContext context, List<TenantUse> uses, CancellationToken cancellationToken)
    {
        var writes = new List<TenantValueWrite>();
        if (!TenantValues.Any)
        {
            return writes;
        }

        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            var changed = TenantValues.Changed(entry);
            if (changed.Count == 0)
            {
                continue;
            }

            var tenant = TenantSharing.InFlight() ?? throw NoTenant(entry, changed[0]);
            foreach (var declaration in changed)
            {
                if (declaration.Read(entry.Entity) is not { } named)
                {
                    continue;
                }

                await RefuseUnreadAsync(context, declaration, named, cancellationToken).ConfigureAwait(false);
                if (ConventionRegistry.IsShared(declaration.Aggregate))
                {
                    uses.Add(new TenantUse(declaration.Aggregate, tenant, named));
                }
            }

            writes.Add(new TenantValueWrite(entry.Metadata.ClrType, tenant, entry.Entity));
        }

        return writes;
    }

    // A row the tenant in flight does not read: another tenant's, or none at all — told the same, as a reference's is.
    private static async Task RefuseUnreadAsync(DbContext context, TenantValueDeclaration declaration, object named, CancellationToken cancellationToken)
    {
        if (context.Model.FindEntityType(declaration.Aggregate) is not { } target || target.FindPrimaryKey() is not { } key)
        {
            return;
        }

        var missing = await ReferencedTenantCheck.MissingAsync(context, key, [[named]], cancellationToken).ConfigureAwait(false);
        if (missing.Count > 0)
        {
            throw new RaskValidationException([
                new FieldFailure(ReferencedTenantCheck.SentenceOf(target, named, declaration.Property), [declaration.Property]),
            ]);
        }
    }

    private static InvalidOperationException NoTenant(EntityEntry entry, TenantValueDeclaration declaration)
    {
        var aggregate = entry.Metadata.ClrType.Name;
        return new InvalidOperationException(
            $"'{aggregate}.{declaration.Property}' is each tenant's own, and this save " +
            (TenantInFlight.IsAcrossTenants ? "runs across the tenants" : "has no tenant") +
            ", so there is no tenant to write it for. Write it inside the tenant whose value it is: " +
            $"'using ({TenantInFlight.Named}.Use(tenantId)) {{ await {aggregate}.Update(id, x => …); }}'.");
    }
}
