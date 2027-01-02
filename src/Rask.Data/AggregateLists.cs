using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     What <c>= []</c> makes of an aggregate's list: the one way to make one, as their constructors are Rask's own, so none is derived
///     from. Called by the compiler.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class AggregateLists
{
    /// <summary>A <see cref="HasMany{TChild}" /> of <paramref name="children" />.</summary>
    /// <typeparam name="TChild">The part.</typeparam>
    /// <param name="children">The parts it starts with.</param>
    /// <returns>The list.</returns>
    public static HasMany<TChild> HasMany<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild>(ReadOnlySpan<TChild> children)
        where TChild : class, IEntity =>
        Filled(new HasMany<TChild>(), children);

    /// <summary>A <see cref="HasOneOrMany{TChild}" /> of <paramref name="children" />.</summary>
    /// <typeparam name="TChild">The part.</typeparam>
    /// <param name="children">The parts it starts with.</param>
    /// <returns>The list.</returns>
    public static HasOneOrMany<TChild> HasOneOrMany<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild>(ReadOnlySpan<TChild> children)
        where TChild : class, IEntity =>
        Filled(new HasOneOrMany<TChild>(), children);

    /// <summary>A <see cref="BelongsToMany{TTarget}" /> of <paramref name="references" />.</summary>
    /// <typeparam name="TTarget">What it refers to.</typeparam>
    /// <param name="references">What it refers to at the start.</param>
    /// <returns>The list.</returns>
    public static BelongsToMany<TTarget> BelongsToMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(ReadOnlySpan<ReferenceTo<TTarget>> references)
        where TTarget : class, IEntity =>
        Filled(new BelongsToMany<TTarget>(), references);

    /// <summary>A <see cref="BelongsToOneOrMany{TTarget}" /> of <paramref name="references" />.</summary>
    /// <typeparam name="TTarget">What it refers to.</typeparam>
    /// <param name="references">What it refers to at the start.</param>
    /// <returns>The list.</returns>
    public static BelongsToOneOrMany<TTarget> BelongsToOneOrMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TTarget>(ReadOnlySpan<ReferenceTo<TTarget>> references)
        where TTarget : class, IEntity =>
        Filled(new BelongsToOneOrMany<TTarget>(), references);

    private static TList Filled<TList, T>(TList list, ReadOnlySpan<T> items)
        where TList : ICollection<T>
    {
        foreach (var item in items)
        {
            list.Add(item);
        }

        return list;
    }
}
