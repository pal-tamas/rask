using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>Runs one statement over the rows a read-face query matches, for the generated <c>X.Where(…).ExecuteDelete()</c> and <c>.ExecuteUpdate(…)</c>.</summary>
/// <remarks>Not a type to call: the members generated onto the query are what an application writes.</remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedSetWrites
{
    /// <summary>Deletes every row <paramref name="query" /> matches.</summary>
    /// <typeparam name="TAggregate">The aggregate the read face is of.</typeparam>
    /// <typeparam name="TRead">The read face the query reads.</typeparam>
    /// <param name="query">Which rows.</param>
    /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
    /// <returns>How many rows were deleted.</returns>
    public static Task<int> Delete<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        ModelQuery<TRead> query, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TRead : class, IReadModel => BulkSetWrite.Delete<TAggregate, TRead>(query, cancellationToken);

    /// <summary>Changes every row <paramref name="query" /> matches.</summary>
    /// <typeparam name="TAggregate">The aggregate the read face is of.</typeparam>
    /// <typeparam name="TRead">The read face the query reads.</typeparam>
    /// <param name="query">Which rows.</param>
    /// <param name="set">The columns to set, as EF Core's <c>ExecuteUpdate</c> takes them.</param>
    /// <param name="cancellationToken">Cancels the update; unset, the work this call belongs to does.</param>
    /// <returns>How many rows were changed.</returns>
    public static Task<int> Update<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        ModelQuery<TRead> query, Action<UpdateSettersBuilder<TAggregate>> set, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TRead : class, IReadModel => BulkSetWrite.Update<TAggregate, TRead>(query, set, cancellationToken);
}
