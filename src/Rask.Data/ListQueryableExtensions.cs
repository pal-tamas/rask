using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     A list page's filters and order on any query of rows — a read face's <c>AsQueryable()</c>, an EF Core set:
///     <c>FilterBetween</c>, <c>FilterIn</c> and <c>SortBy</c>, the same steps a model query takes.
/// </summary>
public static class ListQueryableExtensions
{
    /// <summary>
    ///     The rows whose <paramref name="when" /> falls on the days from <paramref name="from" /> to <paramref name="to" />,
    ///     both included, on the wall clock of <see cref="Clock.Zone" />: <c>.FilterBetween(f =&gt; f.Moment, From, To)</c>. A side
    ///     left out (null) is open; neither given filters nothing.
    /// </summary>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <typeparam name="TWhen">A <see cref="Moment" /> or <see cref="Day" /> value object, or a <see cref="DateOnly" />.</typeparam>
    /// <param name="when">The column the window is of.</param>
    /// <param name="from">The first day, or null.</param>
    /// <param name="to">The last day, included, or null.</param>
    /// <returns>The rows in the window.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TWhen" /> is none of the three.</exception>
    public static IQueryable<T> FilterBetween<T, TWhen>(this IQueryable<T> rows, Expression<Func<T, TWhen>> when, DateOnly? from, DateOnly? to) =>
        rows.FilterBetween(when, from, null, to, null);

    /// <summary>
    ///     The rows whose moment <paramref name="when" /> falls from <paramref name="fromTime" /> on <paramref name="from" />
    ///     to the end of the minute <paramref name="toTime" /> on <paramref name="to" />, on the wall clock of
    ///     <see cref="Clock.Zone" />: <c>.FilterBetween(f =&gt; f.Moment, From, FromTime, To, ToTime)</c>. A time left out is the
    ///     whole day; a day column reads the days alone.
    /// </summary>
    /// <remarks>
    ///     The end is the wall clock's next minute, made an instant only then, so a window from <c>02:00</c> to
    ///     <c>02:59</c> on the night the clocks go back holds both passes of the repeated hour, and one inside the hour
    ///     skipped in spring holds nothing.
    /// </remarks>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <typeparam name="TWhen">A <see cref="Moment" /> or <see cref="Day" /> value object, or a <see cref="DateOnly" />.</typeparam>
    /// <param name="when">The column the window is of.</param>
    /// <param name="from">The first day, or null.</param>
    /// <param name="fromTime">The time the first day starts at, to the minute; midnight when null.</param>
    /// <param name="to">The last day, included, or null.</param>
    /// <param name="toTime">The last minute of the last day, included; the whole day when null.</param>
    /// <returns>The rows in the window.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TWhen" /> is none of the three.</exception>
    public static IQueryable<T> FilterBetween<T, TWhen>(
        this IQueryable<T> rows,
        Expression<Func<T, TWhen>> when, DateOnly? from, TimeOnly? fromTime, DateOnly? to, TimeOnly? toTime)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return ListQueries.Between(when, from, fromTime, to, toTime) is { } inside ? rows.Where(inside) : rows;
    }

    /// <summary>
    ///     The rows whose <paramref name="key" /> is one of <paramref name="values" />, an <c>IN</c> in the SQL (<c>= ANY</c> on PostgreSQL):
    ///     <c>.FilterIn(f =&gt; f.DriverId, Drivers)</c>. No values (null or empty) filters nothing.
    /// </summary>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <typeparam name="TKey">What the rows are chosen by.</typeparam>
    /// <param name="key">The column.</param>
    /// <param name="values">The values chosen, or null for none.</param>
    /// <returns>The rows chosen.</returns>
    public static IQueryable<T> FilterIn<T, TKey>(this IQueryable<T> rows, Expression<Func<T, TKey>> key, IEnumerable<TKey>? values)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return ListQueries.AnyOf(key, values) is { } chosen ? rows.Where(chosen) : rows;
    }

    /// <summary>
    ///     The rows whose nullable <paramref name="key" /> holds one of <paramref name="values" />:
    ///     <c>.FilterIn(f =&gt; f.DriverId, Drivers)</c> for a <c>DriverId?</c> column. No values filters nothing; a row
    ///     holding none is not among the chosen.
    /// </summary>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <typeparam name="TKey">What the rows are chosen by.</typeparam>
    /// <param name="key">The column.</param>
    /// <param name="values">The values chosen, or null for none.</param>
    /// <returns>The rows chosen.</returns>
    public static IQueryable<T> FilterIn<T, TKey>(this IQueryable<T> rows, Expression<Func<T, TKey?>> key, IEnumerable<TKey>? values)
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(rows);
        return ListQueries.AnyOf(key, values) is { } chosen ? rows.Where(chosen) : rows;
    }

    /// <summary>
    ///     The rows in the order the address names: <paramref name="sort" /> picks one of <paramref name="columns" /> by
    ///     its name (in any case), run the way <paramref name="direction" /> says (<c>desc</c> backwards); a name none of
    ///     them has, or none, orders by <paramref name="byDefault" />, ascending.
    /// </summary>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="sort">The column's name, as the address keeps it: <c>[QueryParam("sort")] string? Sort</c>.</param>
    /// <param name="direction">The direction, as the address keeps it: <c>[QueryParam("dir")] string? Dir</c>.</param>
    /// <param name="byDefault">The order when the address names no column.</param>
    /// <param name="columns">Each column's name and what it orders by: <c>("driver", f =&gt; f.Driver.Name)</c>.</param>
    /// <returns>The rows, ordered.</returns>
    public static IOrderedQueryable<T> SortBy<T>(
        this IQueryable<T> rows,
        string? sort, string? direction, Expression<Func<T, object?>> byDefault, params (string Name, Expression<Func<T, object?>> Key)[] columns) =>
        rows.SortBy(sort, direction, byDefault, SortDirection.Ascending, columns);

    /// <summary>
    ///     The rows in the order the address names, as the other <c>SortBy</c>; with no column named, by <paramref name="byDefault" /> in <paramref name="defaultDirection" /> — the newest first.
    /// </summary>
    /// <remarks>A query of a set is then ordered by its key as well, so rows that tie keep one place.</remarks>
    /// <typeparam name="T">A row.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="sort">The column's name, as the address keeps it.</param>
    /// <param name="direction">The direction, as the address keeps it.</param>
    /// <param name="byDefault">The order when the address names no column.</param>
    /// <param name="defaultDirection">The way that order runs.</param>
    /// <param name="columns">Each column's name and what it orders by.</param>
    /// <returns>The rows, ordered.</returns>
    public static IOrderedQueryable<T> SortBy<T>(
        this IQueryable<T> rows,
        string? sort,
        string? direction,
        Expression<Func<T, object?>> byDefault,
        SortDirection defaultDirection,
        params (string Name, Expression<Func<T, object?>> Key)[] columns)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return (IOrderedQueryable<T>)RowPaging.Stable(ListQueries.Sorted(rows, sort, direction, byDefault, defaultDirection, columns));
    }
}
