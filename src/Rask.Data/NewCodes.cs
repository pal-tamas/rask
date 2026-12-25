using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Core.Globalization;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     A code a save writes anew that no new write may hold: a retired one (<c>[Retired]</c>) or one the code no longer
///     declares. A row that already holds one keeps it — only a new row, or a column this save changes, is asked.
/// </summary>
internal static class NewCodes
{
    // Whether a row of the type has a code among its columns: only then is a save of one asked about its codes. Per type,
    // not per process: whether some other model of the process maps a code says nothing about this row.
    private static readonly ConditionalWeakTable<IEntityType, StrongBox<bool>> HoldsCodes = new();

    /// <summary>What is wrong with the codes <paramref name="entry" /> writes anew, one failure per field.</summary>
    /// <param name="entry">The row being saved.</param>
    /// <returns>The failures, named by the row's own fields; none for most rows.</returns>
    internal static List<FieldFailure> Refused(EntityEntry entry)
    {
        List<FieldFailure>? refused = null;
        if (!Holds(entry.Metadata) || entry.State is not (EntityState.Added or EntityState.Modified))
        {
            return [];
        }

        foreach (var property in entry.Properties)
        {
            if (property.CurrentValue is not ICode code || (!code.IsRetired && code.IsKnown) ||
                (entry.State == EntityState.Modified && (!property.IsModified || Equals(property.OriginalValue, code))))
            {
                continue;
            }

            var message = code.IsKnown
                ? RaskStrings.Get(RaskString.ValidationCodeRetired, "{0} is no longer in use.", code.Name)
                : RaskStrings.Get(RaskString.ValidationCodeUnknown, "\"{0}\" is not one of the values.", code.Code);
            (refused ??= []).Add(new FieldFailure(message, [property.Metadata.Name], Source: code.GetType().Name));
        }

        return refused ?? [];
    }

    private static bool Holds(IEntityType type) =>
        HoldsCodes.GetValue(type, static t => new StrongBox<bool>(t.GetProperties().Any(static p => CodeKinds.Of(p.ClrType) is not null))).Value;
}
