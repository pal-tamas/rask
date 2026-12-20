using System.ComponentModel;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The unique index of each property holding a value object that says <c>Unique&lt;…&gt;</c>: the generated model declares it, and it is made once every
///     relationship and the tenant column are in the model, over what the type arguments name. Called by generated code.
/// </summary>
/// <remarks>
///     <para>
///         The key is the tenant column (<c>Unique&lt;Tenant&gt;</c>), each aggregate the row names — the parent a child is
///         held by, or a reference — then the property itself. A condition (a value object's <c>UniqueWhen&lt;T&gt;.When</c>) becomes the index's
///         filter, written for the provider as <c>HasIndex(…).Where(…)</c> writes one.
///     </para>
///     <para>
///         The index carries the property's display name, which the refusal says its sentence of, and the fields it is
///         shown under: the property and each reference — never the tenant, nor a child's parent, which no form edits.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class UniqueIndexes
{
    private const string Annotation = "Rask:UniqueDeclared";

    /// <summary>Declares the unique index of <paramref name="property" />.</summary>
    /// <param name="entity">The entity's builder.</param>
    /// <param name="property">The property holding the unique value.</param>
    /// <param name="display">Its display name — <c>[Display(Name = "Név")]</c> — or null for its name in words.</param>
    /// <param name="tenant">Whether the tenant is part of the key.</param>
    /// <param name="by">The aggregates the row names whose keys are part of it: a child's parent, a reference.</param>
    /// <param name="rows">The rows the index holds, or null for every row.</param>
    /// <param name="condition">What declares <paramref name="rows" />, for an error: <c>LiveCompany.When</c>.</param>
    /// <returns>The same builder.</returns>
    public static EntityTypeBuilder Declare(
        EntityTypeBuilder entity, string property, string? display, bool tenant, Type[] by, LambdaExpression? rows, string? condition) =>
        Declare(entity, property, display, tenant, by, rows, condition, refused: null);

    /// <summary>Declares the unique index of <paramref name="property" />, refused in the app's own words.</summary>
    /// <param name="entity">The entity's builder.</param>
    /// <param name="property">The property holding the unique value.</param>
    /// <param name="display">Its display name — <c>[Display(Name = "Név")]</c> — or null for its name in words.</param>
    /// <param name="tenant">Whether the tenant is part of the key.</param>
    /// <param name="by">The aggregates the row names whose keys are part of it: a child's parent, a reference.</param>
    /// <param name="rows">The rows the index holds, or null for every row.</param>
    /// <param name="condition">What declares <paramref name="rows" />, for an error: <c>LiveCompany.When</c>.</param>
    /// <param name="refused">
    ///     The value's <c>UniqueRefused.Refused</c>, read as each refusal is made, or null for the sentence of the [Display] names.
    /// </param>
    /// <returns>The same builder.</returns>
    public static EntityTypeBuilder Declare(
        EntityTypeBuilder entity, string property, string? display, bool tenant, Type[] by, LambdaExpression? rows, string? condition,
        Func<string>? refused) =>
        Declared(entity, property, display, tenant, by, rows, condition, refused, holder: null);

    /// <summary>
    ///     Declares the unique index of <paramref name="property" />, refused in the app's own words about the row that
    ///     already holds the value.
    /// </summary>
    /// <typeparam name="THolder">The read face of the entity holding the value.</typeparam>
    /// <param name="entity">The entity's builder.</param>
    /// <param name="property">The property holding the unique value.</param>
    /// <param name="display">Its display name — <c>[Display(Name = "Név")]</c> — or null for its name in words.</param>
    /// <param name="tenant">Whether the tenant is part of the key.</param>
    /// <param name="by">The aggregates the row names whose keys are part of it: a child's parent, a reference.</param>
    /// <param name="rows">The rows the index holds, or null for every row.</param>
    /// <param name="condition">What declares <paramref name="rows" />, for an error: <c>LiveCompany.When</c>.</param>
    /// <param name="refused">
    ///     The value's <c>UniqueRefused&lt;THolder&gt;.Refused</c>, handed the stored row's read face as each refusal is made.
    /// </param>
    /// <returns>The same builder.</returns>
    public static EntityTypeBuilder Declare<THolder>(
        EntityTypeBuilder entity, string property, string? display, bool tenant, Type[] by, LambdaExpression? rows, string? condition,
        Func<THolder, string> refused)
        where THolder : class
    {
        ArgumentNullException.ThrowIfNull(refused);
        var holder = new UniqueHolderSentence(typeof(THolder), row => refused((THolder)row));
        return Declared(entity, property, display, tenant, by, rows, condition, refused: null, holder);
    }

    private static EntityTypeBuilder Declared(
        EntityTypeBuilder entity, string property, string? display, bool tenant, Type[] by, LambdaExpression? rows, string? condition,
        Func<string>? refused, UniqueHolderSentence? holder)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentException.ThrowIfNullOrEmpty(property);
        ArgumentNullException.ThrowIfNull(by);

        var declared = entity.Metadata.FindAnnotation(Annotation)?.Value as List<UniqueDeclaration> ?? [];
        declared.RemoveAll(d => string.Equals(d.Property, property, StringComparison.Ordinal));
        declared.Add(new UniqueDeclaration(property, display ?? DisplayNames.Words(property), tenant, by, rows, condition, refused, holder));
        entity.Metadata.SetAnnotation(Annotation, declared);
        return entity;
    }

    /// <summary>Makes the declared indexes, and takes the declarations — which no migration snapshot can write — away.</summary>
    internal static void Apply(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (entityType.FindAnnotation(Annotation)?.Value is not List<UniqueDeclaration> declared)
            {
                continue;
            }

            entityType.RemoveAnnotation(Annotation);
            foreach (var unique in declared)
            {
                Make(modelBuilder, entityType, unique);
            }
        }
    }

    private static void Make(ModelBuilder modelBuilder, IMutableEntityType entityType, UniqueDeclaration unique)
    {
        var key = new List<string>();
        var fields = new List<string>();

        if (unique.Tenant)
        {
            key.Add(entityType.FindProperty(Columns.TenantId)?.Name
                    ?? throw Refused(entityType, unique, "names the tenant, but the row keeps no tenant column: it belongs to no tenant"));
        }

        foreach (var aggregate in unique.By)
        {
            var (columns, isParent, why) = RowKeys.Of(entityType, aggregate);
            if (why is not null)
            {
                throw Refused(entityType, unique, why);
            }

            key.AddRange(columns);
            if (!isParent)
            {
                fields.AddRange(columns.Select(c => BelongsToRelationships.FieldOf(entityType.FindProperty(c)!)));
            }
        }

        key.Add(unique.Property);
        fields.Add(unique.Property);

        var index = modelBuilder.Entity(entityType.ClrType).HasIndex([.. key.Distinct(StringComparer.Ordinal)]).IsUnique();
        index.HasAnnotation(UniqueViolation.Annotation, unique.Display);
        index.HasAnnotation(UniqueViolation.FieldAnnotation, string.Join(',', fields.Distinct(StringComparer.Ordinal)));
        if (unique.Sentence is { } refused)
        {
            UniqueNaming.RememberDefault(index.Metadata, refused);
        }

        if (unique.Holder is { } holder)
        {
            UniqueNaming.RememberHolder(index.Metadata, holder);
        }

        if (unique.Rows is { } rows)
        {
            index.HasAnnotation(FilteredIndexConvention.Annotation, new DeclaredExpression(rows, unique.Condition ?? rows.ToString()));
        }
    }

    private static InvalidOperationException Refused(IReadOnlyEntityType entityType, UniqueDeclaration unique, string why) =>
        new($"'{entityType.ClrType.Name}.{unique.Property}' is unique within what its type {why}.");

    private sealed record UniqueDeclaration(
        string Property, string Display, bool Tenant, Type[] By, LambdaExpression? Rows, string? Condition, Func<string>? Sentence,
        UniqueHolderSentence? Holder);
}
