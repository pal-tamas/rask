using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What the query a context is running expects of the rows it materializes: set as its command is executed
///     (<see cref="TenantReadGuard" />), read once per row.
/// </summary>
/// <remarks>
///     One per context, because a context runs one query at a time — a split query's commands expect the same tenant.
///     Rask's own contexts hold it in a field (<see cref="ITenantReadGuarded" />); any other context that carries the
///     guard is looked up in a weak table.
/// </remarks>
internal sealed class TenantReadState
{
    private static readonly ConditionalWeakTable<DbContext, TenantReadState> Others = new();

    // The last entity type a row was checked for and its column: a query materializes one type, or a few in turn,
    // so the column is a reference comparison away for nearly every row.
    private IEntityType? _lastType;
    private GuardedTenantColumn _lastColumn = GuardedTenantColumn.None;

    /// <summary>Whether the rows of the query running now are checked at all.</summary>
    internal bool Checks { get; set; }

    /// <summary>The tenant the rows must belong to, or null when the work has none (every owned row is then foreign).</summary>
    internal Guid? Expected { get; set; }

    /// <summary>The state <paramref name="context" /> keeps, or null when it has never run a guarded command.</summary>
    internal static TenantReadState? Of(DbContext? context) => context switch
    {
        ITenantReadGuarded guarded => guarded.TenantReads,
        null => null,
        _ => Others.TryGetValue(context, out var state) ? state : null,
    };

    /// <summary>The state <paramref name="context" /> keeps, made on first use.</summary>
    internal static TenantReadState For(DbContext context) =>
        context is ITenantReadGuarded guarded ? guarded.TenantReads : Others.GetValue(context, static _ => new TenantReadState());

    /// <summary>The tenant column of <paramref name="type" /> the guard compares, or <see cref="GuardedTenantColumn.None" />.</summary>
    internal GuardedTenantColumn ColumnOf(IEntityType type)
    {
        if (!ReferenceEquals(type, _lastType))
        {
            _lastColumn = GuardedTenantColumn.For(type);
            _lastType = type;
        }

        return _lastColumn;
    }
}
