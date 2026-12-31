using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

// A list page with a sum over every page.
public partial class ModelQuery<TEntity>
{
    /// <summary>
    ///     Page <paramref name="number" /> of the rows, how many there are in all, and what <paramref name="sum" /> adds up
    ///     to over every page: <c>await shown.Paginate(Page ?? 1, 15, sum: f =&gt; f.Litres.Value)</c>.
    /// </summary>
    /// <remarks>
    ///     Two reads: the count and the sum together, then the page — a number past the last page is the last page, and
    ///     one below the first the first. The rows are in the query's order, then by the row's key.
    /// </remarks>
    /// <param name="number">Which page, counted from one.</param>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="sum">The number each row adds; a null adds nothing.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <returns>The page, with <see cref="RowPage{T, TSum}.Sum" />: 0 for no rows.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is below one.</exception>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose totals would lock nothing.</exception>
    public Task<RowPage<TEntity, decimal>> Paginate(
        int number, int size, Expression<Func<TEntity, decimal?>> sum, CancellationToken cancellationToken = default) =>
        Summed(number, size, sum, new Func<IEnumerable<TEntity>, Func<TEntity, decimal?>, decimal?>(Enumerable.Sum).Method, cancellationToken);

    /// <inheritdoc cref="Paginate(int, int, Expression{Func{TEntity, decimal?}}, CancellationToken)" />
    public Task<RowPage<TEntity, int>> Paginate(
        int number, int size, Expression<Func<TEntity, int?>> sum, CancellationToken cancellationToken = default) =>
        Summed(number, size, sum, new Func<IEnumerable<TEntity>, Func<TEntity, int?>, int?>(Enumerable.Sum).Method, cancellationToken);

    /// <inheritdoc cref="Paginate(int, int, Expression{Func{TEntity, decimal?}}, CancellationToken)" />
    public Task<RowPage<TEntity, long>> Paginate(
        int number, int size, Expression<Func<TEntity, long?>> sum, CancellationToken cancellationToken = default) =>
        Summed(number, size, sum, new Func<IEnumerable<TEntity>, Func<TEntity, long?>, long?>(Enumerable.Sum).Method, cancellationToken);

    /// <inheritdoc cref="Paginate(int, int, Expression{Func{TEntity, decimal?}}, CancellationToken)" />
    public Task<RowPage<TEntity, double>> Paginate(
        int number, int size, Expression<Func<TEntity, double?>> sum, CancellationToken cancellationToken = default) =>
        Summed(number, size, sum, new Func<IEnumerable<TEntity>, Func<TEntity, double?>, double?>(Enumerable.Sum).Method, cancellationToken);

    // The count and the sum in one read, the page clamped to them, then its rows.
    private async Task<RowPage<TEntity, TSum>> Summed<TSum>(
        int number, int size, Expression<Func<TEntity, TSum?>> sum, MethodInfo enumerableSum, CancellationToken cancellationToken)
        where TSum : struct
    {
        ArgumentNullException.ThrowIfNull(sum);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        RefuseAggregate(nameof(Paginate));
        var totals = await Read(
                (_, rows, token) => ListQueries.Totals(rows, sum, enumerableSum).FirstOrDefaultAsync(token),
                cancellationToken)
            .ConfigureAwait(false);
        var page = RowPaging.Clamped(number, size, totals.Key);
        var rows = await Window((page - 1) * size, size).RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken).ConfigureAwait(false);
        return new RowPage<TEntity, TSum>(rows, totals.Key, page, size, totals.Value ?? default);
    }
}
