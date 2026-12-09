using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

public static partial class ViolationMessageBuilderExtensions
{
    /// <summary>
    ///     Makes the index unique, and says what a save that violates it fails with — naming the row the value collided
    ///     with, read as its read face once the database has refused the save.
    /// </summary>
    /// <typeparam name="TEntity">The entity the index is on.</typeparam>
    /// <typeparam name="TRead">Its read face: <c>DriverRead</c> for <c>Driver</c>.</typeparam>
    /// <param name="index">The index.</param>
    /// <param name="message">The sentence about the row that holds the value already: <c>taken =&gt; $"The card is {taken.Name}'s."</c></param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <code>
    /// b.HasIndex(d =&gt; d.Card).IsUnique(taken =&gt; $"The card is already {taken.Name}'s.");
    ///     </code>
    ///     <para>
    ///         The read face generates the overload that call binds to, so the lambda's parameter is typed by itself; this one
    ///         takes an explicitly typed lambda, <c>(DriverRead taken) =&gt; …</c>.
    ///     </para>
    ///     <para>
    ///         The database still decides: nothing is read before the save. Only a violation pays for ONE read of the row by
    ///         the index's values, through the tenant in flight. When that row is not the reader's to see — another tenant's,
    ///         on an index that holds across tenants — or the read finds nothing, the failure says the strings catalog's
    ///         neutral <c>ValidationTaken</c> instead. A form's dry run and its field checks name the row the same way.
    ///     </para>
    /// </remarks>
    public static IndexBuilder<TEntity> IsUnique<TEntity, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        this IndexBuilder<TEntity> index, Func<TRead, string> message)
        where TRead : class, IReadModel
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(message);

        index.Metadata.SetAnnotation(UniqueViolation.Annotation, UniqueNaming.Message);
        index.IsUnique();
        UniqueNaming.Remember(index.Metadata, new UniqueNamer<TRead>(message));
        return index;
    }

    /// <summary>
    ///     Says what a reference set to no row of the tenant in flight is refused with — naming the id it holds.
    /// </summary>
    /// <typeparam name="TPrincipal">The entity that is referenced.</typeparam>
    /// <typeparam name="TDependent">The entity that references it.</typeparam>
    /// <typeparam name="TKey">The referenced entity's key: <c>CompanyId</c>.</typeparam>
    /// <param name="relationship">The relationship.</param>
    /// <param name="message">The sentence about the id: <c>id =&gt; $"No such company: {id}."</c></param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <code>
    /// b.Reference(t =&gt; t.Company).WhenMissing(id =&gt; $"No such company: {id}.");
    ///     </code>
    ///     The referenced aggregate's read face generates the overload that call binds to; this one takes an explicitly typed
    ///     lambda. Nothing is read for it — the id is the one the person chose — and it is said alike for a row that is not
    ///     there and another tenant's. A reference of several columns says the relationship's string, the entity's, or the
    ///     catalog's.
    /// </remarks>
    internal static ReferenceCollectionBuilder<TPrincipal, TDependent> WhenMissing<TPrincipal, TDependent, TKey>(
        this ReferenceCollectionBuilder<TPrincipal, TDependent> relationship, Func<TKey, string> message)
        where TPrincipal : class
        where TDependent : class
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentNullException.ThrowIfNull(message);

        MissingNaming.Remember(relationship.Metadata, new MissingNamer<TKey>(message));
        return relationship;
    }

    /// <summary>
    ///     Says what a reference to this entity that names no row of the tenant in flight is refused with — naming the id it
    ///     holds — for every reference that says no sentence of its own.
    /// </summary>
    /// <typeparam name="TEntity">The entity whose rows are referenced.</typeparam>
    /// <typeparam name="TKey">Its key: <c>CompanyId</c>.</typeparam>
    /// <param name="entity">The entity whose rows are referenced.</param>
    /// <param name="message">The sentence about the id: <c>id =&gt; $"No such company: {id}."</c></param>
    /// <returns>The same builder.</returns>
    internal static EntityTypeBuilder<TEntity> WhenMissing<TEntity, TKey>(this EntityTypeBuilder<TEntity> entity, Func<TKey, string> message)
        where TEntity : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(message);

        MissingNaming.Remember(typeof(TEntity), new MissingNamer<TKey>(message));
        return entity;
    }

    /// <summary>
    ///     Says what deleting a row of this entity fails with when the database refuses because rows of
    ///     <typeparamref name="TReferencing" /> still point at it — how many, and the first of them.
    /// </summary>
    /// <typeparam name="TReferencing">The entity whose rows point at this one: <c>Fueling</c>.</typeparam>
    /// <param name="entity">The entity whose rows are referenced.</param>
    /// <param name="message">The sentence about those rows: <c>refs =&gt; $"{refs.Count} fuelings point at it."</c></param>
    /// <returns>The same builder.</returns>
    /// <remarks>
    ///     <code>
    /// b.WhenReferenced&lt;Fueling&gt;(refs =&gt; $"{refs.Count} fuelings point at it (e.g. {refs.First.Number}).");
    ///     </code>
    ///     <para>
    ///         The database still decides; only a refused delete pays for the read — the count and the first row, by the
    ///         foreign key's columns, through the tenant in flight. <c>refs.First</c> is that row as
    ///         <typeparamref name="TReferencing" />'s read face, which generates it. When no row is the reader's to name,
    ///         the relationship's <c>OnDelete(behavior, "…")</c> answers, else this entity's <c>WhenReferenced("…")</c>,
    ///         else the strings catalog's neutral <c>ValidationInUse</c>. A delete refused by a reference from any other
    ///         entity says what it said before.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="message" /> is null.</exception>
    internal static EntityTypeBuilder WhenReferenced<TReferencing>(this EntityTypeBuilder entity, Func<ReferencingRows<TReferencing>, string> message)
        where TReferencing : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(message);

        ReferencingNaming.Remember(entity.Metadata.ClrType, new ReferencingNamer<TReferencing>(message));
        return entity;
    }
}
