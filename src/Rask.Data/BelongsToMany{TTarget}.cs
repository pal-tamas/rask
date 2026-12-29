using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     References to any number of rows of another aggregate, each once: a category's vehicles. The aggregate keeps their ids, in a
///     table of its own that needs no class, and nothing of the others is loaded or saved with it.
/// </summary>
/// <remarks>
///     <para>
///         Declare it <c>{ get; } = [];</c>. An entry takes it as a list of ids, and a form offers them as it offers one reference.
///         Say <see cref="BelongsToOneOrMany{TTarget}" /> where the list may not be empty.
///     </para>
/// </remarks>
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
#pragma warning disable CA1710 // the name an aggregate reads as, beside BelongsTo and HasMany
public class BelongsToMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>
#pragma warning restore CA1710
    : IReadOnlyList<ReferenceTo<TTarget>>, ICollection<ReferenceTo<TTarget>>
    where TTarget : class, IEntity
{
    private readonly List<ReferenceTo<TTarget>> _held = [];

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
