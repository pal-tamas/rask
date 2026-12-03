using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

/// <summary>
///     What a list page's filters and order say, as the LINQ a query composes: a stretch of time on the app's wall clock, a
///     column among chosen values, an order the address names, the totals under the table and the values a filter offers.
///     The model query's steps and the queryable's extensions both build from here, so the two say the same thing.
/// </summary>
internal static class ListQueries
{
    private static readonly PropertyInfo MomentUtc = typeof(Moment).GetProperty(nameof(Moment.Utc))!;

    private static readonly PropertyInfo DayValue = typeof(Day).GetProperty(nameof(Day.Value))!;

    /// <summary>
    ///     The rows whose <paramref name="when" /> falls from <paramref name="from" /> to <paramref name="to" />, both
    ///     included, on the wall clock of <see cref="Clock.Zone" />; null when neither side is given.
    /// </summary>
    /// <exception cref="ArgumentException"><typeparamref name="TWhen" /> is not a moment, a day or a <see cref="DateOnly" />.</exception>
    internal static Expression<Func<T, bool>>? Between<T, TWhen>(
        Expression<Func<T, TWhen>> when, DateOnly? from, TimeOnly? fromTime, DateOnly? to, TimeOnly? toTime)
    {
        ArgumentNullException.ThrowIfNull(when);
        if (typeof(Moment).IsAssignableFrom(typeof(TWhen)))
        {
            var (start, end) = WallWindow.Of(from, fromTime, to, toTime, Clock.Zone);
            var utc = Expression.Property(when.Body, MomentUtc);
            return Both<T>(
                when.Parameters[0],
                start is { } first ? On(utc, (DateTimeOffset instant) => instant >= first) : null,
                end is { } past ? On(utc, (DateTimeOffset instant) => instant < past) : null);
        }

        if (typeof(Day).IsAssignableFrom(typeof(TWhen)) || typeof(TWhen) == typeof(DateOnly))
        {
            var day = typeof(TWhen) == typeof(DateOnly) ? when.Body : Expression.Property(when.Body, DayValue);
            return Both<T>(
                when.Parameters[0],
                from is { } first ? On(day, (DateOnly d) => d >= first) : null,
                to is { } last ? On(day, (DateOnly d) => d <= last) : null);
        }

        if (typeof(TWhen) == typeof(DateOnly?))
        {
            return Both<T>(
                when.Parameters[0],
                from is { } first ? On(when.Body, (DateOnly? d) => d >= first) : null,
                to is { } last ? On(when.Body, (DateOnly? d) => d <= last) : null);
        }

        throw new ArgumentException(
            $"FilterBetween reads a moment (a Moment value object), a day (a Day value object) or a DateOnly; '{when.Body}' is a "
            + $"{typeof(TWhen).Name}.",
            nameof(when));
    }

    /// <summary>The rows whose <paramref name="key" /> is one of <paramref name="values" />; null for none or no values.</summary>
    internal static Expression<Func<T, bool>>? AnyOf<T, TKey>(Expression<Func<T, TKey>> key, IEnumerable<TKey>? values)
    {
        ArgumentNullException.ThrowIfNull(key);
        List<TKey> chosen = values is null ? [] : [.. values];
        return chosen.Count == 0
            ? null
            : Expression.Lambda<Func<T, bool>>(On(key.Body, (TKey value) => chosen.Contains(value)), key.Parameters);
    }

    /// <summary>The rows whose nullable <paramref name="key" /> holds one of <paramref name="values" />; null for none.</summary>
    internal static Expression<Func<T, bool>>? AnyOf<T, TKey>(Expression<Func<T, TKey?>> key, IEnumerable<TKey>? values)
        where TKey : struct =>
        AnyOf<T, TKey?>(key, values?.Select(static value => (TKey?)value));

    /// <summary>
    ///     <paramref name="rows" /> in the order <paramref name="sort" /> names among <paramref name="columns" />, the way
    ///     <paramref name="direction" /> says; in <paramref name="byDefault" />'s own direction when it names none of them.
    /// </summary>
    internal static IOrderedQueryable<T> Sorted<T>(
        IQueryable<T> rows,
        string? sort,
        string? direction,
        Expression<Func<T, object?>> byDefault,
        SortDirection defaultDirection,
        IEnumerable<(string Name, Expression<Func<T, object?>> Key)> columns)
    {
        ArgumentNullException.ThrowIfNull(byDefault);
        ArgumentNullException.ThrowIfNull(columns);
        var asked = sort?.Trim();
        foreach (var (name, key) in columns)
        {
            if (string.Equals(name, asked, StringComparison.OrdinalIgnoreCase))
            {
                return By(rows, key ?? throw new ArgumentException($"The column '{name}' orders by nothing.", nameof(columns)), SortDirection.Of(direction));
            }
        }

        return By(rows, byDefault, defaultDirection);
    }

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

    /// <summary>The values <paramref name="key" /> holds over the rows, each once, none left out but null.</summary>
    internal static IQueryable<TKey> Occurring<T, TKey>(IQueryable<T> rows, Expression<Func<T, TKey?>> key)
        where TKey : struct =>
        rows.Select(key).Where(value => value != null).Select(value => value!.Value).Distinct();

    /// <summary>The values <paramref name="key" /> holds over the rows, each once; a null among them is the caller's to drop.</summary>
    internal static IQueryable<TKey> Occurring<T, TKey>(IQueryable<T> rows, Expression<Func<T, TKey>> key) =>
        rows.Select(key).Distinct();

    private static IOrderedQueryable<T> By<T>(IQueryable<T> rows, Expression<Func<T, object?>> key, SortDirection direction) =>
        direction == SortDirection.Descending ? rows.OrderByDescending(key) : rows.OrderBy(key);

    // A test of one value, put on the row's own expression of it: `template`'s parameter replaced by `value`.
    private static Expression On<TValue>(Expression value, Expression<Func<TValue, bool>> template) =>
        ReplacingExpressionVisitor.Replace(template.Parameters[0], value, template.Body);

    private static Expression<Func<T, bool>>? Both<T>(ParameterExpression row, Expression? first, Expression? second)
    {
        if (first is null || second is null)
        {
            return (first ?? second) is { } only ? Expression.Lambda<Func<T, bool>>(only, row) : null;
        }

        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(first, second), row);
    }

    // Enumerable.Count over a group, taken from a delegate the trimmer can follow.
    private static class Counting<T>
    {
        internal static readonly MethodInfo Count = new Func<IEnumerable<T>, int>(Enumerable.Count).Method;
    }
}
