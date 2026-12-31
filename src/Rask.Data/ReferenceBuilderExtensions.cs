using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>Configures the relationship a <see cref="BelongsTo{TTarget}" /> stands for.</summary>
public static class ReferenceBuilderExtensions
{
    /// <summary>
    ///     The relationship <paramref name="reference" /> stands for, to say what it does when the row it names is deleted:
    ///     <c>b.Reference(f =&gt; f.Vehicle).OnDelete(DeleteBehavior.SetNull)</c>, or with the sentence a refused delete
    ///     fails with: <c>.OnDelete(DeleteBehavior.NoAction, Texts.VehicleInUse)</c>.
    /// </summary>
    /// <typeparam name="TEntity">The entity holding the reference.</typeparam>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, it names.</typeparam>
    /// <param name="builder">The entity's builder.</param>
    /// <param name="reference">The reference: <c>f =&gt; f.Vehicle</c>.</param>
    /// <returns>The relationship, with no navigation on either side.</returns>
    /// <remarks>
    ///     Without it a reference is mapped anyway, refusing the delete of a row still named (<c>NoAction</c>) — a nullable one
    ///     too, unless it says <see cref="ClearsOnDelete{TTarget, TEntity}" />. Its column
    ///     is the reference's own to configure — <c>b.Property(f =&gt; f.Vehicle).HasColumnName("vehicle")</c> — and so are
    ///     its indexes: <c>b.HasIndex(f =&gt; new { f.Stand, f.Vehicle })</c>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The property is no <c>BelongsTo</c> Rask generated anything for.</exception>
    public static ReferenceCollectionBuilder<TTarget, TEntity> Reference<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(
        this EntityTypeBuilder<TEntity> builder, Expression<Func<TEntity, BelongsTo<TTarget>?>> reference)
        where TEntity : class
        where TTarget : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(reference);
        return Relationship<TEntity, TTarget>(builder, NameOf(reference.Body));
    }

    /// <summary>
    ///     The relationship the required <paramref name="reference" /> stands for: see
    ///     <see cref="Reference{TEntity, TTarget}(EntityTypeBuilder{TEntity}, Expression{Func{TEntity, BelongsTo{TTarget}?}})" />.
    /// </summary>
    /// <typeparam name="TEntity">The entity holding the reference.</typeparam>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, it names.</typeparam>
    /// <param name="builder">The entity's builder.</param>
    /// <param name="reference">The reference: <c>f =&gt; f.Stand</c>.</param>
    /// <returns>The relationship, with no navigation on either side.</returns>
    /// <exception cref="InvalidOperationException">The property is no <c>BelongsTo</c> Rask generated anything for.</exception>
    public static ReferenceCollectionBuilder<TTarget, TEntity> Reference<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(
        this EntityTypeBuilder<TEntity> builder, Expression<Func<TEntity, BelongsTo<TTarget>>> reference)
        where TEntity : class
        where TTarget : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(reference);
        return Relationship<TEntity, TTarget>(builder, NameOf(reference.Body));
    }

    /// <summary>The table of the references a <see cref="BelongsToMany{TTarget}" /> holds: <c>b.Reference(m =&gt; m.Lamps).Unique("…")</c>.</summary>
    /// <typeparam name="TEntity">The aggregate that refers.</typeparam>
    /// <typeparam name="TTarget">What it refers to.</typeparam>
    /// <param name="builder">The aggregate's builder.</param>
    /// <param name="references">The property: <c>m =&gt; m.Lamps</c>.</param>
    /// <returns>What is configured of the table.</returns>
    public static ReferencesBuilder<TEntity, TTarget> Reference<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(
        this EntityTypeBuilder<TEntity> builder, Expression<Func<TEntity, BelongsToMany<TTarget>>> references)
        where TEntity : class
        where TTarget : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(references);
        return BelongsToLinks.Of<TEntity, TTarget>(builder, NameOf(references.Body is UnaryExpression { NodeType: ExpressionType.Convert } cast ? cast.Operand : references.Body));
    }

    /// <summary>
    ///     Clears the reference when the row it names is deleted, rather than refusing the delete:
    ///     <c>b.Reference(o =&gt; o.Courier).ClearsOnDelete()</c>. Deleting the courier sets <c>Courier</c> to null on every
    ///     order that names it, in the same save, and each order raises its <c>OrderUpdated</c> — its rules asked, its
    ///     <c>Version</c> moved — as an update of its own would.
    /// </summary>
    /// <typeparam name="TTarget">The aggregate, or the entity inside another aggregate, the reference names.</typeparam>
    /// <typeparam name="TEntity">The entity holding the reference.</typeparam>
    /// <param name="relationship">The relationship <c>b.Reference(o =&gt; o.Courier)</c> handed out.</param>
    /// <returns>The same relationship.</returns>
    /// <remarks>
    ///     Only for a reference that may be empty (<c>BelongsTo&lt;Courier&gt;?</c>); on a required one it is the error
    ///     RASK363. The database key stays <c>NoAction</c> — no migration — so a row the save did not clear, one of another
    ///     tenant or one written meanwhile, still refuses the delete. Without it, a delete of a row still named is refused
    ///     with the sentence naming who uses it. The delete's permission covers the cleared references: clearing does not
    ///     ask the referencing aggregate's own <c>[Authorize]</c>. Only a delete clears: archiving a row clears nothing.
    ///     <c>ExecuteDelete</c> of the type the reference names is refused, since one statement raises no event per row:
    ///     delete each through its own <c>Delete(id)</c>.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The reference cannot be empty.</exception>
    public static ReferenceCollectionBuilder<TTarget, TEntity> ClearsOnDelete<TTarget, TEntity>(
        this ReferenceCollectionBuilder<TTarget, TEntity> relationship)
        where TTarget : class
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(relationship);
        var key = relationship.Metadata;
        if (key.IsRequired || key.Properties.Any(static p => !p.IsNullable))
        {
            throw new InvalidOperationException(
                $"'{key.DeclaringEntityType.ClrType.Name}.{string.Join(", ", key.Properties.Select(static p => p.Name))}' cannot be empty, " +
                "so a delete has nothing to clear it to (RASK363): declare the reference BelongsTo<T>?, or drop ClearsOnDelete() " +
                "and let the delete be refused while it is named.");
        }

        key.SetAnnotation(ReferenceClearing.Annotation, true);
        return relationship;
    }

    private static ReferenceCollectionBuilder<TTarget, TEntity> Relationship<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(EntityTypeBuilder<TEntity> builder, string property)
        where TEntity : class
        where TTarget : class, IEntity
    {
        var mapped = BelongsToRelationships.Reference(builder, property);
        return builder.HasOne<TTarget>().WithMany().HasForeignKey(mapped.Metadata.Properties.Select(static p => p.Name).ToArray());
    }

    private static string NameOf(Expression body) =>
        body is MemberExpression { Expression: ParameterExpression } member
            ? member.Member.Name
            : throw new ArgumentException("A reference is named by the entity's own property: f => f.Vehicle.", nameof(body));
}
