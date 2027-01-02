using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Rask.Data;

// What every list page writes: a page of its rows, the order its address names, the filters it was given, a lookup.
public partial class ModelQuery<TEntity>
{
    /// <summary>
    ///     Orders the query by <paramref name="keySelector" /> in <paramref name="direction" />, replacing any ordering
    ///     already applied: <c>Supplier.OrderBy(s =&gt; s.Name, Dir)</c> for a page's <c>[QueryParam] SortDirection Dir</c>.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction" /> is neither of the two.</exception>
    public ModelQuery<TEntity> OrderBy<TKey>(Expression<Func<TEntity, TKey>> keySelector, SortDirection direction) =>
        direction switch
        {
            SortDirection.Ascending => OrderBy(keySelector),
            SortDirection.Descending => OrderByDescending(keySelector),
            _ => throw Undirected(direction),
        };

    /// <summary>Refused as it is compiled: select the row the page shows first, <c>.Select(Row).OrderBy(Sort, Dir)</c>.</summary>
    /// <param name="name">What the address names.</param>
    /// <param name="direction">The direction.</param>
    /// <returns>Nothing: it does not compile.</returns>
#pragma warning disable S1133 // refused for good, not on its way out
    [Obsolete(ListQueryableExtensions.SelectFirst, true)]
#pragma warning restore S1133
    [System.ComponentModel.EditorBrowsable(System.ComponentModel.EditorBrowsableState.Never)]
    public ModelQuery<TEntity> OrderBy(string? name, SortDirection direction) =>
        throw new NotSupportedException(ListQueryableExtensions.SelectFirst);

    /// <summary>Adds a secondary ordering by <paramref name="keySelector" /> in <paramref name="direction" />.</summary>
    /// <exception cref="InvalidOperationException">Nothing has been ordered yet.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="direction" /> is neither of the two.</exception>
    public ModelQuery<TEntity> ThenBy<TKey>(Expression<Func<TEntity, TKey>> keySelector, SortDirection direction) =>
        direction switch
        {
            SortDirection.Ascending => ThenBy(keySelector),
            SortDirection.Descending => ThenByDescending(keySelector),
            _ => throw Undirected(direction),
        };

    /// <summary>
    ///     Every row when <paramref name="value" /> is null, empty or only spaces; else the rows <paramref name="predicate" /> lets through:
    ///     <c>.Where(Name, (d, name) =&gt; d.Name.Value.Contains(name))</c>.
    /// </summary>
    /// <remarks>
    ///     For what a reader may leave out of a filter. What a row must always meet, whose it is or what the page is about, is a plain
    ///     <c>Where(d =&gt; …)</c>. Neither opens the tenant's filter or an aggregate's gates.
    /// </remarks>
    /// <param name="value">The text, as the page read it from its address or a field.</param>
    /// <param name="predicate">Which rows it lets through; the text comes to it trimmed.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    public ModelQuery<TEntity> Where(string? value, Expression<Func<TEntity, string, bool>> predicate) =>
        LeftOut(GivenFilter.OfText(value, predicate));

    /// <summary>
    ///     Every row when <paramref name="value" /> is null or a list with nothing in it; else the rows <paramref name="predicate" /> lets
    ///     through: <c>.Where(Drivers, (f, drivers) =&gt; drivers.Contains(f.DriverId))</c>.
    /// </summary>
    /// <typeparam name="TValue">The value: a value object, a list, anything held by reference.</typeparam>
    /// <param name="value">The value, or null for none.</param>
    /// <param name="predicate">Which rows it lets through.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    /// <inheritdoc cref="Where(string, Expression{Func{TEntity, string, bool}})" path="/remarks" />
    public ModelQuery<TEntity> Where<TValue>(TValue? value, Expression<Func<TEntity, TValue, bool>> predicate)
        where TValue : class =>
        LeftOut(GivenFilter.Of(value, predicate));

    /// <summary>
    ///     Every row when <paramref name="value" /> is null; else the rows <paramref name="predicate" /> lets through:
    ///     <c>.Where(Company, (d, company) =&gt; d.CompanyId == company)</c>.
    /// </summary>
    /// <typeparam name="TValue">The value: a number, a date, an enum, a typed id.</typeparam>
    /// <param name="value">The value, or null for none.</param>
    /// <param name="predicate">Which rows it lets through.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    /// <inheritdoc cref="Where(string, Expression{Func{TEntity, string, bool}})" path="/remarks" />
    public ModelQuery<TEntity> Where<TValue>(TValue? value, Expression<Func<TEntity, TValue, bool>> predicate)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return LeftOut(value is { } held ? GivenFilter.Of(held, predicate) : null);
    }

    /// <summary>
    ///     Page <paramref name="number" /> of the rows, <paramref name="size" /> to a page, and how many rows there are in
    ///     all: <c>await Supplier.OrderBy(s =&gt; s.Name).Paginate(Page ?? 1, 15)</c>.
    /// </summary>
    /// <param name="number">Which page, counted from one; below one is the first.</param>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <returns>The page: its rows, the total, its number and its size.</returns>
    /// <remarks>
    ///     <para>
    ///         The rows are read in the query's order, then by the row's key — unless the order already ends with it — so
    ///         rows that tie on the order keep one place between reads and no row is on two pages. A query with no order
    ///         is read by its key.
    ///     </para>
    ///     <para>
    ///         The page and the count are two reads, each on a short context of its own; the count is left out when the
    ///         page can say it — a page that is not full and not past the end is the last one.
    ///     </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is below one.</exception>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose count would lock nothing.</exception>
    public Task<RowPage<TEntity>> Paginate(int number, int size, CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(Paginate));
        return RowPaging.Read(number, size, skip => Window(skip, size).RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken), () => Count(cancellationToken));
    }

    /// <summary>
    ///     The rows as a lookup of <paramref name="key" /> to <paramref name="value" />, reading those two columns alone:
    ///     <c>await Vehicle.Where(v =&gt; v.Active).ToDictionary(v =&gt; v.Id, v =&gt; v.Plate)</c>.
    /// </summary>
    /// <typeparam name="TKey">What a row is looked up by.</typeparam>
    /// <typeparam name="TValue">What the lookup holds for it.</typeparam>
    /// <param name="key">What each row is looked up by. Runs in the database.</param>
    /// <param name="value">What the lookup holds for each row. Runs in the database.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <returns>The lookup.</returns>
    /// <exception cref="ArgumentException">Two rows share a key — look up by one that tells them apart.</exception>
    public Task<IReadOnlyDictionary<TKey, TValue>> ToDictionary<TKey, TValue>(
        Expression<Func<TEntity, TKey>> key,
        Expression<Func<TEntity, TValue>> value,
        CancellationToken cancellationToken = default)
        where TKey : notnull
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(value);
        var pair = Pair(key, value);
        return Read(
            async (_, rows, token) =>
            {
                var pairs = await rows.Select(pair).ToListAsync(token).ConfigureAwait(false);
                return (IReadOnlyDictionary<TKey, TValue>)pairs.ToDictionary(static p => p.Key, static p => p.Value);
            },
            cancellationToken);
    }

    // Narrowed by a filter that was given, or as it was; either way one of its filters may be left out from here on.
    private ModelQuery<TEntity> LeftOut(Expression<Func<TEntity, bool>>? given) =>
        new(given is null ? _compose : Where(given)._compose, _ordered, _unrankedSearch, _forUpdate, _archived) { LeavesOut = true };

    // The rows of one page: the query's order made total by the key, from the row `skip` on.
    internal ModelQuery<TEntity> Window(int skip, int size) =>
        Then(q => RowPaging.Stable(q).Skip(skip).Take(size), ordered: true);

    // row => new KeyValuePair<TKey, TValue>(key, value), over the key's row parameter: the two columns and nothing else.
    internal static Expression<Func<TEntity, KeyValuePair<TKey, TValue>>> Pair<TKey, TValue>(
        Expression<Func<TEntity, TKey>> key, Expression<Func<TEntity, TValue>> value)
    {
        var row = key.Parameters[0];
        Expression<Func<TKey, TValue, KeyValuePair<TKey, TValue>>> made = (k, v) => new KeyValuePair<TKey, TValue>(k, v);
        return Expression.Lambda<Func<TEntity, KeyValuePair<TKey, TValue>>>(
            Expression.New(((NewExpression)made.Body).Constructor!, key.Body, ReplacingExpressionVisitor.Replace(value.Parameters[0], row, value.Body)),
            row);
    }

    private static ArgumentOutOfRangeException Undirected(SortDirection direction) =>
        new(nameof(direction), direction, "A sort runs SortDirection.Ascending or SortDirection.Descending.");
}
