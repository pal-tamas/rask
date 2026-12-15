using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Rask.Core.Globalization;

namespace Rask.Data;

/// <summary>
///     Refuses a write to an archived aggregate — anything but its <c>Restore</c> — and every write in an archived tenant,
///     before anything is written: what makes an archived row — one whose declared <c>ArchivedAt</c> is set — and a whole
///     archived tenant read-only.
/// </summary>
/// <remarks>
///     <para>
///         Asked by every save (<see cref="AuditingInterceptor" />) and by every write that is a statement
///         (<see cref="TenantInFlight.DemandForWrite" />), so a page's operation, a job, an outbox handler, a loader and
///         a data step are refused alike. The row's own <c>ArchivedAt</c> is what was read; the tenant's is its row's, as
///         <c>Tenant.Current</c> reads it.
///     </para>
///     <para>
///         A tenant's archive copies nothing onto its rows: each row keeps its own <c>ArchivedAt</c>, so restoring the
///         tenant brings back exactly what it had.
///     </para>
/// </remarks>
internal static class ArchivedWrite
{
    /// <summary>What a write to an archived row says, in English where the app has no catalog.</summary>
    internal const string Message = "Archived — read only.";

    /// <summary>The refusal, in the reader's language.</summary>
    internal static Archived Refusal() => new(RaskStrings.Get(RaskString.ArchivedReadOnly, Message));

    /// <summary>Refuses the save when it writes an archived aggregate, or a tenant's row while the tenant is archived.</summary>
    /// <exception cref="Archived">It does.</exception>
    internal static void Refuse(DbContext context)
    {
        bool? tenantArchived = null;
        foreach (var entry in context.ChangeTracker.Entries<IEntity>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
            {
                continue;
            }

            if (entry.Entity is IAggregate && entry.State != EntityState.Added && WritesArchived(entry))
            {
                throw Refusal();
            }

            // A child of an archived aggregate is as read-only as its root — in the root's Restore too: a restore
            // restores, and the change is the next write's.
            if (entry.Entity is not IAggregate && AuditingInterceptor.RootOf(context, entry) is { } root && WasArchived(root))
            {
                throw Refusal();
            }

            if (ConventionRegistry.IsPerTenant(entry.Metadata.ClrType) && (tenantArchived ??= InArchivedTenant()))
            {
                throw Refusal();
            }
        }
    }

    /// <summary>Whether the tenant the work in flight is for is archived, so nothing in it may be written.</summary>
    internal static bool InArchivedTenant() => TenantInFlight.Key is { } tenant && CurrentRows.TenantArchived(tenant);

    // Archived when it was read.
    private static bool WasArchived(EntityEntry root) =>
        ArchivedAtOf(root) is { } column && root.Property(column.Name).OriginalValue is not null;

    // The ArchivedAt column of a row that can be archived; none of a class whose ArchivedAt is no archive's.
    private static Microsoft.EntityFrameworkCore.Metadata.IProperty? ArchivedAtOf(EntityEntry entry) =>
        ConventionRegistry.IsArchivable(entry.Metadata.ClrType) ? entry.Metadata.FindProperty(Columns.ArchivedAt) : null;

    // Archived when it was read, and this is no Restore: one that clears ArchivedAt and changes nothing else of its own.
    private static bool WritesArchived(EntityEntry entry)
    {
        if (ArchivedAtOf(entry) is not { } column)
        {
            return false;
        }

        var archivedAt = entry.Property(column.Name);
        if (archivedAt.OriginalValue is null)
        {
            return false;
        }

        return entry.State == EntityState.Deleted || archivedAt.CurrentValue is not null || entry.Properties.Any(static p =>
            p.IsModified && p.Metadata.Name is not (Columns.ArchivedAt or Columns.UpdatedAt or Columns.Version));
    }
}
