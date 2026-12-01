using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The uses of shared rows a <c>BulkInsert</c> batch of a tenant's rows records — what a save records for the same rows,
///     written by the bulk writer, which runs no interceptor, in the batch's own transaction.
/// </summary>
internal static class BulkSharingUses
{
    /// <summary>Each shared row <paramref name="rows" /> name, with the tenant of the row naming it.</summary>
    internal static List<TenantUse> Of<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(DbContext context, IEnumerable<TEntity> rows)
        where TEntity : class
    {
        if (!ConventionRegistry.AnyShared || !ConventionRegistry.IsPerTenant(typeof(TEntity)) ||
            context.Model.FindEntityType(typeof(TEntity)) is not { } type)
        {
            return [];
        }

        var references = type.GetForeignKeys()
            .Where(static k => k.Properties.Count == 1 && !k.Properties[0].IsShadowProperty() &&
                               ConventionRegistry.IsShared(k.PrincipalEntityType.ClrType))
            .ToList();
        if (references.Count == 0)
        {
            return [];
        }

        var column = type.FindProperty(Columns.TenantId) is { } declared && !declared.IsShadowProperty() ? declared : null;
        var uses = new List<TenantUse>();

        foreach (var row in rows)
        {
            if (TenantOf(row, column) is not { } tenant)
            {
                continue;
            }

            uses.AddRange(references
                .Select(reference => (Aggregate: reference.PrincipalEntityType.ClrType, Named: reference.Properties[0].GetGetter().GetClrValue(row)))
                .Where(static named => named.Named is not null)
                .Select(named => new TenantUse(named.Aggregate, tenant, named.Named!)));
        }

        return uses;
    }

    // The row's own TenantId when it declares and holds one, else the tenant in flight the writer stamps it with.
    private static Guid? TenantOf(object row, IProperty? column) =>
        column is not null && TenantColumn.Carried(column.GetGetter().GetClrValue(row)) is { } own
            ? own
            : TenantSharing.InFlight();
}
