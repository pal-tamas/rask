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
public sealed partial class Projection<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity, TResult> : Core.IRead<List<TResult>>, IAskedQuery
    where TEntity : class
{
    // The rows it is made of, on a context; on none, what they ask, over a table that is never read.
    private readonly Func<DbContext?, IQueryable<TEntity>> _source;
    private readonly Expression<Func<TEntity, TResult>> _selector;

    // The read face a ForUpdate() query names, or null when the rows are read unlocked.
    private readonly string? _lockedSubject;

    // An order was written, here or before the Select, so a ThenBy has one to add to.
    private readonly bool _ordered;

    // The order was named by the address: the key decides between rows equal in it, also where no page is cut.
    private readonly bool _keyed;

    // Distinct(), and what was composed on the rows once they are each there once: they are no table's rows any more.
    private readonly Func<IQueryable<TResult>, IQueryable<TResult>>? _distinct;

    internal Projection(
        Func<DbContext?, IQueryable<TEntity>> source,
        Expression<Func<TEntity, TResult>> selector,
        string? lockedSubject = null,
        bool ordered = false,
        bool keyed = false,
        Func<IQueryable<TResult>, IQueryable<TResult>>? distinct = null)
    {
        _source = source;
        _selector = selector;
        _lockedSubject = lockedSubject;
        _ordered = ordered;
        _keyed = keyed;
        _distinct = distinct;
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

    /// <summary>Every projected row, for what reads them by itself (<see cref="ProjectionChoices" />).</summary>
    internal Task<List<TResult>> List(CancellationToken cancellationToken) => RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken);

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
        if (_distinct is not null && !_ordered)
        {
            throw new InvalidOperationException(
                "Distinct() leaves the rows no key to follow, so a page of them needs an order — .Distinct().OrderBy(row => …).Paginate(…).");
        }

        return RowPaging.Read(
            number,
            size,
            skip => (_distinct is { } distinct
                    ? With(_source, distinct: q => distinct(q).Skip(skip).Take(size))
                    : With(c => RowPaging.Stable(_source(c)).Skip(skip).Take(size), keyed: false))
                .RunAsync(static (q, ct) => q.ToListAsync(ct), cancellationToken),
            () => Count(cancellationToken));
    }

    /// <inheritdoc />
    Expression IAskedQuery.Asked =>
        (_distinct is { } distinct ? distinct(_source(null).Select(_selector)) : _source(null).Select(_selector)).Expression;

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
        var rows = _source(context);
        var selected = (_keyed ? RowPaging.Stable(rows) : rows).Select(_selector);
        var projected = ModelQueryBinder.BindNested(_distinct is { } distinct ? distinct(selected) : selected, context);
        return await run(projected, Ambient.Or(cancellationToken)).ConfigureAwait(false);
    }
}
