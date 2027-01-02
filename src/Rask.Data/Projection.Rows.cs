using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

// What is written on the rows a query was projected to: a filter, an order, each once. The rows are records the app makes, so what is said of
// a member of one is said to the database of what the projection fills it with.
public sealed partial class Projection<TEntity, TResult>
{
    /// <summary>The rows <paramref name="predicate" /> lets through: <c>Invoice.Select(Row).Where(r =&gt; r.Paid)</c>.</summary>
    /// <param name="predicate">Which rows it lets through.</param>
    /// <returns>The rows, narrowed.</returns>
    public Projection<TEntity, TResult> Where(Expression<Func<TResult, bool>> predicate)
    {
        ArgumentNullException.ThrowIfNull(predicate);
        if (_distinct is { } distinct)
        {
            return With(_source, distinct: q => distinct(q).Where(predicate));
        }

        var made = Made(predicate);
        return With(c => _source(c).Where(made));
    }

    /// <inheritdoc cref="ModelQuery{TEntity}.Where(string, Expression{Func{TEntity, string, bool}})" />
    public Projection<TEntity, TResult> Where(string? value, Expression<Func<TResult, string, bool>> predicate) =>
        GivenFilter.OfText(value, predicate) is { } given ? Where(given) : this;

    /// <inheritdoc cref="ModelQuery{TEntity}.Where{TValue}(TValue, Expression{Func{TEntity, TValue, bool}})" />
    public Projection<TEntity, TResult> Where<TValue>(TValue? value, Expression<Func<TResult, TValue, bool>> predicate)
        where TValue : class =>
        GivenFilter.Of(value, predicate) is { } given ? Where(given) : this;

    /// <inheritdoc cref="ModelQuery{TEntity}.Where{TValue}(Nullable{TValue}, Expression{Func{TEntity, TValue, bool}})" />
    public Projection<TEntity, TResult> Where<TValue>(TValue? value, Expression<Func<TResult, TValue, bool>> predicate)
        where TValue : struct
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return value is { } held ? Where(GivenFilter.Of(held, predicate)!) : this;
    }

    /// <summary>Each row once: <c>await Invoice.Select(i =&gt; i.Currency).Distinct()</c>.</summary>
    /// <remarks>
    ///     As LINQ's, null is a value like another: <c>.Where(currency =&gt; currency != null)</c> leaves it out. The rows have no order after it.
    /// </remarks>
    /// <returns>The rows, none of them twice.</returns>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, which locks no rows made one.</exception>
    public Projection<TEntity, TResult> Distinct()
    {
        RefuseAggregate(nameof(Distinct));
        return new Projection<TEntity, TResult>(
            _source, _selector, _lockedSubject, distinct: _distinct is { } distinct ? q => distinct(q).Distinct() : static q => q.Distinct());
    }

    /// <summary>
    ///     Orders the rows by the member the address names, <c>?sort=provider</c>, whichever the reader chose:
    ///     <c>Invoice.Select(Row).OrderBy(Sort, Dir).ThenBy(i =&gt; i.Number).Paginate(Page, 15)</c>.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         Only a member of the row can be named, so the address orders by nothing the page does not show. The order takes the place of
    ///         one the query had, and the row's key decides between rows that are equal in it.
    ///     </para>
    ///     <para>
    ///         No name, or one the row has no member for, leaves the query's own order: a <c>ThenBy</c> after it then decides between
    ///         rows equal in that, and is the order where the query has none. So does a member the database cannot order by, such as one a
    ///         method of the app's works out; the log says which.
    ///     </para>
    /// </remarks>
    /// <param name="name">A member of the row, in any case, as the page's <c>[QueryParam] string? Sort</c> holds it; null for the query's own order.</param>
    /// <param name="direction">The direction, as the page's <c>[QueryParam] SortDirection Dir</c> holds it.</param>
    /// <returns>The rows, ordered.</returns>
    /// <exception cref="InvalidOperationException">It comes after <c>Distinct()</c>, whose rows are no longer the ones the projection made.</exception>
    public Projection<TEntity, TResult> OrderBy(string? name, SortDirection direction)
    {
        if (_distinct is not null)
        {
            throw new InvalidOperationException("An order named by the address comes before Distinct() — after it, write the member: .Distinct().OrderBy(row => …).");
        }

        var descending = IsDown(direction);
        if (string.IsNullOrEmpty(name) || Filled(_selector.Body, name) is not { } filled)
        {
            return With(_source, ordered: true);
        }

        var key = Expression.Lambda<Func<TEntity, object?>>(Expression.Convert(filled.Value, typeof(object)), _selector.Parameters);
        return With(
            context =>
            {
                var rows = _source(context);
                var ordered = First(rows, key, descending);
                return context is null || OrderableKeys.Take(ordered, context, _selector.ToString(), typeof(TResult), filled.Member) ? ordered : rows;
            },
            ordered: true,
            keyed: true);
    }

    /// <summary>Orders the rows by a member, in place of an order the query had: <c>Invoice.Select(Row).OrderBy(r =&gt; r.Number)</c>.</summary>
    /// <typeparam name="TKey">What they are ordered by.</typeparam>
    /// <param name="keySelector">What they are ordered by.</param>
    /// <returns>The rows, ordered.</returns>
    public Projection<TEntity, TResult> OrderBy<TKey>(Expression<Func<TResult, TKey>> keySelector) => Ordered(keySelector, false);

    /// <inheritdoc cref="OrderBy{TKey}(Expression{Func{TResult, TKey}})" />
    /// <param name="keySelector">What they are ordered by.</param>
    /// <param name="direction">Which way.</param>
    public Projection<TEntity, TResult> OrderBy<TKey>(Expression<Func<TResult, TKey>> keySelector, SortDirection direction) =>
        Ordered(keySelector, IsDown(direction));

    /// <summary>Orders the rows by a member, the last first, in place of an order the query had.</summary>
    /// <typeparam name="TKey">What they are ordered by.</typeparam>
    /// <param name="keySelector">What they are ordered by.</param>
    /// <returns>The rows, ordered.</returns>
    public Projection<TEntity, TResult> OrderByDescending<TKey>(Expression<Func<TResult, TKey>> keySelector) => Ordered(keySelector, true);

    /// <summary>What decides between rows equal in the order so far: <c>.OrderBy(Sort, Dir).ThenBy(i =&gt; i.Number)</c>.</summary>
    /// <typeparam name="TKey">What they are ordered by.</typeparam>
    /// <param name="keySelector">What they are ordered by.</param>
    /// <returns>The rows, ordered.</returns>
    /// <exception cref="InvalidOperationException">Nothing has been ordered yet.</exception>
    public Projection<TEntity, TResult> ThenBy<TKey>(Expression<Func<TResult, TKey>> keySelector) => Then(keySelector, false);

    /// <inheritdoc cref="ThenBy{TKey}(Expression{Func{TResult, TKey}})" />
    /// <param name="keySelector">What they are ordered by.</param>
    /// <param name="direction">Which way.</param>
    public Projection<TEntity, TResult> ThenBy<TKey>(Expression<Func<TResult, TKey>> keySelector, SortDirection direction) =>
        Then(keySelector, IsDown(direction));

    /// <summary>What decides between rows equal in the order so far, the last first.</summary>
    /// <inheritdoc cref="ThenBy{TKey}(Expression{Func{TResult, TKey}})" />
    public Projection<TEntity, TResult> ThenByDescending<TKey>(Expression<Func<TResult, TKey>> keySelector) => Then(keySelector, true);

    private Projection<TEntity, TResult> Ordered<TKey>(Expression<Func<TResult, TKey>> keySelector, bool descending)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (_distinct is { } distinct)
        {
            return With(_source, ordered: true, distinct: q => First(distinct(q), keySelector, descending));
        }

        var made = Made(keySelector);
        return With(c => First(_source(c), made, descending), ordered: true);
    }

    private Projection<TEntity, TResult> Then<TKey>(Expression<Func<TResult, TKey>> keySelector, bool descending)
    {
        ArgumentNullException.ThrowIfNull(keySelector);
        if (!_ordered)
        {
            throw new InvalidOperationException("ThenBy needs an ordering to add to — call OrderBy or OrderByDescending first.");
        }

        if (_distinct is { } distinct)
        {
            return With(_source, distinct: q => distinct(q) is var each && RowPaging.Continued(each, keySelector, descending) is { } then
                ? then
                : First(each, keySelector, descending));
        }

        // A name that ordered nothing leaves the query as it was, which may have had no order: then this is the first.
        var made = Made(keySelector);
        return With(c => _source(c) is var rows && RowPaging.Continued(rows, made, descending) is { } then ? then : First(rows, made, descending));
    }

    private static IQueryable<T> First<T, TKey>(IQueryable<T> rows, Expression<Func<T, TKey>> key, bool descending) =>
        descending ? rows.OrderByDescending(key) : rows.OrderBy(key);

    private Projection<TEntity, TResult> With(
        Func<DbContext?, IQueryable<TEntity>> source,
        bool? ordered = null,
        bool? keyed = null,
        Func<IQueryable<TResult>, IQueryable<TResult>>? distinct = null) =>
        new(source, _selector, _lockedSubject, ordered ?? _ordered, keyed ?? _keyed, distinct ?? _distinct);

    private static bool IsDown(SortDirection direction) => direction switch
    {
        SortDirection.Ascending => false,
        SortDirection.Descending => true,
        _ => throw new ArgumentOutOfRangeException(nameof(direction), direction, "A sort runs SortDirection.Ascending or SortDirection.Descending."),
    };

    // What is said of the row, said of the entity it is made of.
    private Expression<Func<TEntity, TValue>> Made<TValue>(Expression<Func<TResult, TValue>> ofRow) =>
        Expression.Lambda<Func<TEntity, TValue>>(new ReadAsMade(ofRow.Parameters[0], _selector.Body).Visit(ofRow.Body), _selector.Parameters);

    // The member a row is made with under this name, and what the projection fills it with: an argument of the record's
    // constructor, or a member set beside it.
    private static (string Member, Expression Value)? Filled(Expression row, string name)
    {
        if (row is MemberInitExpression made)
        {
            var set = made.Bindings.OfType<MemberAssignment>().FirstOrDefault(binding => Is(binding.Member.Name, name));
            return set is null ? Filled(made.NewExpression, name) : (set.Member.Name, set.Expression);
        }

        if (row is not NewExpression { Constructor: { } constructor } built)
        {
            return null;
        }

        var at = Array.FindIndex(constructor.GetParameters(), parameter => Is(parameter.Name, name));
        return at < 0 ? null : (constructor.GetParameters()[at].Name!, built.Arguments[at]);
    }

    private static bool Is(string? member, string name) => string.Equals(member, name, StringComparison.OrdinalIgnoreCase);

    // `r.Provider` read as `i.Provider.Name.Value` where the row is `new InvoiceRow(…, i.Provider.Name.Value)`; the row itself, and a member the
    // projection does not fill, as the row it makes.
    private sealed class ReadAsMade(ParameterExpression row, Expression made) : ExpressionVisitor
    {
        protected override Expression VisitMember(MemberExpression node)
        {
            if (node.Expression != row || Filled(made, node.Member.Name) is not { } filled)
            {
                return base.VisitMember(node);
            }

            return filled.Value.Type == node.Type ? filled.Value : Expression.Convert(filled.Value, node.Type);
        }

        protected override Expression VisitParameter(ParameterExpression node) => node == row ? made : node;
    }
}
