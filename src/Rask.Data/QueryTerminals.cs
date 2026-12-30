using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rask.Data;

/// <summary>
///     The row-picking terminals <see cref="ModelQuery{TEntity}" /> and <see cref="Projection{TEntity, TResult}" />
///     share: <c>First</c> and <c>Single</c> throw where LINQ's do — Rask's <see cref="NotFound" /> for no row,
///     whose sentence ("No such order.") is said to the reader as a page's 404, a request's 404 problem or a toast.
/// </summary>
/// <remarks>
///     EF Core's own operators, so each reads at most the rows it needs to decide — one for <c>First</c>, two for <c>Single</c> — and
///     one over a filter warns of nothing: a <c>Take</c> of Rask's own would be a limit with no order, which EF Core warns of. What
///     they throw is known by EF Core's own sentence, so a query that cannot be run keeps its error.
/// </remarks>
internal static class QueryTerminals
{
    public static async Task<T> First<T>(IQueryable<T> query, Type subject, CancellationToken cancellationToken)
    {
        try
        {
            return await query.FirstAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException none) when (IsNone(none))
        {
            throw MissingSentence.NotFound(subject, key: null);
        }
    }

    public static async Task<T> Single<T>(IQueryable<T> query, Type subject, CancellationToken cancellationToken)
    {
        try
        {
            return await query.SingleAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException none) when (IsNone(none))
        {
            throw MissingSentence.NotFound(subject, key: null);
        }
        catch (InvalidOperationException several) when (IsSeveral(several))
        {
            throw MoreThanOne(subject, "Single");
        }
    }

    public static async Task<T?> SingleOrDefault<T>(IQueryable<T> query, Type subject, CancellationToken cancellationToken)
    {
        try
        {
            return await query.SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException several) when (IsSeveral(several))
        {
            throw MoreThanOne(subject, "SingleOrDefault");
        }
    }

    private static bool IsNone(InvalidOperationException thrown) =>
        string.Equals(thrown.Message, CoreStrings.SequenceContainsNoElements, StringComparison.Ordinal);

    private static bool IsSeveral(InvalidOperationException thrown) =>
        string.Equals(thrown.Message, CoreStrings.SequenceContainsMoreThanOneElement, StringComparison.Ordinal);

    private static InvalidOperationException MoreThanOne(Type subject, string call) =>
        new($"More than one {subject.Name} row matched .{call}(). Narrow the query, or call .First() when any one of them will do.");
}
