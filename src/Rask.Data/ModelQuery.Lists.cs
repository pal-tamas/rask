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
    ///     Applies <paramref name="apply" /> only when a text was given — <c>.When(Name, (q, name) =&gt; q.Where(s =&gt;
    ///     s.Name.Contains(name)))</c> — and hands it the text trimmed. Null, empty or only spaces is not given: the query
    ///     is left as it is.
    /// </summary>
    /// <param name="value">The text, as the page read it from its address or a field.</param>
    /// <param name="apply">What the text does to the query; it gets the text trimmed.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    public ModelQuery<TEntity> When(string? value, Func<ModelQuery<TEntity>, string, ModelQuery<TEntity>> apply)
    {
        ArgumentNullException.ThrowIfNull(apply);
        return string.IsNullOrWhiteSpace(value) ? this : apply(this, value.Trim());
    }

    /// <summary>
    ///     Applies <paramref name="apply" /> only when <paramref name="value" /> was given (is not null):
    ///     <c>.When(Category, (q, c) =&gt; q.Where(p =&gt; p.Category == c))</c>.
    /// </summary>
    /// <typeparam name="TValue">The value: a value object, a list, anything held by reference.</typeparam>
    /// <param name="value">The value, or null for none.</param>
    /// <param name="apply">What the value does to the query.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    public ModelQuery<TEntity> When<TValue>(TValue? value, Func<ModelQuery<TEntity>, TValue, ModelQuery<TEntity>> apply)
        where TValue : class
    {
        ArgumentNullException.ThrowIfNull(apply);
        return value is null ? this : apply(this, value);
    }

    /// <summary>
    ///     Applies <paramref name="apply" /> only when <paramref name="value" /> has a value:
    ///     <c>.When(From, (q, from) =&gt; q.Where(f =&gt; f.Day &gt;= from))</c>.
    /// </summary>
    /// <typeparam name="TValue">The value: a number, a date, an enum, a typed id.</typeparam>
    /// <param name="value">The value, or null for none.</param>
    /// <param name="apply">What the value does to the query.</param>
    /// <returns>The query, narrowed or as it was.</returns>
    public ModelQuery<TEntity> When<TValue>(TValue? value, Func<ModelQuery<TEntity>, TValue, ModelQuery<TEntity>> apply)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(apply);
        return value is { } given ? apply(this, given) : this;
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
