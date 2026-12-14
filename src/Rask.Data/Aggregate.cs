using System.Runtime.CompilerServices;
using Rask.Cqrs;

namespace Rask.Data;

/// <summary>
/// The root of a consistency boundary: the one entity outside code loads, changes and saves, together with
/// everything it holds.
/// </summary>
/// <remarks>
/// <para>
/// Only an aggregate is read and written off its type — <c>Product.Where(…)</c>,
/// <c>Product.Create(…)</c> — and only an aggregate gets the generated entries. What it holds is part
/// of it: a property of another composite type is a value object, stored as columns on the aggregate's row.
/// </para>
/// <para>
/// A table carries only what the class says, read like a sentence: <see cref="IHasTimestamps" /> (or
/// <see cref="IHasCreatedAt" /> / <see cref="IHasUpdatedAt" />), <see cref="IVersioned" />, <see cref="ISoftDeletes" />,
/// <see cref="IBelongsTo{TTenant}" />, <see cref="IBroadcasts" />. What it may be asked is what it declares: a public
/// <c>Update(…)</c> gets <c>X.Update(id, version, …)</c>, and a public <c>Delete()</c> — <c>public new void Delete() =&gt;
/// base.Delete();</c> — gets <c>X.Delete(id)</c> and an editor's Delete. Without one it is never deleted. Every aggregate has a domain-events buffer that the
/// <see cref="DomainEventInterceptor"/> publishes after the change commits.
/// </para>
/// <example>
/// <code>
/// public sealed class Product : Aggregate&lt;Guid&gt;, IHasTimestamps, IVersioned
/// {
///     private Product() { }
///
///     public new void Delete() =&gt; base.Delete();   // it may be deleted: X.Delete(id), the editor's Delete
///
///     public string Name { get; private set; } = "";
///     public Money Price { get; private set; } = new(0m, "EUR");   // value object: Price_Amount, Price_Currency
/// }
/// </code>
/// </example>
/// </remarks>
/// <typeparam name="TId">The key type (e.g. <see cref="Guid"/>, <see cref="int"/>, a strongly-typed id).</typeparam>
public abstract class Aggregate<TId> : Entity<TId>, IAggregate, IHasDomainEvents, IStoredAggregate, IAttemptState, IProjectionCarrier
{
    // Made on the first Raise: a row that is only read never raises one, and a queue or a list page reads thousands.
    private List<IEvent>? _domainEvents;

    // False while only code has held it: see IStoredAggregate.
    private bool _stored;

    // Set by Delete(): the next Save() deletes it rather than writing it.
    private bool _deleteMarked;

    /// <summary>
    /// The optimistic-concurrency token: bumped on every save of the aggregate, and compared on the next one, so
    /// a save built from a stale copy is refused — "someone else changed this", a failure about the whole form.
    /// </summary>
#pragma warning disable S1144 // EF materializes and bumps the column through the setter
    public int Version { get; private set; }
#pragma warning restore S1144

    /// <summary>
    /// When the aggregate was deleted — a <see cref="Rask.Values.Timestamp" />, stored as the UTC instant — or <c>null</c>. A delete stamps this instead of removing the row,
    /// and a global query filter hides it from every read; a test's <c>X.IgnoreQueryFilters()</c> lists it again.
    /// </summary>
#pragma warning disable S1144 // EF materializes the column through the setter; SoftDeleteInterceptor stamps it
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public Rask.Values.Timestamp? DeletedAt { get; private set; }
#pragma warning restore S1144

    /// <inheritdoc/>
    public IReadOnlyList<IEvent> DomainEvents => _domainEvents ?? (IReadOnlyList<IEvent>)[];

    /// <summary>Records a domain event to be published after the aggregate's change commits.</summary>
    protected void Raise(IEvent domainEvent)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        (_domainEvents ??= []).Add(domainEvent);
    }

    /// <summary>
    /// Marks this aggregate deleted: its next <c>Save()</c> deletes it — its <c>DeletionRules()</c> asked then — a stamp of
    /// <see cref="DeletedAt" /> when it says <see cref="ISoftDeletes" />, its row and its children otherwise.
    /// </summary>
    /// <remarks>
    /// An aggregate opts into deletion by making it public — <c>public new void Delete() =&gt; base.Delete();</c> — and only
    /// then gets <c>X.Delete(id)</c> and an editor's Delete, each of which calls that public <c>Delete()</c> first. A
    /// <c>Delete()</c> of its own may check or record something before it calls this one.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Its assembly is given read faces only, so it has no generated writes.</exception>
    protected void Delete()
    {
        ReadFacesOnlyWrites.Refuse(this, "Delete()");
        _deleteMarked = true;
    }

    /// <inheritdoc/>
    public void ClearDomainEvents() => _domainEvents?.Clear();

    bool IStoredAggregate.IsStored => _stored;

    void IStoredAggregate.MarkStored() => _stored = true;

    bool IStoredAggregate.DeleteMarked => _deleteMarked;

    AttemptState IAttemptState.Before() => new(_stored, Version);

    void IAttemptState.Restore(AttemptState before) => (_stored, Version) = (before.Stored, before.Version);

    void IAttemptState.PutBack(IReadOnlyList<IEvent> events) => (_domainEvents ??= []).InsertRange(0, events);

    void IProjectionCarrier.Raise(IEvent projected) => Raise(projected);

    void IProjectionCarrier.Withdraw(Predicate<IEvent> projected) => _domainEvents?.RemoveAll(projected);
}
