using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Rask.Data;

/// <summary>
///     Gives every aggregate that <see cref="IBelongsTo{TTenant}" /> a tenant an index over its <c>TenantId</c>, as the
///     model is finalized — unless one of its unfiltered indexes or keys already starts with that column. A filtered index does not count.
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
///         (<see cref="TenantIndexMarks" />), as it adds the tenant's key.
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
                // An app's filtered index over the tenant alone is the one HasIndex([tenant]) would find and hand back, so the
                // full one is stated under a name of its own then — the app's rule renames it as it does any.
                _ = entityType.FindIndex([tenant]) is null
                    ? entityType.Builder.HasIndex([tenant])
                    : entityType.Builder.HasIndex([tenant], "TenantId");
            }
        }
    }

    private static IConventionProperty? TenantColumnOf(IConventionEntityType entityType) =>
        TenantIndexMarks.Indexes(entityType) ? entityType.FindProperty(Columns.TenantId) : null;

    /// <summary>
    ///     Whether <paramref name="index" /> serves a part of the rows because its app said so (<c>HasFilter</c>). The filter
    ///     SQL Server's own convention writes on a unique index over a nullable column (<c>… IS NOT NULL</c>) is not one: the
    ///     index still serves every row the tenant filter asks for.
    /// </summary>
    /// <param name="index">An index of the model being finalized.</param>
    internal static bool IsFiltered(IConventionIndex index) =>
        index.GetFilter() is not null &&
        index.GetFilterConfigurationSource() is ConfigurationSource.Explicit or ConfigurationSource.DataAnnotation;

    // Whether an unfiltered index or a key of the table — of the type or of one in its hierarchy — starts with the tenant
    // column. A filtered index serves a part of the rows only, so it does not serve the tenant filter.
    private static bool LedBy(IConventionEntityType entityType, IConventionProperty tenant) =>
        entityType.GetIndexes().Concat(entityType.GetDerivedIndexes())
            .Any(index => index.Properties.Count > 0 && !IsFiltered(index) && ReferenceEquals(index.Properties[0], tenant)) ||
        entityType.GetKeys().Any(key => ReferenceEquals(key.Properties[0], tenant));
}
