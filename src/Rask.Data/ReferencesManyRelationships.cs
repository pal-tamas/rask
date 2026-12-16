using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     How each <see cref="ReferencesMany{TTarget}" /> is mapped: as the table a hand-written link child
///     <c>Entity&lt;(Report, Card)&gt;</c> had — <c>ReportCards</c>, keyed by (<c>ReportId</c>, <c>CardId</c>) in that order —
///     a child of its owner (its key to the owner takes a child's delete), and a foreign key to the target that refuses the
///     delete of a target still named, as the hand-written <c>.OnDelete(DeleteBehavior.Restrict)</c> did.
/// </summary>
/// <remarks>
///     The row is an entity of the type Rask generated for the set, its two columns indexer properties named as the
///     hand-written link child's were, so the model — and a migration's diff — is the one that link child made. The owner's
///     navigation to the rows is a hidden property the generated code declares; the set itself is no column.
/// </remarks>
internal static class ReferencesManyRelationships
{
    /// <summary>Records one set, as its generated code declares it.</summary>
    public static void Declare<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TOwner,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TRow,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TOwnerKey,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTargetKey>(
        string property, string navigation, Func<TOwner, ReferencesMany<TTarget>> read)
        where TOwner : class
        where TTarget : class, IEntity
        where TRow : ReferenceRow<TTarget>
    {
        ReferencesManyRows.Declare(new ReferencesManyDeclaration(
            typeof(TOwner), property, typeof(TTarget), typeof(TRow), typeof(TOwnerKey), typeof(TTargetKey), navigation,
            owner => read((TOwner)owner).Select(static r => r.Key!)));
    }

    /// <summary>
    ///     Maps every set of the entities <paramref name="entityTypes" /> lists, and adds each set's row to the list, so the
    ///     conventions after it — the tenancy above all — treat it as the child it is.
    /// </summary>
    /// <param name="modelBuilder">The model being built.</param>
    /// <param name="entityTypes">The entity types the model holds; the rows are added to it.</param>
    public static void Apply(ModelBuilder modelBuilder, List<IMutableEntityType> entityTypes)
    {
        if (!ReferencesManyRows.Any)
        {
            return;
        }

        foreach (var entityType in entityTypes.ToList())
        {
            if (entityType.IsOwned() || entityType.BaseType is not null)
            {
                continue;
            }

#pragma warning disable S3267 // ClrType's trimmer annotation survives a local, not a Select projection
            foreach (var declaration in ReferencesManyRows.DeclaredBy(entityType.ClrType))
            {
                if (Map(modelBuilder, declaration) is { } row && !entityTypes.Contains(row))
                {
                    entityTypes.Add(row);
                }
            }
#pragma warning restore S3267
        }
    }

    private static IMutableEntityType? Map(ModelBuilder modelBuilder, ReferencesManyDeclaration declaration)
    {
        // A context that maps the owner but not the target keeps no set: the table is the target's as much as the owner's.
        if (modelBuilder.Model.FindEntityType(declaration.Target) is null)
        {
            modelBuilder.Entity(declaration.Owner).Ignore(declaration.Property);
            return null;
        }

        var owner = modelBuilder.Entity(declaration.Owner);
        owner.Ignore(declaration.Property);

        var row = modelBuilder.Entity(declaration.Row);
        ((IConventionEntityType)row.Metadata).Builder.ToTable(declaration.Table, fromDataAnnotation: true);
        row.IndexerProperty(declaration.OwnerKey, declaration.OwnerProperty).IsRequired().ValueGeneratedNever();
        row.IndexerProperty(declaration.TargetKey, declaration.TargetProperty).IsRequired().ValueGeneratedNever();
        row.HasKey(declaration.OwnerProperty, declaration.TargetProperty);

        // The owner's: a child's key, which BindChildrenToTheirParents makes required and a cascade, as a link child's.
        owner.HasMany(declaration.Row, declaration.Navigation).WithOne().HasForeignKey(declaration.OwnerProperty);

        // The target's: never cascades. Restrict, stated as a hand-written link child states it — the same refusal as a
        // References's NoAction and the same SQL Server key — so the move from one is no migration on PostgreSQL and SQLite
        // either, whatever app-wide DeleteBehavior(…) rule there is.
        row.HasOne(declaration.Target).WithMany().HasForeignKey(declaration.TargetProperty).OnDelete(ReferencesManyRows.TargetDelete);

        return row.Metadata;
    }

    /// <summary>The set <paramref name="property" />'s row entity type in <paramref name="owner" />'s model: what <c>b.ReferencesMany(…)</c> configures.</summary>
    /// <exception cref="InvalidOperationException">The property is no set Rask has mapped in this model.</exception>
    public static (ReferencesManyDeclaration Declaration, IMutableEntityType Row) RowOf(IMutableEntityType owner, string property)
    {
        var declaration = ReferencesManyRows.Find(owner.ClrType, property)
                          ?? throw new InvalidOperationException(
                              $"'{owner.ClrType.Name}.{property}' is no ReferencesMany Rask has mapped: declare it 'public ReferencesMany<T> {property} {{ get; }} = [];' on a partial aggregate of a project Rask's generators run in.");

        return ReferencesManyRows.RowOf(owner.Model, declaration) is { } row
            ? (declaration, row)
            : throw new InvalidOperationException(
                $"'{owner.ClrType.Name}.{property}' has no table in this model: map '{declaration.Target.Name}' in the same context, and call modelBuilder.ApplyRaskConventions() before the entity's Configure — RaskDbContext does.");
    }
}
