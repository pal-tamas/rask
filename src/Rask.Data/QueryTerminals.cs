using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     The row-picking terminals <see cref="ModelQuery{TEntity}" /> and <see cref="Projection{TEntity, TResult}" />
///     share: <c>First</c> and <c>Single</c> throw where LINQ's do — Rask's <see cref="NotFoundException" /> for no row,
///     whose sentence ("No such order.") is said to the reader as a page's 404, a request's 404 problem or a toast.
/// </summary>
/// <remarks>
///     Each reads at most the rows it needs to decide — one for <c>First</c>, two for <c>Single</c>, as EF Core's
///     own operators do — so a projection to a value type can tell "no row" from a row holding the default.
/// </remarks>
internal static class QueryTerminals
{
    public static async Task<T> First<T>(IQueryable<T> query, Type subject, CancellationToken cancellationToken)
    {
        var rows = await query.Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count > 0 ? rows[0] : throw MissingSentence.NotFound(subject, key: null);
    }

    public static async Task<T> Single<T>(IQueryable<T> query, Type subject, CancellationToken cancellationToken)
    {
        var rows = await query.Take(2).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count switch
        {
            1 => rows[0],
            0 => throw MissingSentence.NotFound(subject, key: null),
            _ => throw MoreThanOne(subject, "Single"),
        };
    }

    public static async Task<T?> SingleOrDefault<T>(IQueryable<T> query, Type subject, CancellationToken cancellationToken)
    {
        var rows = await query.Take(2).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count switch
        {
            0 => default,
            1 => rows[0],
            _ => throw MoreThanOne(subject, "SingleOrDefault"),
        };
    }

    private static InvalidOperationException MoreThanOne(Type subject, string call) =>
        new($"More than one {subject.Name} row matched .{call}(). Narrow the query, or call .First() when any one of them will do.");
}
