using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Rask.Data;

/// <summary>
///     The rows one save of <c>X.Create(rows)</c> writes: which row each aggregate on the context was made of, so a refusal
///     says the row, and the set they are written as.
/// </summary>
/// <remarks>
///     It is told once, where the many are staged on one context (<see cref="ManyCreate" />); a context nobody told
///     writes one form's aggregate, whose fields stand alone.
/// </remarks>
internal sealed class SavedRows
{
    private static readonly ConditionalWeakTable<DbContext, SavedRows> Saving = [];

    private readonly Dictionary<object, int> _rows = new(ReferenceEqualityComparer.Instance);

    private SavedRows(string aggregate) => Set = aggregate + " (set)";

    /// <summary>What the write counts as: <c>Supply (set)</c>, as a set write's is.</summary>
    internal string Set { get; }

    /// <summary>Tells <paramref name="context" /> that it saves many <paramref name="aggregate" />s at once.</summary>
    internal static SavedRows On(DbContext context, Type aggregate)
    {
        var rows = new SavedRows(aggregate.Name);
        Saving.AddOrUpdate(context, rows);
        return rows;
    }

    /// <summary>The rows <paramref name="context" /> saves, or <see langword="null" /> for a save of no such set.</summary>
    internal static SavedRows? Of(DbContext context) => Saving.TryGetValue(context, out var rows) ? rows : null;

    /// <summary>Where the fields of <paramref name="root" /> are named: <c>[17].</c>, or <c>""</c> outside a set.</summary>
    internal static string PlaceOf(DbContext context, object root) =>
        Of(context) is { } rows && rows._rows.TryGetValue(root, out var row) ? RowFields.Place(row) : "";

    /// <summary>Remembers that <paramref name="aggregate" /> was made of row <paramref name="row" />.</summary>
    internal void Add(object aggregate, int row) => _rows.TryAdd(aggregate, row);

    /// <summary>Whether <paramref name="entry" /> is one of the set's aggregates, or a child of one.</summary>
    internal bool Holds(DbContext context, EntityEntry entry) =>
        (entry.Entity is IAggregate ? entry : AuditingInterceptor.RootOf(context, entry)) is { } root && _rows.ContainsKey(root.Entity);
}
