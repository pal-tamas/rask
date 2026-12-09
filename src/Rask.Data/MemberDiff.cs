using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     Which members of an aggregate a save changes — the one answer <c>IsChanged(…)</c> inside its rules
///     (<see cref="RulesAsked" />) and the <c>Changed</c> of its <c>XUpdated</c> (<see cref="ChangedMembers" />) both give.
/// </summary>
/// <remarks>
///     A member is the aggregate's own, by the name it is written with: a column, a <c>BelongsTo</c> (<c>HeldBy</c>, not its
///     column <c>HeldById</c>), a value object, or a collection of children — changed when a row of it is added, changed or
///     removed. The key, the version, the stamps and the tenant are the save's own bookkeeping, never a change, and a value
///     set back to what was read is no change either.
/// </remarks>
internal static class MemberDiff
{
    private static readonly HashSet<string> Bookkeeping = new(StringComparer.Ordinal)
    {
        Columns.Version, Columns.CreatedAt, Columns.UpdatedAt, "CreatedBy", "UpdatedBy", Columns.ArchivedAt, "DeletedBy",
        Columns.TenantId,
    };

    /// <summary>The root's own changed columns, each under its member's name.</summary>
    internal static IEnumerable<(string Member, PropertyEntry Property)> Properties(EntityEntry root) =>
        root.State == EntityState.Modified
            ? root.Properties.Where(Changed).Select(static p => (BelongsToRelationships.FieldOf(p.Metadata), p))
            : [];

    /// <summary>The root's own changed value objects of several values.</summary>
    internal static IEnumerable<ComplexPropertyEntry> Complex(EntityEntry root) =>
        root.State == EntityState.Modified ? root.ComplexProperties.Where(Changed) : [];

    /// <summary>The root's navigation a row of <paramref name="row" />'s type sits under, however deep: <c>Lines</c> for a line, and for its part.</summary>
    internal static string? NavigationTo(IEntityType from, Type row, int depth = 0)
    {
        if (depth > 4)
        {
            return null;
        }

        foreach (var navigation in from.GetNavigations().Where(static n => !n.IsOnDependent))
        {
            var target = navigation.TargetEntityType;
            if (target.ClrType.IsAssignableFrom(row) || NavigationTo(target, row, depth + 1) is not null)
            {
                return navigation.Name;
            }
        }

        return null;
    }

    private static bool Changed(PropertyEntry property)
    {
        var metadata = property.Metadata;
        return property.IsModified &&
               !metadata.IsKey() &&
               !metadata.IsConcurrencyToken &&
               !Bookkeeping.Contains(metadata.Name) &&
               !metadata.GetValueComparer().Equals(property.OriginalValue, property.CurrentValue);
    }

    private static bool Changed(ComplexPropertyEntry complex) =>
        complex.Properties.Any(Changed) || complex.ComplexProperties.Any(Changed);
}
