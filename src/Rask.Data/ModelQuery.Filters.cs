using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

// A list page's filters, its order and its totals, each one step: FilterBetween, FilterIn, SortBy, Paginate with a sum, Distinct.
public partial class ModelQuery<TEntity>
{
    /// <summary>
    ///     The rows whose <paramref name="when" /> falls on the days from <paramref name="from" /> to <paramref name="to" />,
    ///     both included, on the wall clock of <see cref="Clock.Zone" />: <c>Fueling.FilterBetween(f =&gt; f.Moment, From, To)</c>.
    ///     A side left out (null) is open; neither given filters nothing.
    /// </summary>
    /// <typeparam name="TWhen">A <see cref="Moment" /> or <see cref="Day" /> value object, or a <see cref="DateOnly" />.</typeparam>
    /// <param name="when">The column the window is of.</param>
    /// <param name="from">The first day, or null.</param>
    /// <param name="to">The last day, included, or null.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TWhen" /> is none of the three.</exception>
    public ModelQuery<TEntity> FilterBetween<TWhen>(Expression<Func<TEntity, TWhen>> when, DateOnly? from, DateOnly? to) =>
        FilterBetween(when, from, null, to, null);

    /// <summary>
    ///     The rows whose <paramref name="when" /> falls from <paramref name="fromTime" /> on <paramref name="from" /> to the
    ///     end of the minute <paramref name="toTime" /> on <paramref name="to" />, on the wall clock of <see cref="Clock.Zone" />:
    ///     <c>.FilterBetween(f =&gt; f.Moment, From, FromTime, To, ToTime)</c>. A time left out is the whole day; a day column
    ///     reads the days alone.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         A moment is compared as the instant it is, kept as UTC or as the wall clock alike. The end is the wall
    ///         clock's next minute, made an instant only then: a window from <c>02:00</c> to <c>02:59</c> on the night the
    ///         clocks go back holds both passes of the repeated hour, and one inside the hour skipped in spring holds nothing.
    ///     </para>
    /// </remarks>
    /// <typeparam name="TWhen">A <see cref="Moment" /> or <see cref="Day" /> value object, or a <see cref="DateOnly" />.</typeparam>
    /// <param name="when">The column the window is of.</param>
    /// <param name="from">The first day, or null.</param>
    /// <param name="fromTime">The time the first day starts at, to the minute; midnight when null.</param>
    /// <param name="to">The last day, included, or null.</param>
    /// <param name="toTime">The last minute of the last day, included; the whole day when null.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    /// <exception cref="ArgumentException"><typeparamref name="TWhen" /> is none of the three.</exception>
    public ModelQuery<TEntity> FilterBetween<TWhen>(
        Expression<Func<TEntity, TWhen>> when, DateOnly? from, TimeOnly? fromTime, DateOnly? to, TimeOnly? toTime) =>
        ListQueries.Between(when, from, fromTime, to, toTime) is { } inside ? Where(inside) : this;

    /// <summary>
    ///     The rows whose <paramref name="key" /> is one of <paramref name="values" />, an <c>IN</c> in the SQL (<c>= ANY</c> on PostgreSQL):
    ///     <c>.FilterIn(f =&gt; f.CompanyId, Companies)</c>. No values (null or empty) filters nothing.
    /// </summary>
    /// <typeparam name="TKey">What the rows are chosen by.</typeparam>
    /// <param name="key">The column.</param>
    /// <param name="values">The values chosen, or null for none.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    public ModelQuery<TEntity> FilterIn<TKey>(Expression<Func<TEntity, TKey>> key, IEnumerable<TKey>? values) =>
        ListQueries.AnyOf(key, values) is { } chosen ? Where(chosen) : this;

    /// <summary>
    ///     The rows whose nullable <paramref name="key" /> holds one of <paramref name="values" />:
    ///     <c>.FilterIn(f =&gt; f.DriverId, Drivers)</c> for a <c>DriverId?</c> column. No values filters nothing; a row
    ///     holding none is not among the chosen.
    /// </summary>
    /// <typeparam name="TKey">What the rows are chosen by.</typeparam>
    /// <param name="key">The column.</param>
    /// <param name="values">The values chosen, or null for none.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    public ModelQuery<TEntity> FilterIn<TKey>(Expression<Func<TEntity, TKey?>> key, IEnumerable<TKey>? values)
        where TKey : struct =>
        ListQueries.AnyOf(key, values) is { } chosen ? Where(chosen) : this;

    /// <summary>
    ///     Orders the rows as the address names, replacing any order already applied:
    ///     <c>.SortBy(Sort, Dir, f =&gt; f.Name, ("city", f =&gt; f.City), ("since", f =&gt; f.Since))</c>.
    ///     <paramref name="sort" /> picks a column by its name (in any case), run the way <paramref name="direction" />
    ///     says (<c>desc</c> backwards); a name none of them has, or none, orders by <paramref name="byDefault" />, ascending.
    /// </summary>
    /// <remarks>Then by the row's key, so rows that tie keep one place and no row is on two pages.</remarks>
    /// <param name="sort">The column's name, as the address keeps it: <c>[QueryParam("sort")] string? Sort</c>.</param>
    /// <param name="direction">The direction, as the address keeps it: <c>[QueryParam("dir")] string? Dir</c>.</param>
    /// <param name="byDefault">The order when the address names no column.</param>
    /// <param name="columns">Each column's name and what it orders by: <c>("driver", f =&gt; f.Driver.Name)</c>.</param>
    /// <returns>The query, ordered.</returns>
    public ModelQuery<TEntity> SortBy(
        string? sort, string? direction, Expression<Func<TEntity, object?>> byDefault, params (string Name, Expression<Func<TEntity, object?>> Key)[] columns) =>
        SortBy(sort, direction, byDefault, SortDirection.Ascending, columns);

    /// <summary>
    ///     Orders the rows as the address names, as the other <c>SortBy</c>; with no column named, by
    ///     <paramref name="byDefault" /> in <paramref name="defaultDirection" />:
    ///     <c>.SortBy(Sort, Dir, f =&gt; f.Moment, SortDirection.Descending, ("driver", f =&gt; f.Driver.Name))</c> — the newest first.
    /// </summary>
    /// <remarks>Then by the row's key, so rows that tie keep one place and no row is on two pages.</remarks>
    /// <param name="sort">The column's name, as the address keeps it.</param>
    /// <param name="direction">The direction, as the address keeps it.</param>
    /// <param name="byDefault">The order when the address names no column.</param>
    /// <param name="defaultDirection">The way that order runs.</param>
    /// <param name="columns">Each column's name and what it orders by.</param>
    /// <returns>The query, ordered.</returns>
    public ModelQuery<TEntity> SortBy(
        string? sort,
        string? direction,
        Expression<Func<TEntity, object?>> byDefault,
        SortDirection defaultDirection,
        params (string Name, Expression<Func<TEntity, object?>> Key)[] columns)
    {
        ArgumentNullException.ThrowIfNull(byDefault);
        ArgumentNullException.ThrowIfNull(columns);
        return Then(q => RowPaging.Stable(ListQueries.Sorted(q, sort, direction, byDefault, defaultDirection, columns)), ordered: true);
    }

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

    /// <summary>
    ///     The values <paramref name="key" /> holds over the rows, each once: what a filter offers to choose from —
    ///     <c>await Fueling.All.Distinct(f =&gt; f.DriverId)</c>. A row holding none adds nothing.
    /// </summary>
    /// <typeparam name="TKey">The values.</typeparam>
    /// <param name="key">The column.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <returns>The values, one read of <c>SELECT DISTINCT</c>.</returns>
    /// <remarks>
    ///     Keyed, as Rails' <c>distinct.pluck(:driver_id)</c>: the one column's values, never rows — there is no
    ///     parameterless <c>Distinct()</c> of rows on a model query.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>.</exception>
    public Task<IReadOnlySet<TKey>> Distinct<TKey>(Expression<Func<TEntity, TKey?>> key, CancellationToken cancellationToken = default)
        where TKey : struct
    {
        ArgumentNullException.ThrowIfNull(key);
        RefuseAggregate(nameof(Distinct));
        return Read(
            async (_, rows, token) => (IReadOnlySet<TKey>)(await ListQueries.Distinct(rows, key).ToListAsync(token).ConfigureAwait(false)).ToHashSet(),
            cancellationToken);
    }

    /// <inheritdoc cref="Distinct{TKey}(Expression{Func{TEntity, Nullable{TKey}}}, CancellationToken)" />
    public Task<IReadOnlySet<TKey>> Distinct<TKey>(Expression<Func<TEntity, TKey>> key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(key);
        RefuseAggregate(nameof(Distinct));
        return Read(
            async (_, rows, token) =>
                (IReadOnlySet<TKey>)(await ListQueries.Distinct(rows, key).ToListAsync(token).ConfigureAwait(false)).Where(static value => value is not null).ToHashSet(),
            cancellationToken);
    }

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
