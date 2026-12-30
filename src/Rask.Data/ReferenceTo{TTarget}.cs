using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>One of the references a <see cref="BelongsToMany{TTarget}" /> holds: read its <c>Id</c>.</summary>
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
public sealed class ReferenceTo<TTarget> : IEntity, ISharedRow
    where TTarget : class, IEntity
{
    private object? _key;

    // The other columns of its row, by their names in the model: the id of the aggregate that holds it, and an id of its own.
    private Dictionary<string, object?>? _row;

    internal ReferenceTo(BelongsTo<TTarget> target) => _key = target.Key;

    // EF Core's, which writes the key through the indexer.
    private ReferenceTo()
    {
    }

    /// <summary>The row referred to.</summary>
    public BelongsTo<TTarget> Target => new(_key!);

    /// <summary>The referenced row's id, boxed: what the generated <c>Id</c> unwraps. Read <c>Id</c> instead.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Key => _key;

    /// <summary>The reference itself, wherever one is taken.</summary>
    /// <param name="reference">One of the references held.</param>
#pragma warning disable CA2225 // Target names it
    public static implicit operator BelongsTo<TTarget>(ReferenceTo<TTarget> reference)
#pragma warning restore CA2225
    {
        ArgumentNullException.ThrowIfNull(reference);
        return reference.Target;
    }

    EntityEntry ISharedRow.EntryIn(DbContext context, string name) => context.Set<ReferenceTo<TTarget>>(name).Entry(this);

    // The row's columns, as EF Core reads and writes them.
    internal object? this[string column]
    {
        get => string.Equals(column, BelongsToLinks.Target, StringComparison.Ordinal) ? _key : _row?.GetValueOrDefault(column);
        set
        {
            if (string.Equals(column, BelongsToLinks.Target, StringComparison.Ordinal))
            {
                _key = value;
                return;
            }

            (_row ??= new Dictionary<string, object?>(StringComparer.Ordinal))[column] = value;
        }
    }
}
