using System.ComponentModel.DataAnnotations.Schema;
using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using Rask.Values;

namespace Rask.Data;

/// <summary>
/// An object with an identity, persisted with Entity Framework Core: the base of <see cref="Aggregate{TId}" />,
/// and of every child entity an aggregate holds.
/// </summary>
/// <remarks>
/// <para>
/// An entity always has an <see cref="Id" />. Rask gives a <see cref="Guid" /> key — and a typed id over one — where the
/// entity is constructed (<c>Uuid.Create()</c>, see <see cref="NewKeys" />), so <c>new Order { Reference = r }</c> holds its
/// key before the save and nothing writes <c>Id = …</c> (RASK239). An integer key is the database's, produced on insert, and a
/// text key is the caller's.
/// </para>
/// <para>
/// Derive an aggregate root from <see cref="Aggregate{TId}" />. Derive from <see cref="Entity{TId}" /> directly
/// for a child the aggregate holds, such as the lines of an order.
/// </para>
/// <para>
/// Two entities are equal when they are of the same type and have the same <see cref="Id" />, however they were
/// loaded. One with no id yet — an integer key before its insert — is equal only to itself.
/// </para>
/// </remarks>
/// <typeparam name="TId">The key type (e.g. <see cref="Guid"/>, <see cref="int"/>, a strongly-typed id).</typeparam>
#pragma warning disable S4035 // a base by design: Equals compares GetType(), so a derived type never equals its base
public abstract class Entity<TId> : IEntity, IEquatable<Entity<TId>>, IGeneratedKey, IKeyedEntity, IRuled, IDeletionRuled, IRuledEntity, IArchivedStamp
#pragma warning restore S4035
{
    // Taken once: an integer key is assigned on insert, and a set holding the entity must still find it after.
    private int? _hash;

    /// <summary>Initializes the base, with a new key when Rask makes the key type's (<see cref="NewKeys" />).</summary>
    protected Entity() => Id = NewKeys.Make<TId>();

    /// <summary>Equal when of the same type with the same <see cref="Id" />; see <see cref="Equals(Entity{TId})" />.</summary>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) => Equals(left, right);

    /// <summary>Not equal: see <see cref="op_Equality" />.</summary>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !Equals(left, right);

    /// <summary>
    ///     The entity's identity: a new one from construction for a <see cref="Guid" /> key or a typed id over one, the
    ///     stored one once EF Core loads the row.
    /// </summary>
    public TId Id { get; protected set; }

    /// <summary>
    ///     When the row was inserted — a <see cref="Timestamp" />, stored as the UTC instant. Stamped by the framework on
    ///     insert; a column only where the class says <see cref="IHasCreatedAt" />. Until something stamps it, it holds
    ///     <c>0001-01-01T00:00:00Z</c>, as an unstamped <c>DateTime</c> did.
    /// </summary>
    /// <remarks>
    ///     Not mapped by EF Core's own conventions: <c>ApplyRaskConventions</c> maps it where the trait asks for it, so a
    ///     context that does not call it has no such column, rather than a moment it cannot store.
    /// </remarks>
    [NotMapped]
    public Timestamp CreatedAt { get; private set; } = TimestampColumn.Unset;

    /// <summary>
    ///     When the row last changed — a <see cref="Timestamp" />, stored as the UTC instant. Stamped by the framework on
    ///     every insert and update; a column only where the class says <see cref="IHasUpdatedAt" />, and
    ///     <c>0001-01-01T00:00:00Z</c> until something stamps it.
    /// </summary>
    [NotMapped]
    public Timestamp UpdatedAt { get; private set; } = TimestampColumn.Unset;

    /// <summary>
    ///     When the row was archived — a <see cref="Timestamp" />, stored as the UTC instant — or <see langword="null" />
    ///     while it is in use. A column only where the class says <see cref="IArchivable" />: an aggregate's generated
    ///     <c>X.Archive</c> sets it and <c>X.Restore</c> clears it; a child's <c>Archive()</c> and <c>Restore()</c>, called
    ///     by its aggregate.
    /// </summary>
    [NotMapped]
    public Timestamp? ArchivedAt { get; internal set; }

    /// <inheritdoc />
    Timestamp? IArchivedStamp.ArchivedAt
    {
        get => ArchivedAt;
        set => ArchivedAt = value;
    }

    private bool IsTransient => EqualityComparer<TId>.Default.Equals(Id, default!);

    // The key an insert was given, taken back when that insert's Db.Transaction attempt rolled back (AttemptUndo).
    void IGeneratedKey.ClearKey() => Id = default!;

    object? IKeyedEntity.Key => IsTransient ? null : Id;

    // The column of each BelongsTo the entity declares, by its name — VehicleId — as EF Core reads and writes it: an indexer
    // property (BelongsToRelationships), so the reference is the one place the id is held and is never out of step with it.
    private protected object? this[string key]
    {
        get => BelongsToKeys.Read(this, key);
        set => BelongsToKeys.Write(this, key, value);
    }

    /// <summary>
    ///     The same entity: the same type and the same <see cref="Id" />. One with no id yet is equal only to itself.
    /// </summary>
    /// <param name="other">The entity to compare with.</param>
    public bool Equals(Entity<TId>? other) =>
        other is not null &&
        (ReferenceEquals(this, other) ||
         (other.GetType() == GetType() && !IsTransient && !other.IsTransient &&
          EqualityComparer<TId>.Default.Equals(Id, other.Id)));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    /// <inheritdoc />
    /// <remarks>
    ///     Fixed the first time it is asked for: from the type and the id, or — before the entity has an id — from the
    ///     instance, so the id an insert assigns does not move it inside a set.
    /// </remarks>
#pragma warning disable S2328 // taken once on purpose: an insert assigns the id, and a set must still find the entity
    public override int GetHashCode() =>
        _hash ??= IsTransient ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this) : HashCode.Combine(GetType(), Id);
#pragma warning restore S2328

    /// <summary>
    ///     Stamps this row's own times, for an entity whose package writes it and knows when.
    /// </summary>
    /// <param name="at">The moment to record.</param>
    /// <remarks>
    ///     <para>
    ///         <c>CreatedAt</c> and <c>UpdatedAt</c> are normally the framework's: Rask's auditing interceptor
    ///         fills them on save. An entity whose table lives in a package that does NOT own the DbContext
    ///         cannot rely on that — the interceptor may simply not be installed — and a column nobody
    ///         stamped reads as <c>0001-01-01</c>, which is not obviously wrong anywhere it is used. Rask's own
    ///         file store found this the hard way: an unstamped <c>CreatedAt</c> became a
    ///         <c>Last-Modified</c> header and the cutoff of an orphan sweep.
    ///     </para>
    ///     <para>
    ///         So an entity that knows its own creation time says so, and the interceptor fills only what is
    ///         still unset. <c>protected</c>, because forging an audit trail from outside is not a thing an
    ///         application should be able to do.
    ///     </para>
    /// </remarks>
    protected void Stamp(Timestamp at)
    {
        ArgumentNullException.ThrowIfNull(at);
        if (TimestampColumn.IsUnset(CreatedAt))
        {
            CreatedAt = at;
        }

        UpdatedAt = at;
    }

    /// <summary>
    ///     The rules across the entity's members, asked by every save before anything is written — an aggregate's
    ///     whenever anything in it changes, a child's when it is added or changed — and by a form's dry run as it is
    ///     filled. Every problem is told at once, each under the member it names: <c>Problem.At(Km, "…")</c>, or
    ///     <c>Problem.Whole("…")</c> for the form as a whole.
    /// </summary>
    /// <remarks>
    ///     A value object's <c>Rules()</c> is pure and so synchronous; an entity's may ask the store, so it is an async
    ///     sequence — a body with no <c>await</c> needs none, and one that awaits passes
    ///     <c>Current.Cancellation</c>. Whether a row exists, is taken or is still referenced is the store's to say, in
    ///     <c>Configure</c> (<c>IsUnique</c>, <c>WhenMissing</c>, <c>WhenReferenced</c>), with no race; ask here only
    ///     what cannot be said that way.
    /// </remarks>
    /// <returns>What the entity breaks; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> Rules()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IRuled.Rules() => Rules();

    /// <summary>
    ///     The rules a stored entity is asked when a save changes it — not when it is made, nor when it goes: an aggregate
    ///     whenever the save changes anything in it, a child when the save changes the child itself. Asked after
    ///     <c>Rules()</c>, every problem at once, under the member it names — a child's under its row, <c>Parts[1].Quantity</c>.
    /// </summary>
    /// <remarks>
    ///     What a child may not have changed once something else rests on it is said here:
    ///     <c>if (Distributed &amp;&amp; IsChanged(except: () =&gt; Start)) yield return Problem.Whole("…");</c>. What it is
    ///     read as here is what the save writes; what it was is the store's, <c>await SupplyPart.Any(…)</c>.
    /// </remarks>
    /// <returns>Why the change may not be saved; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> ChangeRules()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IRuled.ChangeRules() => ChangeRules();

    /// <summary>
    ///     Whether the entity may go, asked by every delete of it — an aggregate's <c>X.Delete(id, version)</c>,
    ///     <c>x.Delete()</c> and the <c>Save()</c> after it, and an editor's Delete before it asks; a child's when a save lets
    ///     go of it (the generated <c>Update</c>'s rows leaving it out, <c>Parts.Remove(part)</c>) or deletes its aggregate. Every
    ///     problem at once, as <c>Rules()</c> tells them, and async as they are. A row that still points at it is the
    ///     store's to refuse (<c>WhenReferenced("…")</c> in <c>Configure</c>).
    /// </summary>
    /// <remarks>
    ///     A child its aggregate keeps is refused under the collection it was let go of (<c>Parts</c>), as a change the
    ///     form made; with its aggregate, as the aggregate's delete is.
    /// </remarks>
    /// <returns>Why it may not go; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> DeletionRules()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IDeletionRuled.DeletionRules() => DeletionRules();

    /// <summary>
    ///     Inside its rules (<c>Rules()</c>, <c>ChangeRules()</c>, <c>DeletionRules()</c>): whether the save asking them
    ///     inserts the entity.
    /// </summary>
    /// <exception cref="InvalidOperationException">Read outside the rules a save asks.</exception>
    protected bool IsNew => Asked.IsNew;

    /// <summary>
    ///     Inside its rules: whether the save asking them changes the entity at all — or, given members, a member other
    ///     than those: <c>IsChanged(except: () =&gt; HeldBy)</c>. A new entity changes everything, a deleted one nothing.
    /// </summary>
    /// <param name="except">Members whose change does not count, each as <c>() =&gt; Member</c>.</param>
    /// <returns><see langword="true" /> when the save changes a member not among <paramref name="except" />.</returns>
    /// <remarks>
    ///     A member is the entity's own: a column, a <c>BelongsTo</c>, a value object (<c>() =&gt; Total.Amount</c> names
    ///     <c>Total</c>), or — of an aggregate — a collection of children, changed when a row of it is added, changed or
    ///     removed. The key, the version, the stamps and the tenant are the save's bookkeeping, never a change.
    /// </remarks>
    /// <exception cref="InvalidOperationException">Asked outside the rules a save asks.</exception>
    /// <exception cref="ArgumentException">A member is no member of the entity.</exception>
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
    /// <exception cref="ArgumentException">A member is no member of the entity.</exception>
    protected bool IsChanged(Expression<Func<object?>> member, params Expression<Func<object?>>[] more)
    {
        var asked = Asked;
        return asked.Changed(RuledMember.Of(member, GetType(), nameof(member))) ||
               RuledMember.All(more, GetType(), nameof(more)).Any(asked.Changed);
    }

    private RulesAsked Asked => ((IRuledEntity)this).Asked ?? throw new InvalidOperationException(
        $"{GetType().Name}.IsNew and IsChanged(…) tell what a save writes, so they are read inside the rules it asks — " +
        "Rules(), ChangeRules() and DeletionRules() — and nowhere else.");

    // What the save asking its rules writes of it: set only while its rules run.
    RulesAsked? IRuledEntity.Asked { get; set; }
}
