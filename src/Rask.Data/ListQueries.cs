using System.Linq.Expressions;
using System.Reflection;

namespace Rask.Data;

/// <summary>The totals under a list, as the LINQ a query composes.</summary>
internal static class ListQueries
{
    /// <summary>How many rows there are, and what <paramref name="sum" /> adds up to over them: one read.</summary>
    /// <param name="rows">The rows, in any order: a total has none.</param>
    /// <param name="sum">The number each row adds.</param>
    /// <param name="enumerableSum">LINQ's <c>Sum</c> of that number's type, which the database's <c>SUM</c> is.</param>
    internal static IQueryable<KeyValuePair<int, TSum?>> Totals<T, TSum>(
        IQueryable<T> rows, Expression<Func<T, TSum?>> sum, MethodInfo enumerableSum)
        where TSum : struct
    {
        ArgumentNullException.ThrowIfNull(sum);
        var all = Expression.Parameter(typeof(IGrouping<int, T>), "all");
        Expression<Func<int, TSum?, KeyValuePair<int, TSum?>>> made = (count, summed) => new KeyValuePair<int, TSum?>(count, summed);
        var totals = Expression.Lambda<Func<IGrouping<int, T>, KeyValuePair<int, TSum?>>>(
            Expression.New(
                ((NewExpression)made.Body).Constructor!,
                Expression.Call(Counting<T>.Count, all),
                Expression.Call(enumerableSum, all, sum)),
            all);
        return rows.GroupBy(_ => 1).Select(totals);
    }

    // Enumerable.Count over a group, taken from a delegate the trimmer can follow.
    private static class Counting<T>
    {
        internal static readonly MethodInfo Count = new Func<IEnumerable<T>, int>(Enumerable.Count).Method;
    }
}
