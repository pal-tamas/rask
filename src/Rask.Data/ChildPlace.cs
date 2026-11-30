using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The aggregate a changed child row belongs to, and the root's member that holds it — <c>Lines</c> for an order's
///     line, and for a line's tax too: what an <c>XUpdated</c> names as changed.
/// </summary>
internal static class ChildPlace
{
    // The same ceiling AuditingInterceptor.RootOf walks with: deeper is several aggregates.
    private const int Deepest = 4;

    /// <summary>The root of <paramref name="entry" /> and the root's member that holds it, or (null, null).</summary>
    /// <param name="context">The context being saved.</param>
    /// <param name="entry">A changed child row.</param>
    internal static (EntityEntry? Root, string? Member) Of(DbContext context, EntityEntry entry)
    {
        if (entry.Entity is not IEntity)
        {
            return (null, null);
        }

        var current = entry;
        for (var depth = 0; depth < Deepest; depth++)
        {
            if (ParentOf(context, current) is not ({ } parent, var key))
            {
                return ChildWrites.RootThatLetGo(entry.Entity) is { } root ? (context.Entry(root), MemberTo(context.Entry(root).Metadata, current.Metadata, null)) : (null, null);
            }

            if (parent.Entity is IAggregate)
            {
                return (parent, MemberTo(parent.Metadata, current.Metadata, key));
            }

            current = parent;
        }

        return (null, null);
    }

    // The parent the row is held by, and the key it is held by.
    private static (EntityEntry? Parent, IForeignKey? Key) ParentOf(DbContext context, EntityEntry entry)
    {
        var keys = entry.Metadata.GetForeignKeys()
            .Where(static key => typeof(IEntity).IsAssignableFrom(key.PrincipalEntityType.ClrType))
            .ToList();
        foreach (var (key, values) in HeldBy.Of(entry, keys))
        {
            if (TrackedPrincipals.Find(context, key, values) is { } principal)
            {
                return (principal, key);
            }
        }

        return (null, null);
    }

    // The navigation of the root that reaches the child's type: through the key, or the only one of its type.
    private static string? MemberTo(IEntityType root, IEntityType child, IForeignKey? key)
    {
        if (key?.PrincipalToDependent is { } navigation)
        {
            return navigation.Name;
        }

        var candidates = root.GetNavigations().Where(n => n.TargetEntityType == child).ToList();
        return candidates.Count == 1 ? candidates[0].Name : null;
    }
}
