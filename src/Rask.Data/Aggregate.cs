using System.Diagnostics.CodeAnalysis;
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
    /// Marks this aggregate deleted: its next <c>Save()</c> deletes it — its <c>Deleting()</c> asked then — a stamp of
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

#pragma warning disable CA1000 // an opener calls Create<Product>(r) bare, which only a member of its own base offers, and Aggregate<TId> derives from the generic Entity<TId>: no non-generic base can hold it
    /// <summary>
    ///     Creates a <typeparamref name="TSelf" /> from <paramref name="draft" /> through the mapping the generator writes, and
    ///     saves it as one write: the opener's roles asked, then in one <c>Db.Transaction</c> the draft mapped, its rules asked
    ///     and the aggregate saved — its <c>Creating()</c> and <c>Saving()</c> asked — and handed back.
    /// </summary>
    /// <remarks>
    ///     An aggregate opens its create with a public one-liner, which is then its entry: <c>public static Task&lt;Product&gt;
    ///     Create(CreateRequest r) =&gt; Create&lt;Product&gt;(r);</c>. Each draft member writes the stored member of its name.
    /// </remarks>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="draft">The draft: the generated <c>CreateRequest</c>, or a type of the app's own.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        object draft, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId> =>
        GeneratedDrafts.Open<TSelf>(operation, cancellationToken => GeneratedDrafts.Map<TSelf>(draft, cancellationToken), before: null);

    /// <summary>
    ///     Creates a <typeparamref name="TSelf" /> from <paramref name="draft" />, runs <paramref name="before" /> on it, and
    ///     saves it as one write, as <see cref="Create{TSelf}(object, string)" /> does.
    /// </summary>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="draft">The draft: the generated <c>CreateRequest</c>, or a type of the app's own.</param>
    /// <param name="before">What the opener does to the new aggregate before it is saved: <c>n =&gt; n.Author = Current.User.Id</c>.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        object draft, Action<TSelf> before, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(before);
        return GeneratedDrafts.Open<TSelf>(operation, cancellationToken => GeneratedDrafts.Map<TSelf>(draft, cancellationToken), made =>
        {
            before(made);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    ///     Creates a <typeparamref name="TSelf" /> from <paramref name="draft" />, awaits <paramref name="before" /> on it, and
    ///     saves it as one write, as <see cref="Create{TSelf}(object, string)" /> does.
    /// </summary>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="draft">The draft: the generated <c>CreateRequest</c>, or a type of the app's own.</param>
    /// <param name="before">What the opener does to the new aggregate before it is saved, awaited inside the transaction.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        object draft, Func<TSelf, Task> before, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(before);
        return GeneratedDrafts.Open(operation, cancellationToken => GeneratedDrafts.Map<TSelf>(draft, cancellationToken), before);
    }

    /// <summary>
    ///     Saves the <typeparamref name="TSelf" /> <paramref name="build" /> makes inside the write's transaction, as one write:
    ///     the opener's roles asked, then built, its rules asked and saved, and handed back.
    /// </summary>
    /// <remarks>
    ///     For a create no draft maps: <c>public static Task&lt;DeliveryNote&gt; Create(DeliveryNoteDraft d, int hours) =&gt;
    ///     Create(async () =&gt; { var n = await Built(d); n.Take(await Unlinked(n, hours)); return n; });</c>.
    /// </remarks>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="build">Builds the new aggregate, awaited inside the transaction.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        Func<Task<TSelf>> build, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(build);
        return GeneratedDrafts.Open<TSelf>(operation, _ => build(), before: null);
    }

    /// <summary>
    ///     Saves the <typeparamref name="TSelf" /> <paramref name="build" /> makes inside the write's transaction, as one write,
    ///     as <see cref="Create{TSelf}(Func{Task{TSelf}}, string)" /> does — for a build that awaits nothing.
    /// </summary>
    /// <typeparam name="TSelf">The aggregate created.</typeparam>
    /// <param name="build">Builds the new aggregate: <c>() =&gt; new Supply { Note = note }</c>.</param>
    /// <param name="operation">The opener's name, for its roles; filled in by the compiler.</param>
    /// <returns>The saved aggregate, once committed.</returns>
    protected static Task<TSelf> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TSelf>(
        Func<TSelf> build, [CallerMemberName] string operation = "")
        where TSelf : Aggregate<TId>
    {
        ArgumentNullException.ThrowIfNull(build);
        return GeneratedDrafts.Open<TSelf>(operation, _ => Task.FromResult(build()), before: null);
    }
#pragma warning restore CA1000

    /// <summary>
    ///     Writes <paramref name="draft" /> onto this aggregate through the mapping the generator writes: each draft member onto
    ///     the stored member of its name, a null optional written null, a member the draft does not name kept, and child rows
    ///     merged — a row with an id written onto that child, one without added, a child no row names removed.
    /// </summary>
    /// <remarks>
    ///     An aggregate opens its update with a public one-liner — <c>public void Update(UpdateRequest r) =&gt; base.Update(r);</c>
    ///     — and gets <c>X.Update(id, version, …)</c>.
    /// </remarks>
    /// <param name="draft">The draft: the generated <c>UpdateRequest</c>, or a type of the app's own.</param>
    /// <exception cref="InvalidOperationException">No mapping was generated for the aggregate, or its assembly is given read faces only.</exception>
    protected void Update(object draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ReadFacesOnlyWrites.Refuse(this, "Update(…)");
        GeneratedDrafts.Apply(this, draft);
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
