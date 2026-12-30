using System.Collections;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Rask.Data;

/// <summary>
///     References to any number of rows of another aggregate, or of its parts, each once: the lamps of a round. The aggregate keeps
///     their ids, and nothing of the lamps is loaded, saved or deleted with it.
/// </summary>
/// <remarks>
///     <para>
///         Declare it <c>{ get; } = [];</c> and that is the whole mapping: the ids are kept in a table of the two, <c>lamp_round_lamps</c>,
///         which has no class. An entry takes them as a list of ids under the property's name, and a form binds that to any control
///         that picks several. In the aggregate, <c>Set(ids)</c> makes them these and no others, <c>Add</c> and <c>Remove</c> take one.
///     </para>
///     <para><b>One at least</b></para>
///     <para>
///         <c>BelongsToOneOrMany&lt;Lamp></c> is the same list where none is refused: "This field is required." under it, whatever emptied
///         it, and a form marks it and says so at its first submit.
///     </para>
///     <para><b>Reading</b></para>
///     <para>
///         Both ends read as rows: a round's <c>Lamps</c>, and a lamp's <c>LampRounds</c>. A query asks through either, and
///         <c>Include</c> loads them. The id of a lamp that is not there, or is another tenant's, is refused under the list: do not look
///         first.
///     </para>
///     <para><b>One owner each</b></para>
///     <para>
///         <c>b.Reference(m => m.Lamps).Unique()</c> lets one mast at most refer to a lamp; a second is refused under the list, in your words
///         when you give it some. A lamp then has a mast of its own: declare <c>HasOne&lt;Mast> Mast { get; }</c> on it, compare it with
///         an id, <c>l.Mast == mast.Id</c>, and read through it. It is <c>null</c> for a lamp on none.
///     </para>
///     <para><b>The delete of a lamp</b></para>
///     <para>
///         It is refused while a round refers to it, and says so. <c>b.Reference(r => r.Lamps).ClearsOnDelete()</c> takes it off each round
///         instead; the last of a list that holds one at least still refuses.
///     </para>
///     <para><b>A table that is there already</b></para>
///     <para>
///         <c>b.Reference(r => r.Lamps).ToTable("RoundLamp", "roundId", "lampId")</c> gives its names, those the app does not make so by
///         itself, and <c>KeepsRowId("id")</c> says that a row has an id of its own. No row moves and nothing is migrated.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         Writing a class for the link. It is needed only where a link says more than whom it links, a number or a date: then it is a
///         part of the aggregate, in a <see cref="HasMany{TChild}" />.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// using Microsoft.EntityFrameworkCore.Metadata.Builders;
///
/// public sealed partial record LampName(string Value) : Text(Value, MaxLength: 100);
///
/// public sealed partial class Lamp : Aggregate<LampId>
/// {
///     public LampName Name { get; private set; }
///     public HasOne<Mast> Mast { get; }
///
///     public static Task<Lamp> Create(CreateRequest r) => Create<Lamp>(r);
/// }
///
/// public sealed partial class LampRound : Aggregate<LampRoundId>
/// {
///     public BelongsToMany<Lamp> Lamps { get; } = [];
///
///     public static Task<LampRound> Create(CreateRequest r) => Create<LampRound>(r);
///
///     public void Update(UpdateRequest r) => base.Update(r);
///
///     public void Skip(LampId lamp) => Lamps.Remove(lamp);
/// }
///
/// public sealed partial class Mast : Aggregate<MastId>
/// {
///     public BelongsToOneOrMany<Lamp> Lamps { get; } = [];
///
///     public static Task<Mast> Create(CreateRequest r) => Create<Mast>(r);
///
///     public static void Configure(EntityTypeBuilder<Mast> b) => b.Reference(m => m.Lamps).Unique("The lamp is on another mast.");
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var red = await Lamp.Create(new() { Name = "Red" });
/// var round = await LampRound.Create(new() { Lamps = [red.Id] });
/// var mast = await Mast.Create(new() { Lamps = [red.Id] });
///
/// var hanging = await Lamp.Where(l => l.Mast == mast.Id).Select(l => l.Name);
/// var spare = await Lamp.Where(l => l.Mast == null);
///
/// var visiting = await LampRound.Where(r => r.Lamps.Any(l => l.Id == red.Id));
/// var unvisited = await Lamp.Where(l => !l.LampRounds.Any());
///
/// List<LampId> asked = [red.Id];
/// var mastOf = (await Lamp.Include(l => l.Mast).Where(l => asked.Contains(l.Id))).ToDictionary(l => l.Id, l => l.Mast?.Id);
///     ]]></code>
/// </example>
/// <page address="many-references" title="References to many" group="Data" order="9" steps="none" members="BelongsToMany ReferencesBuilder" search="Many-to-many between aggregates in EF Core" description="An aggregate that refers to many rows of another by their ids alone: a table with no class, read from both ends, one at least or one owner each." />
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as, beside BelongsTo and HasMany
[CollectionBuilder(typeof(AggregateLists), nameof(AggregateLists.BelongsToMany))]
public class BelongsToMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>
#pragma warning restore CA1710
    : IReadOnlyList<ReferenceTo<TTarget>>, ICollection<ReferenceTo<TTarget>>
    where TTarget : class, IEntity
{
    private readonly List<ReferenceTo<TTarget>> _held = [];

    internal BelongsToMany()
    {
    }

    /// <summary>How many rows it refers to.</summary>
    public int Count => _held.Count;

    bool ICollection<ReferenceTo<TTarget>>.IsReadOnly => false;

    /// <summary>The reference at <paramref name="index" />.</summary>
    /// <param name="index">The position.</param>
    public ReferenceTo<TTarget> this[int index] => _held[index];

    /// <summary>Whether it refers to <paramref name="target" />: a row or its id.</summary>
    /// <param name="target">The row.</param>
    /// <returns>Whether it does.</returns>
    public bool Contains(BelongsTo<TTarget> target) => _held.Exists(held => held.Target == target);

    /// <summary>Refers to <paramref name="target" /> too; nothing changes when it does already.</summary>
    /// <param name="target">The row, or its id.</param>
    public void Add(BelongsTo<TTarget> target)
    {
        if (target.Key is null)
        {
            throw new ArgumentException($"A reference to a {typeof(TTarget).Name} needs its id.", nameof(target));
        }

        if (!Contains(target))
        {
            _held.Add(new ReferenceTo<TTarget>(target));
        }
    }

    /// <summary>Refers to <paramref name="target" /> no longer.</summary>
    /// <param name="target">The row, or its id.</param>
    /// <returns>Whether it did.</returns>
    public bool Remove(BelongsTo<TTarget> target) => _held.RemoveAll(held => held.Target == target) > 0;

    /// <summary>Refers to <paramref name="targets" /> and to no others: one it refers to already stays the row it is.</summary>
    /// <param name="targets">The rows, or their ids. One given twice counts once.</param>
    public void Set(IEnumerable<BelongsTo<TTarget>> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        var kept = targets.Distinct().ToList();
        _held.RemoveAll(held => !kept.Contains(held.Target));
        kept.ForEach(Add);
    }

    /// <summary>Refers to nothing.</summary>
    public void Clear() => _held.Clear();

    /// <inheritdoc />
    public IEnumerator<ReferenceTo<TTarget>> GetEnumerator() => _held.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // EF Core's way in, as it loads the rows and follows what it tracks.
    void ICollection<ReferenceTo<TTarget>>.Add(ReferenceTo<TTarget> item) => _held.Add(item);

    bool ICollection<ReferenceTo<TTarget>>.Remove(ReferenceTo<TTarget> item) => _held.Remove(item);

    bool ICollection<ReferenceTo<TTarget>>.Contains(ReferenceTo<TTarget> item) => _held.Contains(item);

    void ICollection<ReferenceTo<TTarget>>.CopyTo(ReferenceTo<TTarget>[] array, int arrayIndex) => _held.CopyTo(array, arrayIndex);
}
