using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     The query a <see cref="HasMany{TChild}" /> of another aggregate's rows answers — its dependents, the rows that name the
///     aggregate it is on: <c>await Transactions.Count(t =&gt; t.HeldBy != null)</c>.
/// </summary>
/// <remarks>
///     Each is one statement, in SQL, under the tenant in flight; nothing is loaded into the aggregate. A <c>HasMany</c> of
///     children is a list in memory and keeps LINQ's own <c>Count</c>, <c>Any</c> and <c>Where</c>.
/// </remarks>
public static class HasManyExtensions
{
    /// <summary>The dependents <paramref name="predicate" /> matches, as a query that has not run yet.</summary>
    /// <typeparam name="TDependent">The dependent aggregate.</typeparam>
    /// <param name="dependents">The aggregate's <c>HasMany</c> of them.</param>
    /// <param name="predicate">Which of them.</param>
    /// <returns>The query: await it for the rows, or ask it <c>Count</c>, <c>First</c>, <c>Select</c>…</returns>
    /// <exception cref="InvalidOperationException">The <c>HasMany</c> holds children, not another aggregate's rows.</exception>
    public static ModelQuery<TDependent> Where<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        this HasMany<TDependent> dependents, Expression<Func<TDependent, bool>> predicate)
        where TDependent : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(predicate);
        return Rows(dependents).Where(predicate);
    }

    /// <summary>How many dependents there are.</summary>
    /// <typeparam name="TDependent">The dependent aggregate.</typeparam>
    /// <param name="dependents">The aggregate's <c>HasMany</c> of them.</param>
    /// <param name="cancellationToken">Cancels the query; unset, the work this call belongs to does.</param>
    /// <returns>The count.</returns>
    /// <exception cref="InvalidOperationException">The <c>HasMany</c> holds children, not another aggregate's rows.</exception>
    public static Task<int> Count<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        this HasMany<TDependent> dependents, CancellationToken cancellationToken = default)
        where TDependent : class, IAggregate =>
        Rows(dependents).Count(cancellationToken);

    /// <summary>How many dependents <paramref name="predicate" /> matches.</summary>
    /// <typeparam name="TDependent">The dependent aggregate.</typeparam>
    /// <param name="dependents">The aggregate's <c>HasMany</c> of them.</param>
    /// <param name="predicate">Which of them.</param>
    /// <param name="cancellationToken">Cancels the query; unset, the work this call belongs to does.</param>
    /// <returns>The count.</returns>
    /// <exception cref="InvalidOperationException">The <c>HasMany</c> holds children, not another aggregate's rows.</exception>
    public static Task<int> Count<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        this HasMany<TDependent> dependents, Expression<Func<TDependent, bool>> predicate, CancellationToken cancellationToken = default)
        where TDependent : class, IAggregate =>
        dependents.Where(predicate).Count(cancellationToken);

    /// <summary>Whether there is any dependent.</summary>
    /// <typeparam name="TDependent">The dependent aggregate.</typeparam>
    /// <param name="dependents">The aggregate's <c>HasMany</c> of them.</param>
    /// <param name="cancellationToken">Cancels the query; unset, the work this call belongs to does.</param>
    /// <returns>Whether one names the aggregate.</returns>
    /// <exception cref="InvalidOperationException">The <c>HasMany</c> holds children, not another aggregate's rows.</exception>
    public static Task<bool> Any<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        this HasMany<TDependent> dependents, CancellationToken cancellationToken = default)
        where TDependent : class, IAggregate =>
        Rows(dependents).Any(cancellationToken);

    /// <summary>Whether any dependent matches <paramref name="predicate" />.</summary>
    /// <typeparam name="TDependent">The dependent aggregate.</typeparam>
    /// <param name="dependents">The aggregate's <c>HasMany</c> of them.</param>
    /// <param name="predicate">Which of them.</param>
    /// <param name="cancellationToken">Cancels the query; unset, the work this call belongs to does.</param>
    /// <returns>Whether one does.</returns>
    /// <exception cref="InvalidOperationException">The <c>HasMany</c> holds children, not another aggregate's rows.</exception>
    public static Task<bool> Any<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(
        this HasMany<TDependent> dependents, Expression<Func<TDependent, bool>> predicate, CancellationToken cancellationToken = default)
        where TDependent : class, IAggregate =>
        dependents.Where(predicate).Any(cancellationToken);

    private static ModelQuery<TDependent> Rows<[DynamicallyAccessedMembers(DataTrimming.Entity)] TDependent>(HasMany<TDependent> dependents)
        where TDependent : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(dependents);
        return dependents is { Owner: { } owner, Dependents: IDependentRows<TDependent> rows }
            ? rows.Of(owner)
            : throw new InvalidOperationException(
                $"This HasMany<{typeof(TDependent).Name}> is not another aggregate's rows bound to the aggregate holding it: " +
                $"declare it 'public HasMany<{typeof(TDependent).Name}> … {{ get; }} = [];' on an aggregate {typeof(TDependent).Name} " +
                "names by its BelongsTo, in a project Rask's generators run in.");
    }
}
