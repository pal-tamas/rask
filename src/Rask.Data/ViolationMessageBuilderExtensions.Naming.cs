using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

public static partial class ViolationMessageBuilderExtensions
{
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
    public static ReferenceCollectionBuilder<TPrincipal, TDependent> WhenMissing<TPrincipal, TDependent, TKey>(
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
    public static EntityTypeBuilder<TEntity> WhenMissing<TEntity, TKey>(this EntityTypeBuilder<TEntity> entity, Func<TKey, string> message)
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
    public static EntityTypeBuilder WhenReferenced<TReferencing>(this EntityTypeBuilder entity, Func<ReferencingRows<TReferencing>, string> message)
        where TReferencing : class
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(message);

        ReferencingNaming.Remember(entity.Metadata.ClrType, new ReferencingNamer<TReferencing>(message));
        return entity;
    }
}
