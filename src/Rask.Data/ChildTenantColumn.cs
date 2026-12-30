using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The <c>TenantId</c> column every child of a tenant-scoped aggregate keeps: its root's tenant, stamped by Rask on
///     every write and kept in the column type the root keeps its own in.
/// </summary>
/// <remarks>
///     <para>
///         A child that declares no <c>TenantId</c> gets a shadow one, mapped as its root's is mapped — the same type, the
///         same conversion, length, store type and, when the root names its column, the same name — and nullable, so a
///         row an older release inserts beside this one during a deploy is still written (it is stamped the next time its
///         aggregate is saved, and the next migration that asks fills what is left). A child that declares one keeps its
///         own mapping.
///     </para>
///     <para>
///         The filter is still the parent's (<see cref="TenantParents" />): the column is the first half of reading a
///         child by it, a release that already writes it everywhere before any release reads by it.
///     </para>
/// </remarks>
internal static class ChildTenantColumn
{
    // The same ceiling the aggregate's other walks keep: deeper than this is several aggregates under one name.
    private const int Deepest = 4;

    /// <summary>Maps <paramref name="child" />'s tenant column, once its root has one to follow.</summary>
    internal static void Map(ModelBuilder modelBuilder, IMutableEntityType child)
    {
        var builder = ISharedRow.BuilderOf(modelBuilder, child);

        // A member the class declares — of any visibility — is the app's own column, mapped as it is declared.
        if (Declared(child.ClrType) is { } member)
        {
            builder.Property(member.PropertyType, Columns.TenantId);
            return;
        }

        // A root mapped later than its child has no column yet: the settle after every Configure maps it.
        if (RootColumn(child, depth: 0) is not { } root)
        {
            return;
        }

        if (child.FindProperty(Columns.TenantId) is { } earlier && earlier.ClrType != root.ClrType)
        {
            child.RemoveProperty(earlier);
        }

        // The row of a list of references keeps every column through its indexer.
        var tenant = child.HasSharedClrType
            ? builder.IndexerProperty(root.ClrType, Columns.TenantId)
            : builder.Property(root.ClrType, Columns.TenantId);
        Mirror(tenant, root);
    }

    // The root's own tenant column, up the first path the aggregate's collections make to it.
    private static IMutableProperty? RootColumn(IMutableEntityType type, int depth)
    {
        if (depth >= Deepest)
        {
            return null;
        }

        foreach (var key in TenantParents.KeysOf(type, TenantParents.IsPartitioned))
        {
            var parent = (IMutableEntityType)key.PrincipalEntityType;
            var found = typeof(IAggregate).IsAssignableFrom(parent.ClrType)
                ? parent.FindProperty(Columns.TenantId)
                : RootColumn(parent, depth + 1);

            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    // As the root keeps it, so the stamp, the fill a migration writes and a later filter compare like with like. Always
    // optional: what makes it required is a later release, once every row has one.
    private static void Mirror(PropertyBuilder tenant, IMutableProperty root)
    {
        var property = tenant.Metadata;
        property.IsNullable = true;

        if (((IConventionProperty)root).GetColumnNameConfigurationSource() == ConfigurationSource.Explicit &&
            root.GetColumnName() is { Length: > 0 } name)
        {
            property.SetColumnName(name);
        }

        if (root.GetColumnType() is { Length: > 0 } columnType)
        {
            property.SetColumnType(columnType);
        }

        if (root.GetValueConverter() is { } converter)
        {
            property.SetValueConverter(converter);
        }
        else if (root.GetProviderClrType() is { } stored)
        {
            property.SetProviderClrType(stored);
        }

        if (root.GetMaxLength() is { } maxLength)
        {
            property.SetMaxLength(maxLength);
        }

        if (root.IsUnicode() is { } unicode)
        {
            property.SetIsUnicode(unicode);
        }

        if (root.IsFixedLength() is { } fixedLength)
        {
            property.SetIsFixedLength(fixedLength);
        }
    }

    // An internal member as well: a legacy table's column an app keeps behind one, which EF Core maps by name the same way.
#pragma warning disable S3011
    private static PropertyInfo? Declared([DynamicallyAccessedMembers(DataTrimming.Entity)] Type clrType) =>
        clrType.GetProperty(Columns.TenantId, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
#pragma warning restore S3011
}
