using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Rask.Generators.Shared;

namespace Rask.Data;

/// <summary>
///     How each <see cref="BelongsToMany{TTarget}" /> is mapped: a table of the two ids — <c>mast_lamps(mast_id, lamp_id)</c>,
///     keyed by both, named as a class <c>MastLamp</c> of them would be — whose rows are the owner's, loaded, saved and deleted with it, and whose reference to the other side is a
///     <see cref="BelongsTo{TTarget}" />'s: no navigation, no cascade, an index of its own.
/// </summary>
internal static class BelongsToLinks
{
    /// <summary>The id of the aggregate that refers, in the model of a link's row.</summary>
    public const string Owner = "OwnerId";

    /// <summary>The id referred to.</summary>
    public const string Target = "TargetId";

    /// <summary>The id of its own a row of an app's table keeps.</summary>
    public const string RowId = "RowId";

    /// <summary>The annotation of a row's own id: whether it is of the type its owner's is, and so stored as that one.</summary>
    public const string RowIdAsOwners = "Rask:RowIdAsOwners";

    private static readonly ConcurrentDictionary<(Type Entity, string Property), Declaration> Declared = new();

    /// <summary>Records one <c>BelongsToMany</c>: its entity, the rows it names and their key type.</summary>
    public static void Declare<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(string property)
        where TEntity : class
        where TTarget : class, IEntity =>
        Declared[(typeof(TEntity), property)] = new Declaration(
            typeof(TEntity), typeof(ReferenceTo<TTarget>), property,
            static (model, name) => Map<TEntity, TTarget, TKey>(model, name));

    /// <summary>What <c>b.Reference(m =&gt; m.Lamps)</c> hands out: the link, mapped now.</summary>
    public static ReferencesBuilder<TEntity, TTarget> Of<TEntity, [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(EntityTypeBuilder<TEntity> owner, string property)
        where TEntity : class
        where TTarget : class, IEntity =>
        Declared.TryGetValue((typeof(TEntity), property), out var declaration)
            ? (ReferencesBuilder<TEntity, TTarget>)declaration.MapIn(ModelOf(owner), property)
            : throw new InvalidOperationException(
                $"'{typeof(TEntity).Name}.{property}' is no BelongsToMany Rask has mapped: declare it 'public BelongsToMany<{typeof(TTarget).Name}> {property} {{ get; }} = [];' on an entity of a project Rask's generators run in.");

    /// <summary>Maps every one the entities of <paramref name="entityTypes" /> declare.</summary>
    public static void Apply(ModelBuilder modelBuilder, IEnumerable<IMutableEntityType> entityTypes)
    {
#pragma warning disable S3267 // ClrType's trimmer annotation survives a local, not a Select projection
        foreach (var entityType in entityTypes)
        {
            var clrType = entityType.ClrType;
            foreach (var declaration in Declared.Values.Where(d => d.Entity == clrType).OrderBy(static d => d.Property, StringComparer.Ordinal))
            {
                declaration.MapIn(modelBuilder, declaration.Property);
            }
        }
#pragma warning restore S3267
    }

    /// <summary>
    ///     Says the rows of a <see cref="BelongsToMany{TTarget}" /> are types several tables share, before EF Core's conventions find
    ///     them on an entity and make one table of them all.
    /// </summary>
    public static void Share(ModelBuilder modelBuilder)
    {
#pragma warning disable S3267 // Row's trimmer annotation survives a local, not a Select projection
        foreach (var declaration in Declared.Values)
        {
            var row = declaration.Row;
            if (!modelBuilder.Model.IsShared(row))
            {
                modelBuilder.Model.AddShared(row);
            }
        }
#pragma warning restore S3267
    }

    private static ReferencesBuilder<TEntity, TTarget> Map<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(ModelBuilder model, string property)
        where TEntity : class
        where TTarget : class, IEntity
    {
        var owner = model.Entity<TEntity>();
        var name = typeof(TEntity).Name + property;
        if (model.Model.FindEntityType(name) is { } mapped)
        {
            return new ReferencesBuilder<TEntity, TTarget>(model, mapped);
        }

        var row = model.SharedTypeEntity<ReferenceTo<TTarget>>(name);
        row.Ignore(static r => r.Key).Ignore(static r => r.Target);
        DeclaredColumn.As(row.IndexerProperty(owner.Metadata.FindPrimaryKey()!.Properties.Single().ClrType, Owner), typeof(TEntity).Name + "Id");

        // An aggregate that refers to others of its own kind names them as the property does.
        DeclaredColumn.As(row.IndexerProperty<TKey>(Target), (typeof(TEntity) == typeof(TTarget) ? FormListName.Singular(property) : typeof(TTarget).Name) + "Id");
        row.HasKey(Owner, Target);
        owner.HasMany(name, property).WithOne().HasForeignKey(Owner).IsRequired();
        if (model.Model.FindEntityType(typeof(TTarget)) is not null)
        {
            var reference = row.HasOne(typeof(TTarget)).WithMany().HasForeignKey(Target).IsRequired();
            ((IConventionForeignKey)reference.Metadata).SetDeleteBehavior(DeleteBehavior.NoAction, fromDataAnnotation: true);
            row.HasIndex(Target);
        }

        return new ReferencesBuilder<TEntity, TTarget>(model, row.Metadata);
    }

    /// <summary>
    ///     Maps <paramref name="link" /> on the read faces: the rows referred to and those that refer, joined over the table the write
    ///     model keeps the ids in — its name, its columns and how they are stored.
    /// </summary>
    public static void Read(ModelBuilder modelBuilder, ReadEntityMapping owner, ReadLinkMapping link, IModel? writeModel)
    {
        var name = owner.WriteType.Name + link.Collection;
        var written = writeModel?.FindEntityType(name);
        modelBuilder.Entity(owner.ReadType)
            .HasMany(link.TargetReadType, link.Collection)
            .WithMany(link.Inverse)
            .UsingEntity(
                name,
                typeof(Dictionary<string, object>),
                row => row.HasOne(link.TargetReadType).WithMany().HasForeignKey(Target).OnDelete(DeleteBehavior.NoAction),
                row => row.HasOne(owner.ReadType).WithMany().HasForeignKey(Owner).OnDelete(DeleteBehavior.NoAction),
                row =>
                {
                    row.HasKey(Owner, Target);
                    row.ToTable(written?.GetTableName() ?? name, written?.GetSchema());
                    if (written is null)
                    {
                        return;
                    }

                    var store = StoreObjectIdentifier.Create(written, StoreObjectType.Table);
                    foreach (var column in (string[])[Owner, Target])
                    {
                        ReadColumnMirror.Copy(row.Metadata.FindProperty(column)!, written.FindProperty(column)!, store, column, holdsNull: false);
                    }
                });
    }

    /// <summary>
    ///     Takes out the links of an aggregate a context ignored after they were mapped — <c>modelBuilder.Ignore&lt;Mast&gt;()</c>: they have
    ///     no class it could ignore beside it.
    /// </summary>
    internal static void DropOrphans(IConventionModel model)
    {
        foreach (var row in model.GetEntityTypes()
                     .Where(static t => typeof(ISharedRow).IsAssignableFrom(t.ClrType) && !t.GetForeignKeys().Any(static key => key.PrincipalToDependent is not null))
                     .Cast<IMutableEntityType>()
                     .ToList())
        {
            foreach (var key in row.GetForeignKeys().ToList())
            {
                row.RemoveForeignKey(key);
            }

            row.Model.RemoveEntityType(row);
        }
    }

    /// <summary>
    ///     Stores the id a row keeps as its owner's is stored, once the app has said how that is: an app that keeps its ids as text keeps
    ///     every one of them so. A uuid is read and written as the text it is there, and as a uuid where the column is one.
    /// </summary>
    /// <param name="model">The model being finalized.</param>
    /// <param name="typeMappings">What the provider stores a type as.</param>
    internal static void StoreRowIds(IConventionModel model, IRelationalTypeMappingSource typeMappings)
    {
        foreach (var row in model.GetEntityTypes().Where(static t => typeof(ISharedRow).IsAssignableFrom(t.ClrType)))
        {
            // The annotation never stays: a migration's snapshot has no use for it.
            if (row.FindProperty(RowId) is not { } id || id.RemoveAnnotation(RowIdAsOwners) is not { Value: bool asOwners })
            {
                continue;
            }

            if (asOwners && row.FindProperty(Owner)?.FindFirstPrincipal() is { } owner)
            {
                id.Builder.HasColumnType(owner.GetColumnType());
                id.Builder.HasMaxLength(owner.GetMaxLength());
                id.Builder.IsUnicode(owner.IsUnicode());
            }

            if (id.ClrType == typeof(string) && !IsText(id.GetColumnType() ?? typeMappings.FindMapping(typeof(Guid))?.StoreType, typeMappings))
            {
                id.Builder.HasConversion(new StringToGuidConverter());
            }
        }
    }

    /// <summary>Whether <paramref name="property" /> is the id of its own a link's row keeps.</summary>
    internal static bool IsRowId(IReadOnlyProperty property) =>
        typeof(ISharedRow).IsAssignableFrom(property.DeclaringType.ClrType) && string.Equals(property.Name, RowId, StringComparison.Ordinal);

    private static bool IsText(string? storeType, IRelationalTypeMappingSource typeMappings) =>
        storeType is not null && typeMappings.FindMapping(storeType)?.ClrType == typeof(string);

    /// <summary>The class a table of links is named after, as if it had one: <c>MastLamp</c> for the <c>Lamps</c> of a <c>Mast</c>.</summary>
    internal static string ClassOf(IReadOnlyEntityType row) =>
        ListOf(row) is { } list
            ? list.DeclaringEntityType.ClrType.Name + FormListName.Singular(list.Name)
            : row.ShortName();

    /// <summary>The list whose rows <paramref name="row" /> is the type of: the <c>Lamps</c> of a <c>Mast</c>.</summary>
    internal static IReadOnlyNavigation? ListOf(IReadOnlyEntityType row) =>
        row.GetForeignKeys().Select(static key => key.PrincipalToDependent).OfType<IReadOnlyNavigation>().FirstOrDefault();

    // The builder of the model an entity's builder is part of, for the table of another entity type.
#pragma warning disable EF1001 // no public way from an entity's builder to its model's
    private static ModelBuilder ModelOf(EntityTypeBuilder owner) => new(owner.Metadata.Model);
#pragma warning restore EF1001

    /// <summary>One <c>BelongsToMany</c> as an entity declares it.</summary>
    private sealed record Declaration(Type Entity, [property: DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.Interfaces)] Type Row, string Property, Func<ModelBuilder, string, object> MapIn);
}
