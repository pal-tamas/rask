using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What a save really changes of an aggregate — the members whose value differs from the one read, and the child
///     collections a row of which it adds, removes or changes — with what each member held before: an
///     <c>XUpdated</c>'s <see cref="Changes{TAggregate}" />.
/// </summary>
/// <remarks>
///     The key, the version, the stamps and the tenant are the save's own bookkeeping, never a change of the aggregate's,
///     so a save that touches nothing else raises no <c>XUpdated</c>.
/// </remarks>
internal static class ChangedMembers
{
    private static readonly HashSet<string> Bookkeeping = new(StringComparer.Ordinal)
    {
        "Version", "CreatedAt", "UpdatedAt", "CreatedBy", "UpdatedBy", "DeletedAt", "DeletedBy", "TenantId",
    };

    /// <summary>The changed members of <paramref name="root" />, and the old value of each that has one.</summary>
    /// <param name="root">The aggregate's entry.</param>
    /// <param name="children">The child collections the save changes.</param>
    internal static (List<string> Members, Dictionary<string, object?> Before) Of(EntityEntry root, HashSet<string> children)
    {
        var members = new List<string>();
        var before = new Dictionary<string, object?>(StringComparer.Ordinal);

        if (root.State == EntityState.Modified)
        {
            foreach (var property in root.Properties)
            {
                if (Changed(property) && property.Metadata.PropertyInfo is { } info)
                {
                    members.Add(info.Name);
                    before[info.Name] = property.OriginalValue;
                }
            }

            object? old = null;
            foreach (var complex in root.ComplexProperties)
            {
                if (complex.Metadata.PropertyInfo is { } info && Changed(complex))
                {
                    old ??= Original(root);
                    members.Add(info.Name);
                    before[info.Name] = old is null ? null : info.GetValue(old);
                }
            }
        }

        // In the order the aggregate declares them, after its own values.
        members.AddRange(root.Metadata.GetNavigations().Select(static n => n.Name).Where(children.Contains));

        return (members, before);
    }

    private static bool Changed(PropertyEntry property)
    {
        var metadata = property.Metadata;
        return property.IsModified &&
               !metadata.IsShadowProperty() &&
               !metadata.IsKey() &&
               !metadata.IsConcurrencyToken &&
               !Bookkeeping.Contains(metadata.Name) &&
               !metadata.GetValueComparer().Equals(property.OriginalValue, property.CurrentValue);
    }

    private static bool Changed(ComplexPropertyEntry complex) =>
        complex.Properties.Any(Changed) || complex.ComplexProperties.Any(Changed);

    // The aggregate as it was read, to take a value object's old value from: EF builds it from the original values.
    private static object? Original(EntityEntry root)
    {
        try
        {
            return root.OriginalValues.ToObject();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
