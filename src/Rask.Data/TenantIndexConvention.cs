using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Migrations.Operations;

namespace Rask.Data;

/// <summary>
///     Gives every aggregate that <see cref="IBelongsTo{TTenant}" /> a tenant an index over its <c>TenantId</c>, as the
///     model is finalized — unless one of its indexes or keys already starts with that column.
/// </summary>
/// <remarks>
///     <para>
///         Every read of such a table asks for the tenant in flight first (the tenant filter), so a table with no index
///         that starts with the tenant scans every tenant's rows for each of them. The app writes no line for it: an index
///         it declared, a unique rule, a composite key or one of Rask's own that leads with the tenant serves the filter
///         already, and the table gets nothing more — so an app that has one owes no migration.
///     </para>
///     <para>
///         The index is added at convention strength before the constraints are named — by this convention, after every
///         other, and by <see cref="ConstraintNameConvention" /> before it names any, whichever order the app stated its
///         <c>ConstraintNames</c> in — so the app's rule names it as it names an index the app wrote:
///         <c>ix_supplies_tenant_id</c> by Rask's rule. A read model is left alone: the schema is the write model's.
///     </para>
///     <para>
///         A migration that adds it to a table already there adds it only where the database lacks it
///         (<see cref="MarkIfMissing" />), as it adds the tenant's key.
///     </para>
///     <para>
///         Only the root of an aggregate: a child is filtered through its parent (<see cref="TenantParents" />), and reads
///         its tenant from there.
///     </para>
/// </remarks>
internal sealed class TenantIndexConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context) =>
        Declare(modelBuilder);

    /// <summary>Adds the index to every tenant's aggregate of <paramref name="modelBuilder" /> that has none led by its tenant.</summary>
    /// <param name="modelBuilder">The model being finalized.</param>
    internal static void Declare(IConventionModelBuilder modelBuilder)
    {
        if (modelBuilder.Metadata.FindAnnotation(ReadModelRegistry.Annotation) is not null)
        {
            return;
        }

        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes().ToList())
        {
            if (TenantColumnOf(entityType) is { } tenant && !LedBy(entityType, tenant))
            {
                entityType.Builder.HasIndex([tenant]);
            }
        }
    }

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
                    string.Equals(e.FindProperty(Columns.TenantId)!.GetColumnName(StoreObjectIdentifier.Table(index.Table, index.Schema)), only, StringComparison.Ordinal)))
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
        entityType.FindDeclaredQueryFilter(ModelBuilderExtensions.TenantFilter) is not null &&
        !TenantParents.IsThroughParent(entityType) &&
        entityType.FindProperty(Columns.TenantId) is not null;

    private static IConventionProperty? TenantColumnOf(IConventionEntityType entityType) =>
        Indexes(entityType) ? entityType.FindProperty(Columns.TenantId) : null;

    // Whether an index or a key of the table — of the type or of one in its hierarchy — starts with the tenant column.
    private static bool LedBy(IConventionEntityType entityType, IConventionProperty tenant) =>
        entityType.GetIndexes().Concat(entityType.GetDerivedIndexes())
            .Any(index => index.Properties.Count > 0 && ReferenceEquals(index.Properties[0], tenant)) ||
        entityType.GetKeys().Any(key => ReferenceEquals(key.Properties[0], tenant));
}
