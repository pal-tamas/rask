using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     Says what a refusal of the database's means to the person who caused it: the delete of a row that is still
///     referenced, and a row a unique index kept as EF Core's own already holds. A value another row holds already is a
///     <c>Unique</c> value's, which says its own.
/// </summary>
/// <remarks>
///     <code>
/// builder.HasMany&lt;Order&gt;().WithOne()
///     .HasForeignKey(o =&gt; o.CourierId)
///     .OnDelete(DeleteBehavior.Restrict, "The courier still has an order and cannot be deleted.");
///
/// await Courier.Delete(id);   // nothing else at the call site
///     </code>
///     <para>
///         A delete the database refuses because of that reference fails as <see cref="InUse" /> — a <see cref="Conflict" />,
///         HTTP's <c>409</c> — carrying the message, with ONE failure that names no field: it is about the delete, not about
///         anything on a form. It is not the provider's <c>DbUpdateException</c>, which names tables and constraints.
///     </para>
///     <para>
///         The message may be given on the relationship from either end (<c>HasMany</c> or <c>HasOne</c>) and on a one-to-one.
///         Only a refused delete is translated. Without a message the refusal says the two types' names.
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

    /// <summary>
    ///     What a save that breaks this unique index is refused with — an index no <c>Unique</c> value says, kept as EF Core's
    ///     own: several values of the row, a one-to-one reference.
    /// </summary>
    /// <param name="index">The unique index: <c>b.HasIndex(…).IsUnique()</c>.</param>
    /// <param name="message">
    ///     The app's own sentence, in the app's language: <c>.Refused(FuelingTexts.AlreadyRecorded)</c>. Shown as written —
    ///     a sentence that follows the reader's language is the <see cref="Refused(IndexBuilder, Func{string})" /> overload's.
    /// </param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <code>
    /// b.HasIndex(f =&gt; new { f.Number, f.DriverChip, f.Moment }).IsUnique().Refused(FuelingTexts.AlreadyRecorded);
    ///     </code>
    ///     <para>
    ///         The refusal is the one any unique rule makes: an <see cref="UnprocessableContent" /> under each field of the
    ///         index, the tenant aside, asked as a form's field is left and refused again by the database on the save.
    ///         Without <c>Refused</c> the index says the catalog's sentence of the fields' display names
    ///         (<c>[Display(Name = …)]</c>, <c>[DisplayName]</c>): "A vehicle with this plate, name already exists."
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="message" /> is null, empty or white space.</exception>
    public static IndexBuilder Refused(this IndexBuilder index, string message)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        index.Metadata.SetAnnotation(UniqueViolation.MessageAnnotation, message);
        return index;
    }

    /// <summary>What a save that breaks this unique index is refused with.</summary>
    /// <typeparam name="TEntity">The entity the index is on.</typeparam>
    /// <param name="index">The unique index: <c>b.HasIndex(…).IsUnique()</c>.</param>
    /// <param name="message">The app's own sentence, shown as written.</param>
    /// <returns>The same builder.</returns>
    /// <inheritdoc cref="Refused(IndexBuilder, string)" path="/remarks" />
    /// <exception cref="ArgumentException"><paramref name="message" /> is null, empty or white space.</exception>
    public static IndexBuilder<TEntity> Refused<TEntity>(this IndexBuilder<TEntity> index, string message)
    {
        Refused((IndexBuilder)index, message);
        return index;
    }

    /// <summary>
    ///     What a save that breaks this unique index is refused with, asked each time it is refused — so it is said in the
    ///     reader's culture: <c>.Refused(() =&gt; Strings.Fuelings.AlreadyRecorded)</c>.
    /// </summary>
    /// <param name="index">The unique index: <c>b.HasIndex(…).IsUnique()</c>.</param>
    /// <param name="message">Reads the sentence, through the app's strings catalog, as the refusal is made.</param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     Kept beside the model rather than in it, as a filter's C# is: a delegate is no value a migration's snapshot can
    ///     write, so the model — and the migrations made from it — are the same as with no sentence at all.
    /// </remarks>
    public static IndexBuilder Refused(this IndexBuilder index, Func<string> message)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(message);

        UniqueNaming.RememberDefault(index.Metadata, message);
        return index;
    }

    /// <summary>What a save that breaks this unique index is refused with, asked each time it is refused.</summary>
    /// <typeparam name="TEntity">The entity the index is on.</typeparam>
    /// <param name="index">The unique index: <c>b.HasIndex(…).IsUnique()</c>.</param>
    /// <param name="message">Reads the sentence, through the app's strings catalog, as the refusal is made.</param>
    /// <returns>The same builder.</returns>
    /// <inheritdoc cref="Refused(IndexBuilder, Func{string})" path="/remarks" />
    public static IndexBuilder<TEntity> Refused<TEntity>(this IndexBuilder<TEntity> index, Func<string> message)
    {
        Refused((IndexBuilder)index, message);
        return index;
    }
}
