using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     A query that projects <typeparamref name="TEntity" /> rows to <typeparamref name="TResult" />,
///     produced by <see cref="ModelQuery{TEntity}.Select{TResult}" />.
/// </summary>
/// <remarks>
///     Read-only by construction: a projection is not an entity, so there is nothing to save or delete
///     through it.
/// </remarks>
/// <typeparam name="TEntity">The entity being read.</typeparam>
/// <typeparam name="TResult">What each row is projected to.</typeparam>
public sealed class Projection<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TResult> : Core.IRead<List<TResult>>
    where TEntity : class
{
    private readonly Func<IQueryable<TEntity>, IQueryable<TEntity>> _source;
    private readonly Expression<Func<TEntity, TResult>> _selector;

    // The read face a ForUpdate() query names, or null when the rows are read unlocked.
    private readonly string? _lockedSubject;

    internal Projection(
        Func<IQueryable<TEntity>, IQueryable<TEntity>> source,
        Expression<Func<TEntity, TResult>> selector,
        string? lockedSubject = null)
    {
        _source = source;
        _selector = selector;
        _lockedSubject = lockedSubject;
    }

    /// <summary>Runs the query and hands back every projected row: <c>await Product.All.Select(p =&gt; p.Name)</c>.</summary>
    public System.Runtime.CompilerServices.TaskAwaiter<List<TResult>> GetAwaiter() =>
        RunAsync(static (q, ct) => q.ToListAsync(ct), default).GetAwaiter();

    /// <summary>Every projected row, for a component's <c>Query(() =&gt; Product.All.Select(…))</c>.</summary>
    Task<List<TResult>> Core.IRead<List<TResult>>.Run(CancellationToken cancellationToken) =>
        RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken);

    /// <summary>Runs the query as <see cref="GetAwaiter" /> does, resuming on the captured context or not.</summary>
    /// <param name="continueOnCapturedContext">Whether to resume on the context the await started on.</param>
    public System.Runtime.CompilerServices.ConfiguredTaskAwaitable<List<TResult>> ConfigureAwait(bool continueOnCapturedContext) =>
        RunAsync(static (q, ct) => q.ToListAsync(ct), default).ConfigureAwait(continueOnCapturedContext);

    /// <summary>The first projected row, as LINQ's <c>First</c>.</summary>
    /// <exception cref="NotFound">
    ///     The query matched nothing — call <see cref="FirstOrDefault" /> when that is expected.
    /// </exception>
    public Task<TResult> First(CancellationToken cancellationToken = default) =>
        RunAsync(static (q, ct) => QueryTerminals.First(q, typeof(TEntity), ct), cancellationToken);

    /// <summary>The first projected row, or the default (<c>null</c> for a reference) when the query matched nothing.</summary>
    public Task<TResult?> FirstOrDefault(CancellationToken cancellationToken = default) =>
        RunAsync(static (q, ct) => q.FirstOrDefaultAsync(ct), cancellationToken)!;

    /// <summary>How many rows match.</summary>
    public Task<int> Count(CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(Count));
        return RunAsync(static (q, ct) => q.CountAsync(ct), cancellationToken);
    }

    /// <summary>Whether the query matches any row.</summary>
    public Task<bool> Any(CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(Any));
        return RunAsync(static (q, ct) => q.AnyAsync(ct), cancellationToken);
    }

    /// <summary>
    ///     Page <paramref name="number" /> of the projected rows, <paramref name="size" /> to a page, and how many rows
    ///     there are in all: <c>await Supplier.OrderBy(s =&gt; s.Name).Select(s =&gt; new SupplierRow(s.Id, s.Name)).Paginate(Page ?? 1, 15)</c>.
    /// </summary>
    /// <param name="number">Which page, counted from one; below one is the first.</param>
    /// <param name="size">How many rows a page holds.</param>
    /// <param name="cancellationToken">Cancels the read; the work in progress's when left out.</param>
    /// <returns>The page: its rows, the total, its number and its size.</returns>
    /// <remarks>
    ///     As <see cref="ModelQuery{TEntity}.Paginate(int, int, CancellationToken)" />: in the query's order, then by the row's key, so no row is on two
    ///     pages; the page and the count are two short reads, and the count is left out when the page can say it.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is below one.</exception>
    /// <exception cref="InvalidOperationException">The query is read <c>ForUpdate()</c>, whose count would lock nothing.</exception>
    public Task<RowPage<TResult>> Paginate(int number, int size, CancellationToken cancellationToken = default)
    {
        RefuseAggregate(nameof(Paginate));
        return RowPaging.Read(
            number,
            size,
            skip => new Projection<TEntity, TResult>(q => RowPaging.Stable(_source(q)).Skip(skip).Take(size), _selector)
                .RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken),
            () => Count(cancellationToken));
    }

    private void RefuseAggregate(string terminal)
    {
        if (_lockedSubject is not null)
        {
            throw ForUpdateSql.Aggregate(_lockedSubject, terminal);
        }
    }

    private async Task<TValue> RunAsync<TValue>(
        Func<IQueryable<TResult>, CancellationToken, Task<TValue>> run,
        CancellationToken cancellationToken)
    {
        using var loading = RowLoading.Read();
        var context = ReadDb.OpenFor<TEntity>();
        await using var contextScope = context.ConfigureAwait(false);
        var projected = ModelQueryBinder.BindNested(_source(context.Set<TEntity>()).Select(_selector), context);
        return await run(projected, Ambient.Or(cancellationToken)).ConfigureAwait(false);
    }
}
