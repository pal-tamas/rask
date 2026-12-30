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
    ///     The rows by the column <paramref name="sort" /> names, the way <paramref name="direction" /> says, as a model
    ///     query's <c>SortBy</c>: <c>.SortBy(Sort, Dir, (DriverSort.Name, d =&gt; d.Name))</c>. Rows of one value come in the
    ///     order of their key, so no row is on two pages. Sort the rows themselves, before a <c>Select</c>: a selected row
    ///     has no key to follow.
    /// </summary>
    /// <remarks>
    ///     Unlike the model query's, it adds no tie-break by the row's key: rows that tie on the column have no fixed place,
    ///     so a page cut with <c>Skip</c> and <c>Take</c> may show one twice or miss one. End the order with
    ///     <c>.ThenBy(d =&gt; d.Id)</c>.
    /// </remarks>
    /// <typeparam name="T">A row.</typeparam>
    /// <typeparam name="TSort">The page's enum of the list's sortable columns.</typeparam>
    /// <param name="rows">The query.</param>
    /// <param name="sort">The column.</param>
    /// <param name="direction">The direction.</param>
    /// <param name="columns">Each member of <typeparamref name="TSort" /> and what it orders by; one left out is RASK245.</param>
    /// <returns>The rows, ordered.</returns>
    /// <exception cref="ArgumentException"><paramref name="sort" /> is given no column.</exception>
    public static IOrderedQueryable<T> SortBy<T, TSort>(
        this IQueryable<T> rows, TSort sort, SortDirection direction, params (TSort Column, Expression<Func<T, object?>> Key)[] columns)
        where TSort : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(columns);
        return ListQueries.Sorted(rows, sort, direction, columns);
    }
}
