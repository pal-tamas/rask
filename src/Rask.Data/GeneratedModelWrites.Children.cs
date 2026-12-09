using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

// The child lists of the generated Update: the one write of a whole list (RASK298 refuses a hand-written one).
public static partial class GeneratedModelWrites
{
    /// <summary>
    ///     Makes <paramref name="children" /> what <paramref name="rows" /> say, in their order — what the generated
    ///     <c>Update</c> does with a list of rows: a row whose key is a child's <c>Id</c> updates that child, any other row
    ///     adds one, and a child no row names is let go. Written by generated code only.
    /// </summary>
    /// <typeparam name="TChild">The child.</typeparam>
    /// <typeparam name="TRow">One row of the generated <c>{Child}Row</c>.</typeparam>
    /// <param name="children">The aggregate's children.</param>
    /// <param name="rows">The children there should be; <see langword="null" /> leaves them as they are.</param>
    /// <param name="key">The <c>Id</c> a row names; <see langword="null" /> for a new one.</param>
    /// <param name="add">Makes the child of a row that names none.</param>
    /// <param name="update">Writes a row onto the child it names.</param>
    /// <exception cref="ArgumentException">Two rows name the same child, or a key is not of the children's id type.</exception>
    public static void Children<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild, TRow>(
        HasMany<TChild> children, IEnumerable<TRow>? rows, Func<TRow, object?> key, Func<TRow, TChild> add, Action<TChild, TRow> update)
        where TChild : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(children);
        if (rows is not null)
        {
            children.Set(rows, key, add, update);
        }
    }

    /// <summary>
    ///     Makes the links of <paramref name="children" /> what <paramref name="ids" /> say — what the generated
    ///     <c>Update</c> does with a list of ids: a link to an id given stays, an id no child holds adds one, and a link to
    ///     an id not given is let go. Written by generated code only.
    /// </summary>
    /// <typeparam name="TChild">The link child.</typeparam>
    /// <typeparam name="TKey">The other side's id.</typeparam>
    /// <param name="children">The aggregate's links.</param>
    /// <param name="ids">The ids there should be links to; <see langword="null" /> leaves them as they are. One given twice counts once.</param>
    /// <param name="childKey">The id a link names.</param>
    /// <param name="add">Makes the link to an id.</param>
    public static void Links<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] TChild, TKey>(
        HasMany<TChild> children, IEnumerable<TKey>? ids, Func<TChild, TKey> childKey, Func<TKey, TChild> add)
        where TChild : class, IEntity
    {
        ArgumentNullException.ThrowIfNull(children);
        if (ids is not null)
        {
            children.Set(ids.Distinct(), childKey, add);
        }
    }
}
