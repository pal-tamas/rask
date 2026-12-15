using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     Says what a refusal of the database's means to the person who caused it: the delete of a row that is still
///     referenced. A value another row holds already is an <c>IUnique</c> value's, which says its own.
/// </summary>
/// <remarks>
///     <code>
/// builder.HasMany&lt;DeliveryNote&gt;().WithOne()
///     .HasForeignKey(n =&gt; n.TrailerId)
///     .OnDelete(DeleteBehavior.Restrict, "The trailer is on a delivery note and cannot be deleted.");
///
/// await Trailer.Delete(id);   // nothing else at the call site
///     </code>
///     <para>
///         A delete the database refuses because of that reference fails the way a validator's rule does — a
///         <see cref="UnprocessableContent" /> carrying the message, with ONE failure that names no field: it is about the
///         delete, not about anything on a form — rather than as the provider's <c>DbUpdateException</c>.
///     </para>
/// </remarks>
public static partial class ViolationMessageBuilderExtensions
{
    /// <summary>
    ///     Says what happens to the rows that reference a deleted one, and what a delete the database refuses
    ///     because of them fails with.
    /// </summary>
    /// <param name="relationship">The relationship.</param>
    /// <param name="deleteBehavior">What EF Core's own <c>OnDelete</c> takes.</param>
    /// <param name="message">What to tell the person whose delete was refused. Shown as written.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     EF Core's own <c>OnDelete(behavior)</c> is untouched: only a string binds here. The message is used
    ///     when the database refuses the delete, so it says something under <c>Restrict</c> and
    ///     <c>NoAction</c>; a behaviour that never refuses never shows it.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="message" /> is null, empty or white space.</exception>
    public static ReferenceCollectionBuilder OnDelete(
        this ReferenceCollectionBuilder relationship, DeleteBehavior deleteBehavior, string message)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        relationship.OnDelete(deleteBehavior).Metadata.SetAnnotation(ReferencedDelete.RelationshipAnnotation, message);
        return relationship;
    }

    /// <summary>
    ///     Says what happens to the rows that reference a deleted one, and what a delete the database refuses
    ///     because of them fails with.
    /// </summary>
    /// <typeparam name="TPrincipal">The entity that is referenced.</typeparam>
    /// <typeparam name="TDependent">The entity that references it.</typeparam>
    /// <param name="relationship">The relationship.</param>
    /// <param name="deleteBehavior">What EF Core's own <c>OnDelete</c> takes.</param>
    /// <param name="message">What to tell the person whose delete was refused. Shown as written.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     EF Core's own <c>OnDelete(behavior)</c> is untouched: only a string binds here. The message is used
    ///     when the database refuses the delete, so it says something under <c>Restrict</c> and
    ///     <c>NoAction</c>; a behaviour that never refuses never shows it.
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="message" /> is null, empty or white space.</exception>
    public static ReferenceCollectionBuilder<TPrincipal, TDependent> OnDelete<TPrincipal, TDependent>(
        this ReferenceCollectionBuilder<TPrincipal, TDependent> relationship,
        DeleteBehavior deleteBehavior,
        string message)
        where TPrincipal : class
        where TDependent : class
    {
        OnDelete((ReferenceCollectionBuilder)relationship, deleteBehavior, message);
        return relationship;
    }

    /// <summary>
    ///     Says what happens to the row that references a deleted one, and what a delete the database refuses
    ///     because of it fails with.
    /// </summary>
    /// <param name="relationship">The one-to-one relationship.</param>
    /// <param name="deleteBehavior">What EF Core's own <c>OnDelete</c> takes.</param>
    /// <param name="message">What to tell the person whose delete was refused. Shown as written.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>EF Core's own <c>OnDelete(behavior)</c> is untouched: only a string binds here.</remarks>
    /// <exception cref="ArgumentException"><paramref name="message" /> is null, empty or white space.</exception>
    public static ReferenceReferenceBuilder OnDelete(
        this ReferenceReferenceBuilder relationship, DeleteBehavior deleteBehavior, string message)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        relationship.OnDelete(deleteBehavior).Metadata.SetAnnotation(ReferencedDelete.RelationshipAnnotation, message);
        return relationship;
    }

    /// <summary>
    ///     Says what happens to the row that references a deleted one, and what a delete the database refuses
    ///     because of it fails with.
    /// </summary>
    /// <typeparam name="TEntity">The entity on one end.</typeparam>
    /// <typeparam name="TRelatedEntity">The entity on the other.</typeparam>
    /// <param name="relationship">The one-to-one relationship.</param>
    /// <param name="deleteBehavior">What EF Core's own <c>OnDelete</c> takes.</param>
    /// <param name="message">What to tell the person whose delete was refused. Shown as written.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>EF Core's own <c>OnDelete(behavior)</c> is untouched: only a string binds here.</remarks>
    /// <exception cref="ArgumentException"><paramref name="message" /> is null, empty or white space.</exception>
    public static ReferenceReferenceBuilder<TEntity, TRelatedEntity> OnDelete<TEntity, TRelatedEntity>(
        this ReferenceReferenceBuilder<TEntity, TRelatedEntity> relationship,
        DeleteBehavior deleteBehavior,
        string message)
        where TEntity : class
        where TRelatedEntity : class
    {
        OnDelete((ReferenceReferenceBuilder)relationship, deleteBehavior, message);
        return relationship;
    }
}
