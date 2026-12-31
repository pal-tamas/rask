using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>
///     A page of a list read from the database: its order made total by the row's key, so no row is on two pages, and
///     the count read only when the page cannot say it.
/// </summary>
internal static class RowPaging
{
    /// <summary>Reads page <paramref name="number" /> of <paramref name="size" /> rows, and how many there are in all.</summary>
    /// <param name="number">The page asked for; below one is the first.</param>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="window">Reads the rows of the page it is given the first row of, counted from none: the skip.</param>
    /// <param name="count">Counts every row, on a context of its own.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size" /> is below one, or the page starts past the last row a query can skip to.
    /// </exception>
    internal static async Task<RowPage<T>> Read<T>(int number, int size, Func<int, Task<List<T>>> window, Func<Task<int>> count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        var page = Math.Max(number, 1);
        var skip = (long)(page - 1) * size;
        if (skip > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "The page starts past the last row a query can skip to.");
        }

        var rows = await window((int)skip).ConfigureAwait(false);
        var total = rows.Count < size && (rows.Count > 0 || page == 1)
            ? (int)skip + rows.Count
            : await count().ConfigureAwait(false);

        // A page past the last — an address kept from before a filter narrowed the list — is the last page.
        if (rows.Count == 0 && Clamped(page, size, total) is var last && last < page)
        {
            page = last;
            rows = total == 0 ? rows : await window((page - 1) * size).ConfigureAwait(false);
        }

        return new RowPage<T>(rows, total, page, size);
    }

    /// <summary>Page <paramref name="number" /> kept within the pages <paramref name="total" /> rows fill: the first at least, the last at most.</summary>
    /// <param name="number">The page asked for.</param>
    /// <param name="size">How many rows a page holds, at least one.</param>
    /// <param name="total">How many rows there are.</param>
    internal static int Clamped(int number, int size, int total)
    {
        var pages = Math.Max(1, (int)(((long)total + size - 1) / size));
        return Math.Clamp(number, 1, pages);
    }

    /// <summary>
    ///     <paramref name="rows" /> in an order no two rows share: the order they have, then by the key — unless that
    ///     order already ends with it — or by the key alone when they have none.
    /// </summary>
    internal static IQueryable<T> Stable<T>(IQueryable<T> rows) =>
        StableRows<T>(rows.Expression) is var stable && ReferenceEquals(stable, rows.Expression)
            ? rows
            : rows.Provider.CreateQuery<T>(stable);

    /// <inheritdoc cref="Stable{T}(IQueryable{T})" />
    internal static Expression StableRows<T>(Expression rows)
    {
        if (KeyOf<T>(rows) is not { } key)
        {
            return rows;
        }

        var last = LastOrdering(rows);
        if (last is not null && EndsWith(last, key))
        {
            return rows;
        }

        // Each key property follows the order there is, where it is in the chain — a Where after an OrderBy keeps it.
        var row = Expression.Parameter(typeof(T), "row");
        var ordered = last ?? rows;
        var opening = last is null;
        foreach (var property in key.Properties)
        {
            var by = Expression.Quote(Expression.Lambda<Func<T, object>>(Expression.Convert(Of(row, property), typeof(object)), row));
            ordered = Expression.Call(opening ? Ordering<T>.OrderBy : Ordering<T>.ThenBy, ordered, by);
            opening = false;
        }

        return last is null ? ordered : new Replacing(last, ordered).Visit(rows)!;
    }

    /// <summary>
    ///     <paramref name="rows" /> with <paramref name="key" /> as the next thing they are ordered by, after the order they have, wherever a filter
    ///     put on since stands; null where nothing orders them.
    /// </summary>
    internal static IQueryable<T>? Continued<T, TKey>(IQueryable<T> rows, Expression<Func<T, TKey>> key, bool descending)
    {
        if (LastOrdering(rows.Expression) is not { } last)
        {
            return null;
        }

        var ordered = (IOrderedQueryable<T>)rows.Provider.CreateQuery<T>(last);
        var then = (descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key)).Expression;
        return rows.Provider.CreateQuery<T>(ReferenceEquals(last, rows.Expression) ? then : new Replacing(last, then).Visit(rows.Expression)!);
    }

    // The key of the table the query reads, found at the foot of its chain of operators; null for a keyless one, and
    // where a projection made the rows something else than the table's.
    private static IReadOnlyKey? KeyOf<T>(Expression query)
    {
        while (query is MethodCallExpression { Arguments.Count: > 0 } call)
        {
            query = call.Arguments[0];
        }

        return query is EntityQueryRootExpression root && root.EntityType.ClrType == typeof(T) ? root.EntityType.FindPrimaryKey() : null;
    }

    // The ordering the query's rows come out in last — its outermost OrderBy, ThenBy or best-match order — or null when it
    // has none above its first Skip, Take or projection, which would make it another query's order.
    private static MethodCallExpression? LastOrdering(Expression query)
    {
        while (query is MethodCallExpression { Arguments.Count: > 0 } call)
        {
            if (typeof(IOrderedQueryable).IsAssignableFrom(call.Type))
            {
                return call;
            }

            if (call.Method.DeclaringType == typeof(Queryable) && call.Method.Name is not nameof(Queryable.Where))
            {
                return null;
            }

            query = call.Arguments[0];
        }

        return null;
    }

    // Whether the ordering is by the one key's property itself: `row => row.Id`, boxed or not.
    private static bool EndsWith(MethodCallExpression ordering, IReadOnlyKey key) =>
        key.Properties is [var only]
        && ordering.Arguments is [_, var quoted]
        && Unquoted(quoted) is LambdaExpression { Body: var body }
        && Unboxed(body) is MemberExpression { Member.Name: var name, Expression: ParameterExpression }
        && string.Equals(name, only.Name, StringComparison.Ordinal);

    private static Expression Unquoted(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Quote } quote ? quote.Operand : expression;

    private static Expression Unboxed(Expression expression) =>
        expression is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert
            ? Unboxed(convert.Operand)
            : expression;

    // The key's value on the row: its property where it has one, else EF.Property for a shadow key.
    private static Expression Of(ParameterExpression row, IReadOnlyProperty property) =>
        property.PropertyInfo is PropertyInfo clr && clr.DeclaringType!.IsAssignableFrom(row.Type)
            ? Expression.Property(row, clr)
            : StoredProperty.Of(row, property);

    // Queryable's OrderBy and ThenBy closed over the row and a boxed key, taken from delegates the trimmer can follow.
    private static class Ordering<T>
    {
        internal static readonly MethodInfo OrderBy =
            new Func<IQueryable<T>, Expression<Func<T, object>>, IOrderedQueryable<T>>(Queryable.OrderBy).Method;

        internal static readonly MethodInfo ThenBy =
            new Func<IOrderedQueryable<T>, Expression<Func<T, object>>, IOrderedQueryable<T>>(Queryable.ThenBy).Method;
    }

    // Puts one node of a query in another's place: the order's last step, followed by the key.
    private sealed class Replacing(Expression found, Expression replacement) : ExpressionVisitor
    {
        public override Expression? Visit(Expression? node) => ReferenceEquals(node, found) ? replacement : base.Visit(node);
    }
}
