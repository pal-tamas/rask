using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The <c>TenantId</c> of an entity type the tenant filter narrows — or the app's user of a tenant
///     (<see cref="AccountTenancy" />) — as the read guard reads it off a row being materialized, or <see cref="None" /> for
///     a type with no tenant filter or no column to compare.
/// </summary>
/// <remarks>
///     Worked out once per entity type and kept on the model (a runtime annotation). A child filtered through its parent
///     that keeps no <c>TenantId</c> of its own has nothing to compare; its parent's row is checked, and the query's
///     SQL is (<see cref="TenantTables" />).
/// </remarks>
internal sealed class GuardedTenantColumn
{
    /// <summary>Nothing to compare.</summary>
    internal static readonly GuardedTenantColumn None = new(null, Kind.None);

    private const string Annotation = "Rask:TenantReadGuard";

    private readonly IProperty? _property;
    private readonly Kind _kind;

    private GuardedTenantColumn(IProperty? property, Kind kind)
    {
        _property = property;
        _kind = kind;
    }

    private enum Kind
    {
        None,
        Guid,
        Int32,
        Int64,
        Other,
    }

    /// <summary>Whether rows of the type are compared at all.</summary>
    internal bool IsGuarded => _kind != Kind.None;

    /// <summary>The column of <paramref name="type" />, worked out once and kept on its model.</summary>
    internal static GuardedTenantColumn For(IEntityType type) =>
        type.GetOrAddRuntimeAnnotationValue(Annotation, static entity => Build(entity!), type);

    /// <summary>The row's tenant, as the <see cref="Guid" /> the framework carries it in, or null for none.</summary>
    /// <remarks>
    ///     Read from what the query brought back, before the entity exists — a shadow column as well as a declared one —
    ///     and, for the column types a tenant is usually kept in, without boxing.
    /// </remarks>
    internal Guid? Read(in MaterializationInterceptionData row) => _kind switch
    {
        Kind.Guid => row.GetPropertyValue<Guid?>(_property!),
        Kind.Int32 => row.GetPropertyValue<int?>(_property!) is { } number ? TenantNumber.ToGuid(number) : null,
        Kind.Int64 => row.GetPropertyValue<long?>(_property!) is { } number ? TenantNumber.ToGuid(number) : null,
        Kind.Other => TenantColumn.Carried(row.GetPropertyValue(_property!)),
        _ => null,
    };

    private static GuardedTenantColumn Build(IEntityType type)
    {
        // A table of the tenant, or the app's user of one: an account row of another tenant is a leak like any other.
        if (!TenantTables.Watches(type) || type.FindProperty(Columns.TenantId) is not { } property)
        {
            return None;
        }

        return new GuardedTenantColumn(property, KindOf(property.ClrType));
    }

    private static Kind KindOf(Type clr)
    {
        if (clr == typeof(Guid?))
        {
            return Kind.Guid;
        }

        if (clr == typeof(int?))
        {
            return Kind.Int32;
        }

        return clr == typeof(long?) ? Kind.Int64 : Kind.Other;
    }
}
