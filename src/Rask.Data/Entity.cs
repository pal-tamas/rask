using System.ComponentModel.DataAnnotations.Schema;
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
public abstract class Entity<TId> : IEntity, IEquatable<Entity<TId>>, IGeneratedKey, IKeyedEntity, IRuled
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
    ///     Archives this row as of <see cref="Clock.Now" />: it stamps the <c>ArchivedAt</c> the class declares —
    ///     <c>public Timestamp? ArchivedAt { get; }</c> — and the next <c>Save()</c> writes it. From then on
    ///     the row is read-only and left out of every list and picker.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A class opens it when it wants it: <c>public new void Archive() =&gt; base.Archive();</c>. On an aggregate that
    ///         opener is what the generated <c>X.Archive(id, version)</c> and a list row's ⋯ menu call; a child is archived
    ///         by its aggregate, <c>part.Archive()</c>, inside one of the aggregate's own operations.
    ///     </para>
    ///     <para>Archiving a child already archived changes nothing; archiving an aggregate already archived is refused.</para>
    /// </remarks>
    /// <exception cref="Archived">The row is an aggregate, archived already.</exception>
    /// <exception cref="InvalidOperationException">The class declares no auto-property <c>Timestamp? ArchivedAt</c>.</exception>
    protected void Archive()
    {
        var archivedAt = ArchiveStamp();
        if (archivedAt.Get(this) is null)
        {
            archivedAt.Set(this, Timestamp.Now);
        }
        else if (RefusesArchivingTwice)
        {
            throw ArchivedWrite.Refusal();
        }
    }

    /// <summary>
    ///     Brings this row back into use, as it was before it was archived: it clears the <c>ArchivedAt</c> the class
    ///     declares, and the next <c>Save()</c> writes it. A class opens it as it opens <see cref="Archive" />:
    ///     <c>public new void Restore() =&gt; base.Restore();</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">The class declares no auto-property <c>Timestamp? ArchivedAt</c>.</exception>
    protected void Restore() => ArchiveStamp().Set(this, null);

    // Whether archiving this row once it is archived is refused, not ignored: an aggregate's is, a child's changes nothing.
    private protected virtual bool RefusesArchivingTwice => false;

    // The ArchivedAt the class declares, as its build registered it: one Rask writes through its backing field.
    private ArchivedAtAccess ArchiveStamp() =>
        ConventionRegistry.ArchivedAtOf(GetType())
        ?? throw new InvalidOperationException(
            $"{GetType().Name} cannot be archived: it declares no 'public Timestamp? ArchivedAt {{ get; }}'.");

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
    ///     <para>
    ///         The <c>-ing</c> hooks are the rules before a save, as the <c>-ed</c> events (<c>XCreated</c>, <c>XUpdated</c>,
    ///         <c>XDeleted</c>) are what it did after: <c>Saving()</c> on every save that writes the entity, <c>Creating()</c>
    ///         only when the save inserts it, <c>Updating(changed)</c> only when it changes a stored one — told what changes —
    ///         and <c>Deleting()</c> when it goes. Each is asked after <c>Saving()</c>, and a rule asked on one path only goes
    ///         in that path's hook, so no rule asks which path it is on.
    ///     </para>
    ///     <para>
    ///         A value object's <c>Rules()</c> is pure and so synchronous; an entity's hooks may ask the store, so they are
    ///         async sequences — a body with no <c>await</c> needs none, and one that awaits passes
    ///         <c>Current.Cancellation</c>. Whether a row exists, is taken or is still referenced is the store's to say, in
    ///         <c>Configure</c> (<c>IsUnique</c>, <c>WhenMissing</c>, <c>WhenReferenced</c>), with no race; ask here only
    ///         what cannot be said that way.
    ///     </para>
    /// </remarks>
    /// <returns>What the entity breaks; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> Saving()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IRuled.Saving() => Saving();

    /// <summary>
    ///     The rules a save that inserts the entity asks, after <c>Saving()</c> — an aggregate's when it is created, a child's
    ///     when a save adds it. Every problem at once, as <c>Saving()</c> tells them, a child's under its row,
    ///     <c>Parts[1].Quantity</c>.
    /// </summary>
    /// <returns>Why it may not be made so; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> Creating()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IRuled.Creating() => Creating();

    /// <summary>
    ///     The rules a save that changes a stored entity asks, after <c>Saving()</c> — not when it is made, nor when it goes:
    ///     an aggregate's whenever the save changes anything in it, a child's when the save changes the child itself. Told
    ///     what changes: <c>changed.Has(() =&gt; Quantity)</c>, <c>changed.AnyExcept(() =&gt; HeldBy)</c>,
    ///     <c>changed.Was(() =&gt; Price)</c>.
    /// </summary>
    /// <remarks>
    ///     What may not change once something else rests on it is said here:
    ///     <c>if (Distributed &amp;&amp; changed.AnyExcept(() =&gt; Start)) yield return Problem.Whole("…");</c>. An aggregate's
    ///     <paramref name="changed" /> names its own members and each collection of children a row of which the save adds,
    ///     changes or removes; a child's, its own members. What it is read as here is what the save writes.
    /// </remarks>
    /// <param name="changed">What the save changes of the entity.</param>
    /// <returns>Why the change may not be saved; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> Updating(Changes changed)
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IRuled.Updating(Changes changed) => Updating(changed);

    /// <summary>
    ///     Whether the entity may go, asked by every delete of it — an aggregate's <c>X.Delete(id, version)</c>,
    ///     <c>x.Delete()</c> and the <c>Save()</c> after it, and an editor's Delete before it asks; a child's when a save lets
    ///     go of it (the generated <c>Update</c>'s rows leaving it out, <c>Parts.Remove(part)</c>) or deletes its aggregate. Every
    ///     problem at once, as <c>Saving()</c> tells them, and async as they are. A row that still points at it is the
    ///     store's to refuse (<c>WhenReferenced("…")</c> in <c>Configure</c>).
    /// </summary>
    /// <remarks>
    ///     A child its aggregate keeps is refused under the collection it was let go of (<c>Parts</c>), as a change the
    ///     form made; with its aggregate, as the aggregate's delete is.
    /// </remarks>
    /// <returns>Why it may not go; nothing by default.</returns>
#pragma warning disable CS1998 // the default asks nothing
    protected virtual async IAsyncEnumerable<Problem> Deleting()
#pragma warning restore CS1998
    {
        yield break;
    }

    IAsyncEnumerable<Problem> IRuled.Deleting() => Deleting();
}
