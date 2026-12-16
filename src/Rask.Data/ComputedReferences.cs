using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     How each computed <see cref="References{TTarget}" /> — an expression-bodied getter,
///     <c>public References&lt;Pistol&gt; Pistol =&gt; ModifiedPistol ?? OriginalPistol;</c> — is mapped: one stored computed
///     column of the referenced aggregate's key type — <c>PistolId</c> — read through the entity's indexer as the getter
///     computes it, never written, and computed by the database from the getter's body; no relationship, since a computed
///     column is no foreign key.
/// </summary>
/// <remarks>
///     It rides on the <see cref="References{TTarget}" /> mapping: the same column name, the same indexer, the same move of
///     what the configuration wrote over the property (<c>Property(f =&gt; f.Pistol).HasColumnName(…)</c>,
///     <c>HasIndex(f =&gt; f.Pistol)</c>) onto the column, and the same query rewrite of <c>f.Pistol == pistolId</c>.
/// </remarks>
internal static class ComputedReferences
{
    /// <summary>Records one computed reference: its entity, the aggregate it names, its key type and its body.</summary>
    /// <typeparam name="TEntity">The entity declaring the getter.</typeparam>
    /// <typeparam name="TTarget">The aggregate, or the child of one, referred to.</typeparam>
    /// <typeparam name="TKey">The column's type: the aggregate's key, nullable when the getter is.</typeparam>
    /// <param name="property">The getter's name — <c>Pistol</c>.</param>
    /// <param name="optional">Whether the getter may name no row: <c>References&lt;Pistol&gt;?</c>.</param>
    /// <param name="read">Reads the getter.</param>
    /// <param name="value">The getter's body, as an expression: <c>f =&gt; f.ModifiedPistol ?? f.OriginalPistol</c>.</param>
    public static void Declare<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TKey>(
        string property,
        bool optional,
        Func<TEntity, References<TTarget>?> read,
        Expression<Func<TEntity, References<TTarget>?>> value)
        where TEntity : class
        where TTarget : class, IEntity
    {
        var keyName = property + ReferencesDeclaration.KeySuffix;
        var declaration = $"References<{typeof(TTarget).Name}>{(optional ? "?" : "")} {property} => {value.Body}";

        // What a numbering grouped by the getter reads in memory, as b.Computed's value: the members it is computed from.
        ComputedValues.Declare(typeof(TEntity), property, value);
        ReferencesKeys.Declare(new ReferencesDeclaration(
            typeof(TEntity),
            typeof(TTarget),
            typeof(TKey),
            property,
            optional,
            entity => read((TEntity)entity)?.Key ?? default(TKey),

            // The database's value, read back after a save or a load, is the getter's own: there is nothing to write.
            static (_, _) => { },
            (builder, _) => Map(builder, typeof(TKey), property, keyName, optional, new DeclaredExpression(value, declaration, NotNullAsDeclared: true)),
            value));
    }

    private static ReferenceCollectionBuilder? Map(
        EntityTypeBuilder builder,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] Type keyType,
        string property, string keyName, bool optional, DeclaredExpression value)
    {
        var key = builder.IndexerProperty(keyType, keyName);
        if (!optional && !keyType.IsValueType)
        {
            key.IsRequired();
        }

        key.Metadata.SetAnnotation(ComputedColumnConvention.Annotation, value);
        key.ValueGeneratedOnAddOrUpdate();
        ReferencesRelationships.MoveOnto(builder.Metadata, property, key.Metadata);
        builder.Ignore(property);
        return null;
    }
}
