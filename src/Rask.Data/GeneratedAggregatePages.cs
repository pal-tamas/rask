using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     Opens the walk over the aggregates a read-face query matches, for the generated
///     <c>await foreach (var x in X.Where(…))</c> to start from.
/// </summary>
/// <remarks>
///     <see cref="AggregatePages{TAggregate}" /> is constructed inside Rask.Data, and the members that hand it out are
///     generated into the application's own assembly — so there has to be one public door for them to come through.
///     Not a type to call: <c>await foreach (var x in X.Where(…))</c> is what an application writes.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedAggregatePages
{
    /// <summary>The page size when none is given.</summary>
    internal const int DefaultSize = 500;

    /// <summary>The tag on each page's query of keys, which a test counts the pages by.</summary>
    internal const string PageTag = "Rask: a page of aggregates walked by key";

    /// <summary>The aggregates <paramref name="query" /> matches, 500 to a page.</summary>
    /// <typeparam name="TAggregate">The aggregate the read face is of.</typeparam>
    /// <typeparam name="TRead">The read face the query reads.</typeparam>
    /// <typeparam name="TKey">The aggregate's key, which the read face holds as its <c>Id</c>.</typeparam>
    /// <param name="query">The query of the read face.</param>
    /// <returns>The walk, which reads nothing until it is enumerated.</returns>
    public static AggregatePages<TAggregate> Of<
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate,
        [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead,
        TKey>(ModelQuery<TRead> query)
        where TAggregate : class, IAggregate
        where TRead : class, IReadModel
    {
        ArgumentNullException.ThrowIfNull(query);
        return new AggregatePages<TAggregate>(
            (size, cancellationToken) => AggregatePageWalk<TAggregate, TRead, TKey>.Walk(query, size, cancellationToken),
            DefaultSize);
    }
}
