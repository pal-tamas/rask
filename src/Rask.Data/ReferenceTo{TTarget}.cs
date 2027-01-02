using System.ComponentModel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>One of the references a <see cref="BelongsToMany{TTarget}" /> holds: read its <c>Id</c>.</summary>
/// <typeparam name="TTarget">The aggregate, or the part of another aggregate, referred to.</typeparam>
public sealed class ReferenceTo<TTarget> : IEntity, ISharedRow
    where TTarget : class, IEntity
{
    // The columns of its row (Slot). An array, never a field of type object, which EF Core takes for a service to hand the row.
    private readonly object?[] _row = new object?[4];

    internal ReferenceTo(BelongsTo<TTarget> target) => _row[Slot(BelongsToLinks.Target)] = target.Key;

    // EF Core's, which writes the key through the indexer.
    private ReferenceTo()
    {
    }

    /// <summary>The row referred to.</summary>
    public BelongsTo<TTarget> Target => new(Key!);

    /// <summary>The referenced row's id, boxed: what the generated <c>Id</c> unwraps. Read <c>Id</c> instead.</summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public object? Key => this[BelongsToLinks.Target];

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
        get => _row[Slot(column)];
        set => _row[Slot(column)] = value;
    }

    private static int Slot(string column) => column switch
    {
        BelongsToLinks.Target => 0,
        BelongsToLinks.Owner => 1,
        BelongsToLinks.RowId => 2,
        Columns.TenantId => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(column), column, "A reference's row has no such column."),
    };
}
