using System.Linq.Expressions;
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
/// <see cref="IHasCreatedAt" /> / <see cref="IHasUpdatedAt" />), <see cref="IVersioned" />, <see cref="IUpdatable" />,
/// <see cref="IDeletable" /> or <see cref="ISoftDeletes" />, <see cref="IBelongsTo{TTenant}" />,
/// <see cref="IBroadcasts" />. Every aggregate has a domain-events buffer that the
/// <see cref="DomainEventInterceptor"/> publishes after the change commits.
/// </para>
/// <example>
/// <code>
/// public sealed class Product : Aggregate&lt;Guid&gt;, IHasTimestamps, IVersioned, IUpdatable, IDeletable
/// {
///     private Product() { }
///
///     public string Name { get; private set; } = "";
///     public Money Price { get; private set; } = new(0m, "EUR");   // value object: Price_Amount, Price_Currency
/// }
/// </code>
/// </example>
/// </remarks>
/// <typeparam name="TId">The key type (e.g. <see cref="Guid"/>, <see cref="int"/>, a strongly-typed id).</typeparam>
public abstract class Aggregate<TId> : Entity<TId>, IAggregate, IHasDomainEvents, IStoredAggregate, IAttemptState, IProjectionCarrier, IDeletionRuled, IRuledAggregate
{
    // Made on the first Raise: a row that is only read never raises one, and a queue or a list page reads thousands.
    private List<IEvent>? _domainEvents;

    // False while only code has held it: see IStoredAggregate.
    private bool _stored;

    // Set by x.Delete(): the next Save() deletes it rather than writing it.
    private bool _deleteMarked;

    /// <summary>Initializes the base, and points each <c>HasMany</c> of another aggregate's rows at the rows that name this one.</summary>
    /// <remarks>The aggregate's own initializers have run by now: a <c>HasMany</c> declared <c>{ get; } = [];</c> is there to bind.</remarks>
    protected Aggregate() => DeclaredDependents.Bind(this);

    /// <summary>
    /// The optimistic-concurrency token: bumped on every save of the aggregate, and compared on the next one, so
    /// a save built from a stale copy is refused — "someone else changed this", a failure about the whole form.
    /// </summary>
#pragma warning disable S1144 // EF materializes and bumps the column through the setter
    public int Version { get; private set; }
#pragma warning restore S1144

    /// <summary>
    /// When the aggregate was deleted — a <see cref="Rask.Values.Timestamp" />, stored as the UTC instant — or <c>null</c>. A delete stamps this instead of removing the row,
    /// and a global query filter hides it from every read; <c>IgnoreQueryFilters()</c> lists it again.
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

    /// <inheritdoc/>
    public void ClearDomainEvents() => _domainEvents?.Clear();

    /// <summary>
    ///     Whether the aggregate may go, asked by every delete — <c>X.Delete(id, version)</c>, <c>x.Delete()</c> and the
    ///     <c>Save()</c> after it, and an editor's Delete before it asks: every problem at once, as <c>Rules()</c> tells
    ///     them, and async as they are. A row that still points at it is the store's to refuse
    ///     (<c>WhenReferenced("…")</c> in <c>Configure</c>).
    /// </summary>
    /// <returns>Why it may not go; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> DeletionRules()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IDeletionRuled.DeletionRules() => DeletionRules();

    /// <summary>
    ///     Inside its rules (<c>Rules()</c>, <c>DeletionRules()</c>): whether the save asking them inserts the aggregate.
    /// </summary>
    /// <exception cref="InvalidOperationException">Read outside the rules a save asks.</exception>
    protected bool IsNew => Asked.IsNew;

    /// <summary>
    ///     Inside its rules: whether the save asking them changes the aggregate at all — or, given members, a member other
    ///     than those: <c>IsChanged(except: () =&gt; HeldBy)</c>. A new aggregate changes everything, a deleted one nothing.
    /// </summary>
    /// <param name="except">Members whose change does not count, each as <c>() =&gt; Member</c>.</param>
    /// <returns><see langword="true" /> when the save changes a member not among <paramref name="except" />.</returns>
    /// <remarks>
    ///     A member is the aggregate's own: a column, a <c>BelongsTo</c>, a value object (<c>() =&gt; Total.Amount</c> names
    ///     <c>Total</c>), or a collection of children, changed when a row of it is added, changed or removed. The key, the
    ///     version, the stamps and the tenant are the save's bookkeeping, never a change.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Asked outside the rules a save asks.</exception>
    /// <exception cref="ArgumentException">A member is no member of the aggregate.</exception>
    protected bool IsChanged(params Expression<Func<object?>>[] except) =>
        Asked.ChangedExcept(RuledMember.All(except, GetType(), nameof(except)));

    /// <summary>
    ///     Inside its rules: whether the save asking them changes <paramref name="member" />, or any of
    ///     <paramref name="more" />: <c>IsChanged(() =&gt; Quantity)</c>.
    /// </summary>
    /// <param name="member">The member, as <c>() =&gt; Member</c>.</param>
    /// <param name="more">Further members, any of which counts.</param>
    /// <returns><see langword="true" /> when the save changes one of them.</returns>
    /// <exception cref="InvalidOperationException">Asked outside the rules a save asks.</exception>
    /// <exception cref="ArgumentException">A member is no member of the aggregate.</exception>
    protected bool IsChanged(Expression<Func<object?>> member, params Expression<Func<object?>>[] more)
    {
        var asked = Asked;
        return asked.Changed(RuledMember.Of(member, GetType(), nameof(member))) ||
               RuledMember.All(more, GetType(), nameof(more)).Any(asked.Changed);
    }

    private RulesAsked Asked => ((IRuledAggregate)this).Asked ?? throw new InvalidOperationException(
        $"{GetType().Name}.IsNew and IsChanged(…) tell what a save writes, so they are read inside the rules it asks — " +
        "Rules() and DeletionRules() — and nowhere else.");

    // What the save asking its rules writes of it: set only while its Rules() or DeletionRules() runs.
    RulesAsked? IRuledAggregate.Asked { get; set; }

    bool IStoredAggregate.IsStored => _stored;

    void IStoredAggregate.MarkStored() => _stored = true;

    bool IStoredAggregate.DeleteMarked => _deleteMarked;

    void IStoredAggregate.MarkDeleted() => _deleteMarked = true;

    AttemptState IAttemptState.Before() => new(_stored, Version);

    void IAttemptState.Restore(AttemptState before) => (_stored, Version) = (before.Stored, before.Version);

    void IAttemptState.PutBack(IReadOnlyList<IEvent> events) => (_domainEvents ??= []).InsertRange(0, events);

    void IProjectionCarrier.Raise(IEvent projected) => Raise(projected);

    void IProjectionCarrier.Withdraw(Predicate<IEvent> projected) => _domainEvents?.RemoveAll(projected);
}
