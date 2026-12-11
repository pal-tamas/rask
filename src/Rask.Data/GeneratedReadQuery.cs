using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     Opens a query over a generated read face, for the generated <c>Order.Where(…)</c> and friends to start from.
/// </summary>
/// <remarks>
///     <see cref="ModelQuery{TEntity}" /> is constructed inside Rask.Data, and the read faces are generated
///     into the application's own assembly — so there has to be one public door for them to come through.
///     Not a type to call: <c>Order.Where(…)</c> is what an application writes.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedReadQuery
{
    /// <summary>The whole set of <typeparamref name="TRead" />, as a query that has not run yet.</summary>
    public static ModelQuery<TRead> Of<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>()
        where TRead : class, IReadModel => new();

    /// <summary>
    ///     The row <paramref name="id" /> names, for the generated <c>Driver.Single(id)</c>: throws <see cref="NotFound" />
    ///     naming the id as <c>Driver.Find(id)</c> does — "No such driver: 42." — when there is none, or it is another tenant's.
    /// </summary>
    /// <param name="sameId"><c>row =&gt; row.Id == id</c>, written by the generator over the face's own typed id.</param>
    /// <param name="id">The id, for the sentence.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <typeparam name="TRead">The read face.</typeparam>
    /// <returns>The row.</returns>
    /// <exception cref="NotFound">No row has the id.</exception>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "LINQ's own word for the one row.")]
    public static async Task<TRead> Single<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRead>(
        Expression<Func<TRead, bool>> sameId, object id, CancellationToken cancellationToken = default)
        where TRead : class, IReadModel
    {
        ArgumentNullException.ThrowIfNull(id);
        return await Of<TRead>().SingleOrDefault(sameId, cancellationToken).ConfigureAwait(false)
               ?? throw MissingSentence.NotFound(ReadModelRegistry.MappingOf(typeof(TRead))?.WriteType ?? typeof(TRead), id);
    }
}
