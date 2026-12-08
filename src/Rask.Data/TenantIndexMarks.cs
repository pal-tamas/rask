using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     Which tables <c>TenantIndexConvention</c> indexes by their tenant, and the mark a migration's add of that
///     index carries (<see cref="IfMissing" />).
/// </summary>
/// <remarks>
///     Linked into Rask.SqlServer with <see cref="RaskMigrationsModelDiffer" />, so it names the model's markers by their
///     strings rather than through the Rask.Data types that hold them.
/// </remarks>
internal static class TenantIndexMarks
{
    // ModelBuilderExtensions.TenantFilter, TenantParents.Annotation and Columns.TenantId.
    private const string TenantFilter = "Tenant";
    private const string ThroughParent = "Rask:TenantThroughParent";
    private const string TenantId = "TenantId";

    /// <summary>
    ///     Marks each index over a tenant's aggregate's <c>TenantId</c> alone that <paramref name="operations" /> add to a
    ///     table already there as <see cref="IfMissing" />: it is Rask's to make, so a database that has it already is migrated.
    /// </summary>
    /// <param name="operations">A migration's operations, as the differ found them.</param>
    /// <param name="target">The model the migration brings the database to.</param>
    internal static void MarkIfMissing(IReadOnlyList<MigrationOperation> operations, IRelationalModel target)
    {
        var created = operations.OfType<CreateTableOperation>().Select(static c => (c.Name, c.Schema)).ToHashSet();
        foreach (var index in operations.OfType<CreateIndexOperation>().Where(i => !created.Contains((i.Table, i.Schema))))
        {
            if (index.Columns is [var only] &&
                target.Model.GetEntityTypes().Any(e => Indexes(e) && Is(e, index.Table, index.Schema) &&
                    string.Equals(e.FindProperty(TenantId)!.GetColumnName(StoreObjectIdentifier.Table(index.Table, index.Schema)), only, StringComparison.Ordinal)))
            {
                index[IfMissing.Annotation] = true;
            }
        }
    }

    private static bool Is(IReadOnlyEntityType entityType, string table, string? schema) =>
        string.Equals(entityType.GetTableName(), table, StringComparison.Ordinal) &&
        string.Equals(entityType.GetSchema(), schema, StringComparison.Ordinal);

    /// <summary>
    ///     Whether <paramref name="entityType" /> is one this indexes by its tenant: the root of its own table, filtered on
    ///     its own <c>TenantId</c>.
    /// </summary>
    /// <param name="entityType">An entity type of the model.</param>
    internal static bool Indexes(IReadOnlyEntityType entityType) =>
        entityType.BaseType is null &&
        !entityType.IsOwned() &&
        entityType.GetTableName() is not null &&
        entityType.FindDeclaredQueryFilter(TenantFilter) is not null &&
        entityType.FindAnnotation(ThroughParent)?.Value is not true &&
        entityType.FindProperty(TenantId) is not null;
}
