using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     How each <see cref="BelongsTo{TTarget}" /> is mapped: one column of the referenced row's key type —
///     <c>VehicleId</c> — read and written through the entity's indexer, so the reference is the one place the id is held;
///     the relationship to that row's key — an aggregate's, or a child's of another aggregate — with no navigation on either side and no cascade;
///     an index over the column, unless an index or key already leads with it — whether or not the app kept EF Core's
///     <c>ForeignKeyIndexConvention</c>; and every index,
///     column name or rule the entity's configuration wrote over the reference (<c>HasIndex(f =&gt; f.Vehicle)</c>,
///     <c>Property(f =&gt; f.Vehicle).HasColumnName(…)</c>), moved onto that column.
/// </summary>
/// <remarks>
///     <para>
///         Mapped as <c>b.HasOne&lt;Vehicle&gt;().WithMany().HasForeignKey("VehicleId")</c> is, with the column the
///         hand-written <c>VehicleId</c> had — which is what makes a move from that hand-written pair to a <c>BelongsTo</c>
///         no migration. <c>b.Reference(f =&gt; f.Vehicle)</c> hands that relationship out, and its <c>OnDelete</c> wins.
///     </para>
///     <para>
///         The delete is <see cref="DeleteBehavior.NoAction" /> below an explicit one: an aggregate is its own boundary, so
///         deleting it never reaches into the rows that point at it — not in the database, which refuses the delete, and
///         not in a context tracking both, which EF Core's <c>ClientSetNull</c> would write. An app-wide <c>DeleteBehavior(…)</c>
///         rule, which runs as the model is finalized, and the entity's configuration can still say otherwise.
///     </para>
///     <para>A context that maps the entity but not the aggregate it names keeps the id as a plain column.</para>
/// </remarks>
internal static class BelongsToRelationships
{
    // The property that says whose a table is: `public BelongsTo<Tenant> Tenant { get; }`.
    private const string TenantMember = "Tenant";

    // EF Core's own annotations of a property's type, which the key column has of its own and never takes from the
    // reference's.
    private static readonly HashSet<string> TypeAnnotations = new(StringComparer.Ordinal)
    {
        "ValueConverter", "ValueConverterType", "ProviderClrType", "ValueComparer", "ValueComparerType",
        "ProviderValueComparer", "ProviderValueComparerType", "TypeMapping", "ElementType", "JsonValueReaderWriterType",
    };

    /// <summary>Records one <c>BelongsTo</c>: its entity, the aggregate it names, its key type and how its id is held.</summary>
    /// <typeparam name="TEntity">The entity declaring the reference.</typeparam>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, referred to.</typeparam>
    /// <typeparam name="TKey">The column's type: the aggregate's key, nullable when the reference is optional.</typeparam>
    /// <param name="property">The reference's name — <c>Vehicle</c>.</param>
    /// <param name="optional">Whether the reference may be empty.</param>
    /// <param name="read">Reads the reference.</param>
    /// <param name="write">Writes it, whatever its setter's access.</param>
    public static void Declare<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(
        string property,
        bool optional,
        Func<TEntity, BelongsTo<TTarget>?> read,
        Action<TEntity, BelongsTo<TTarget>?> write)
        where TEntity : class
        where TTarget : class, IEntity
    {
        var keyName = property + BelongsToDeclaration.KeySuffix;

        // A required reference never set reads as its key type's default, which EF Core can hold, never as null.
        BelongsToKeys.Declare(new BelongsToDeclaration(
            typeof(TEntity),
            typeof(TTarget),
            typeof(TKey),
            property,
            optional,
            entity => read((TEntity)entity)?.Key ?? default(TKey),
            (entity, key) => write((TEntity)entity, BelongsTo.FromKey<TTarget>(key)),
            (builder, relate) => Map<TTarget>(builder, typeof(TKey), property, keyName, optional, relate)));
    }

    /// <summary>
    ///     The field a generated form model holds <paramref name="property" /> under: a <c>BelongsTo</c>'s column
    ///     <c>VehicleId</c> is its <c>Vehicle</c>, anything else its own name.
    /// </summary>
    /// <param name="property">A property of a mapped entity.</param>
    /// <returns>The model's name for it.</returns>
    public static string FieldOf(IReadOnlyPropertyBase property)
    {
        if (BelongsToKeys.Any && property.DeclaringType is IReadOnlyEntityType)
        {
            for (var type = property.DeclaringType.ClrType; type is not null; type = type.BaseType)
            {
                if (BelongsToKeys.DeclaredBy(type).FirstOrDefault(d => string.Equals(d.KeyName, property.Name, StringComparison.Ordinal)) is { } declaration)
                {
                    return declaration.Property;
                }
            }
        }

        return property.Name;
    }

    /// <summary>Maps every <c>BelongsTo</c> of the entities <paramref name="entityTypes" /> lists.</summary>
    /// <param name="modelBuilder">The model being built.</param>
    /// <param name="entityTypes">The entity types the model holds, before the conventions added any.</param>
    public static void Apply(ModelBuilder modelBuilder, IEnumerable<IMutableEntityType> entityTypes)
    {
        if (!BelongsToKeys.Any)
        {
            return;
        }

#pragma warning disable S3267 // ClrType's trimmer annotation survives a local, not a Select projection
        foreach (var entityType in entityTypes)
        {
            var clrType = entityType.ClrType;
            foreach (var declaration in BelongsToKeys.DeclaredBy(clrType))
            {
                // The tenant's reference is the TenantId column tenancy filters and stamps, and its foreign key is tenancy's
                // own (TenantReferenceDeclaration): no second relationship unless the app configures it (Reference).
                declaration.Map(modelBuilder.Entity(clrType),
                    modelBuilder.Model.FindEntityType(declaration.Aggregate) is not null && !IsTenant(clrType, declaration.Property, declaration.Aggregate));
            }
        }
#pragma warning restore S3267
    }

    /// <summary>
    ///     The relationship of the reference <paramref name="property" />, mapped now: what <c>b.Reference(f =&gt; f.Vehicle)</c>
    ///     hands out.
    /// </summary>
    /// <param name="builder">The entity's builder.</param>
    /// <param name="property">The reference's name.</param>
    /// <returns>The relationship to the aggregate it names.</returns>
    /// <exception cref="InvalidOperationException">Rask generated nothing for the property: it is no <c>BelongsTo</c>.</exception>
    public static ReferenceCollectionBuilder Reference(EntityTypeBuilder builder, string property)
    {
        var declaration = BelongsToKeys.Find(builder.Metadata.ClrType, property)
                          ?? throw new InvalidOperationException(
                              $"'{builder.Metadata.ClrType.Name}.{property}' is no BelongsTo Rask has mapped: declare it 'public BelongsTo<T>? {property} {{ get; private set; }}' on an entity of a project Rask's generators run in.");

        if (declaration.IsComputed)
        {
            throw new InvalidOperationException(
                $"'{builder.Metadata.ClrType.Name}.{property}' is computed by its getter, and a computed column is no foreign key: there is no relationship to configure.");
        }

        // The tenant's reference too: tenancy declares its foreign key by itself, and the one an app configures here
        // (`b.Reference(c => c.Tenant).OnDelete(…)`, what `HasOne<Tenant>().WithMany().HasForeignKey(c => c.TenantId)`
        // was) is the relationship it had before, over the same column.
        return declaration.Map(builder, true)!;
    }

    /// <summary>
    ///     Settles, as the model is finalized, what the entity's configuration wrote over a reference after its column was
    ///     mapped — an index, a column name — indexes each reference's column (<see cref="IndexColumn" />), and refuses a model
    ///     whose references were never mapped at all.
    /// </summary>
    /// <param name="model">The model being finalized.</param>
    /// <exception cref="InvalidOperationException">An entity holds a <c>BelongsTo</c> the model has no column for.</exception>
    public static void Settle(IMutableModel model)
    {
        if (!BelongsToKeys.Any)
        {
            return;
        }

        foreach (var entityType in model.GetEntityTypes())
        {
            foreach (var declaration in BelongsToKeys.DeclaredBy(entityType.ClrType))
            {
                if (entityType.FindProperty(declaration.KeyName) is not { } key)
                {
                    throw new InvalidOperationException(
                        $"'{entityType.ClrType.Name}.{declaration.Property}' is a BelongsTo, and nothing mapped its column '{declaration.KeyName}': call modelBuilder.ApplyRaskConventions() at the end of OnModelCreating — RaskDbContext does.");
                }

                MoveOnto(entityType, declaration, key);
                entityType.AddIgnored(declaration.Property);
            }
        }

        // After every move: an index the configuration wrote over two references leads with its first one's column only now.
        if (model.FindAnnotation(ReadModelRegistry.Annotation) is null)
        {
            foreach (var entityType in model.GetEntityTypes())
            {
                foreach (var declaration in BelongsToKeys.DeclaredBy(entityType.ClrType))
                {
                    IndexColumn(entityType, declaration);
                }
            }
        }
    }

    /// <summary>
    ///     Gives the column of <paramref name="declaration" /> its index, unless an index or key of the table already leads
    ///     with it: EF Core's <c>ForeignKeyIndexConvention</c> makes that index, and an app that removed the convention
    ///     (<c>c.Conventions.Remove&lt;ForeignKeyIndexConvention&gt;()</c>, for the foreign keys it writes by hand) still
    ///     gets it — a reference is looked up by its column, and the move from a hand-written id to a <c>BelongsTo</c>
    ///     (RASK269) drops the <c>HasIndex</c> line it had.
    /// </summary>
    /// <remarks>
    ///     At convention strength, before the constraints are named, so the app's rule names it as it names an index the app
    ///     wrote, and an index the app wrote over the reference is this very index. Only a reference that is a foreign key:
    ///     a computed one, or one whose aggregate the context does not map, is a plain column. A read model is left alone:
    ///     the schema is the write model's.
    /// </remarks>
    private static void IndexColumn(IMutableEntityType entityType, BelongsToDeclaration declaration)
    {
        if (declaration.IsComputed || entityType.FindProperty(declaration.KeyName) is not { } key)
        {
            return;
        }

        foreach (var foreignKey in entityType.FindForeignKeys(key).Cast<IConventionForeignKey>()
                     .Where(k => !LedBy(k.DeclaringEntityType, key)).ToList())
        {
            foreignKey.DeclaringEntityType.Builder.HasIndex(foreignKey.Properties);
        }
    }

    // Whether a key or an index of the table — its own or its base type's — starts with the column, as EF Core's
    // ForeignKeyIndexConvention asks before it adds one.
    private static bool LedBy(IConventionEntityType holder, IMutableProperty column) =>
        holder.GetKeys().Any(k => ReferenceEquals(k.Properties[0], column)) ||
        holder.GetIndexes().Any(i => i.Properties.Count > 0 && ReferenceEquals(i.Properties[0], column));

    private static ReferenceCollectionBuilder? Map<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(
        EntityTypeBuilder builder,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] Type keyType,
        string property, string keyName, bool optional, bool relate)
        where TTarget : class, IEntity
    {
        var entityType = builder.Metadata;
        var key = builder.IndexerProperty(keyType, keyName);
        if (!optional && (!keyType.IsValueType || Nullable.GetUnderlyingType(keyType) is not null))
        {
            key.IsRequired();
        }

        MoveOnto(entityType, property, key.Metadata);
        builder.Ignore(property);

        if (!relate)
        {
            return null;
        }

        // A reference holds the named row back: an aggregate's delete never reaches across its boundary.
        var relationship = builder.HasOne(typeof(TTarget)).WithMany().HasForeignKey(keyName);
        ((IConventionForeignKey)relationship.Metadata).SetDeleteBehavior(DeleteBehavior.NoAction, fromDataAnnotation: true);
        return relationship;
    }

    // Whether the reference is the one that says whose the table is: named Tenant, naming the tenant the build registered.
    private static bool IsTenant(Type entity, string property, Type target) =>
        string.Equals(property, TenantMember, StringComparison.Ordinal) && ConventionRegistry.TenantOf(entity) == target;

    private static void MoveOnto(IMutableEntityType entityType, BelongsToDeclaration declaration, IMutableProperty key) =>
        MoveOnto(entityType, declaration.Property, key);

    // The reference as the configuration wrote it — Property(f => f.Vehicle).HasColumnName(…), HasIndex(f => f.Vehicle),
    // an exclusive range keyed by f.Vehicle — onto its column: the property goes, its column name and indexes stay.
    internal static void MoveOnto(IMutableEntityType entityType, string property, IMutableProperty key)
    {
        NoOverlapDeclaration.Rename(entityType, property, key.Name);

        if (entityType.FindDeclaredProperty(property) is not { } written)
        {
            return;
        }

        // What the configuration stated, not what a convention made of the reference's name; through the builder, so a
        // stated name is one Rask's naming conventions leave as it is.
        foreach (var annotation in written.GetAnnotations().OfType<IConventionAnnotation>()
                     .Where(static a => !TypeAnnotations.Contains(a.Name) && a.GetConfigurationSource() != ConfigurationSource.Convention)
                     .ToList())
        {
            ((IConventionProperty)key).Builder.HasAnnotation(annotation.Name, annotation.Value, fromDataAnnotation: true);
        }

        foreach (var index in written.GetContainingIndexes().ToList())
        {
            var holder = index.DeclaringEntityType;
            var properties = index.Properties.Select(p => p == written ? key : p).ToList();
            // What the configuration stated only: a provider's convention made the rest of the reference's own column (SQL
            // Server's `[Vehicle] IS NOT NULL` filter of a unique index), and makes it anew of the key column.
            var annotations = index.GetAnnotations().OfType<IConventionAnnotation>()
                .Where(static a => a.GetConfigurationSource() != ConfigurationSource.Convention).ToList();
            var filter = index.FindAnnotation(RelationalAnnotationNames.Filter)?.Value as string;
            var unique = index.IsUnique;
            var descending = index.IsDescending;
            var name = index.Name;

            holder.RemoveIndex(index);

            // The relationship's own index over the column is the same index: it takes what was written over the reference.
            var moved = name is null
                ? holder.FindIndex(properties) ?? holder.AddIndex(properties)
                : holder.FindIndex(name) ?? holder.AddIndex(properties, name);
            moved.IsUnique = unique || moved.IsUnique;
            moved.IsDescending = descending;
            foreach (var annotation in annotations)
            {
                ((IConventionIndex)moved).Builder.HasAnnotation(annotation.Name, annotation.Value, fromDataAnnotation: true);
            }

            // A convention's filter no convention made anew: the same filter, over the key column.
            if (filter is not null && moved.FindAnnotation(RelationalAnnotationNames.Filter) is null)
            {
                moved.SetAnnotation(RelationalAnnotationNames.Filter,
                    filter.Replace("[" + written.GetColumnName() + "]", "[" + key.GetColumnName() + "]", StringComparison.Ordinal)
                        .Replace("\"" + written.GetColumnName() + "\"", "\"" + key.GetColumnName() + "\"", StringComparison.Ordinal));
            }
        }

        entityType.RemoveProperty(written);
    }
}
