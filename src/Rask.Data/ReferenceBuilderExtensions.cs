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
    ///     Without it a reference is mapped anyway, refusing the delete of a row still named (<c>NoAction</c>). Its column
    ///     is the reference's own to configure — <c>b.Property(f =&gt; f.Vehicle).HasColumnName("vehicle")</c> — and so are
    ///     its indexes: <c>b.HasIndex(f =&gt; new { f.Pump, f.Vehicle })</c>.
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
    /// <param name="reference">The reference: <c>f =&gt; f.Pump</c>.</param>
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
