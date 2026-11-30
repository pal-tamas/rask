using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

// A list's totals, worked out in the database: SUM, AVG, MIN and MAX of one column, the rows never read.
// A value object's number is its .Value — `f => f.Litres.Value` — which a query reads straight from its column.
public partial class ModelQuery<TEntity>
{
    /// <summary>The sum of <paramref name="value" /> over the rows; 0 when there are none. Nulls are left out.</summary>
    /// <param name="value">The number each row adds: <c>o =&gt; o.Quantity</c>, <c>f =&gt; f.Litres.Value</c>.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose total would lock nothing.</exception>
    public async Task<int> Sum(Expression<Func<TEntity, int?>> value, CancellationToken cancellationToken = default) =>
        await Total(nameof(Sum), value, static (q, v, ct) => q.SumAsync(v, ct), cancellationToken).ConfigureAwait(false) ?? 0;

    /// <inheritdoc cref="Sum(Expression{Func{TEntity, int?}}, CancellationToken)" />
    public async Task<long> Sum(Expression<Func<TEntity, long?>> value, CancellationToken cancellationToken = default) =>
        await Total(nameof(Sum), value, static (q, v, ct) => q.SumAsync(v, ct), cancellationToken).ConfigureAwait(false) ?? 0;

    /// <inheritdoc cref="Sum(Expression{Func{TEntity, int?}}, CancellationToken)" />
    public async Task<decimal> Sum(Expression<Func<TEntity, decimal?>> value, CancellationToken cancellationToken = default) =>
        await Total(nameof(Sum), value, static (q, v, ct) => q.SumAsync(v, ct), cancellationToken).ConfigureAwait(false) ?? 0;

    /// <inheritdoc cref="Sum(Expression{Func{TEntity, int?}}, CancellationToken)" />
    public async Task<double> Sum(Expression<Func<TEntity, double?>> value, CancellationToken cancellationToken = default) =>
        await Total(nameof(Sum), value, static (q, v, ct) => q.SumAsync(v, ct), cancellationToken).ConfigureAwait(false) ?? 0;

    /// <summary>The mean of <paramref name="value" /> over the rows; null when there are none. Nulls are left out.</summary>
    /// <param name="value">Each row's number: <c>o =&gt; o.Quantity</c>, <c>f =&gt; f.Litres.Value</c>.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose total would lock nothing.</exception>
    public Task<double?> Average(Expression<Func<TEntity, int?>> value, CancellationToken cancellationToken = default) =>
        Total(nameof(Average), value, static (q, v, ct) => q.AverageAsync(v, ct), cancellationToken);

    /// <inheritdoc cref="Average(Expression{Func{TEntity, int?}}, CancellationToken)" />
    public Task<double?> Average(Expression<Func<TEntity, long?>> value, CancellationToken cancellationToken = default) =>
        Total(nameof(Average), value, static (q, v, ct) => q.AverageAsync(v, ct), cancellationToken);

    /// <inheritdoc cref="Average(Expression{Func{TEntity, int?}}, CancellationToken)" />
    public Task<decimal?> Average(Expression<Func<TEntity, decimal?>> value, CancellationToken cancellationToken = default) =>
        Total(nameof(Average), value, static (q, v, ct) => q.AverageAsync(v, ct), cancellationToken);

    /// <inheritdoc cref="Average(Expression{Func{TEntity, int?}}, CancellationToken)" />
    public Task<double?> Average(Expression<Func<TEntity, double?>> value, CancellationToken cancellationToken = default) =>
        Total(nameof(Average), value, static (q, v, ct) => q.AverageAsync(v, ct), cancellationToken);

    /// <summary>The least <paramref name="value" /> of the rows; null when there are none.</summary>
    /// <typeparam name="TValue">A number, a date, a moment: anything the database orders.</typeparam>
    /// <param name="value">Each row's value: <c>f =&gt; f.Day</c>, <c>f =&gt; f.Litres.Value</c>.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose total would lock nothing.</exception>
    public Task<TValue?> Min<TValue>(Expression<Func<TEntity, TValue>> value, CancellationToken cancellationToken = default)
        where TValue : struct =>
        Min(AsNullable(value), cancellationToken);

    /// <inheritdoc cref="Min{TValue}(Expression{Func{TEntity, TValue}}, CancellationToken)" />
    public Task<TValue?> Min<TValue>(Expression<Func<TEntity, TValue?>> value, CancellationToken cancellationToken = default)
        where TValue : struct =>
        Total(nameof(Min), value, static (q, v, ct) => q.MinAsync(v, ct), cancellationToken);

    /// <summary>The greatest <paramref name="value" /> of the rows; null when there are none.</summary>
    /// <typeparam name="TValue">A number, a date, a moment: anything the database orders.</typeparam>
    /// <param name="value">Each row's value: <c>f =&gt; f.Day</c>, <c>f =&gt; f.Litres.Value</c>.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose total would lock nothing.</exception>
    public Task<TValue?> Max<TValue>(Expression<Func<TEntity, TValue>> value, CancellationToken cancellationToken = default)
        where TValue : struct =>
        Max(AsNullable(value), cancellationToken);

    /// <inheritdoc cref="Max{TValue}(Expression{Func{TEntity, TValue}}, CancellationToken)" />
    public Task<TValue?> Max<TValue>(Expression<Func<TEntity, TValue?>> value, CancellationToken cancellationToken = default)
        where TValue : struct =>
        Total(nameof(Max), value, static (q, v, ct) => q.MaxAsync(v, ct), cancellationToken);

    // `row => (TValue?)value`: SQL's MIN and MAX of no rows is NULL, which only a nullable value can hand back.
    private static Expression<Func<TEntity, TValue?>> AsNullable<TValue>(Expression<Func<TEntity, TValue>> value)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(value);
        return Expression.Lambda<Func<TEntity, TValue?>>(Expression.Convert(value.Body, typeof(TValue?)), value.Parameters);
    }

    // One aggregate of one column, on a context of its own; refused for a locked read, as a count is.
    private Task<TResult> Total<TValue, TResult>(
        string terminal,
        Expression<Func<TEntity, TValue>> value,
        Func<IQueryable<TEntity>, Expression<Func<TEntity, TValue>>, CancellationToken, Task<TResult>> total,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(value);
        RefuseAggregate(terminal);
        return Read((_, rows, token) => total(rows, value, token), cancellationToken);
    }
}
