using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Rask.Data;

namespace Rask.Background;

/// <summary>
///     The prune of <typeparamref name="T" />: its predicate, kept as an expression so each batch reads it anew — with the
///     <c>keep</c> of the run in place of its second parameter, as a value the query sends as a parameter.
/// </summary>
/// <typeparam name="T">The aggregate pruned.</typeparam>
internal sealed class PruneDeclaration<[DynamicallyAccessedMembers(DataTrimming.Entity)] T> : PruneDeclaration
    where T : class, IAggregate
{
    private readonly Expression<Func<T, bool>>? _which;
    private readonly Expression<Func<T, TimeSpan, bool>>? _whichKept;
    private readonly Func<DbContext, CancellationToken, Task<Expression<Func<T, bool>>>>? _whichAmong;

    /// <summary>A prune whose predicate reads no <c>keep</c>.</summary>
    internal PruneDeclaration(string entity, Expression<Func<T, bool>> which, int batchSize)
        : base(typeof(T), entity, keep: null, batchSize) => _which = which;

    /// <summary>A prune whose predicate reads how long a row is kept, <paramref name="keep" /> unless configured otherwise.</summary>
    internal PruneDeclaration(string entity, Expression<Func<T, TimeSpan, bool>> which, TimeSpan keep, int batchSize)
        : base(typeof(T), entity, keep, batchSize) => _whichKept = which;

    /// <summary>A prune whose predicate is worked out before each batch, on the context the batch runs on.</summary>
    internal PruneDeclaration(string entity, Func<DbContext, CancellationToken, Task<Expression<Func<T, bool>>>> which, int batchSize)
        : base(typeof(T), entity, keep: null, batchSize) => _whichAmong = which;

    public override async Task<int> Run(TimeSpan? keep, CancellationToken cancellationToken)
    {
        var which = _whichAmong ?? ((_, _) => Task.FromResult(Which(keep ?? Keep ?? TimeSpan.Zero)));
        var total = 0;
        int deleted;
        do
        {
            deleted = await BulkPrune.Batch(which, BatchSize, cancellationToken).ConfigureAwait(false);
            total += deleted;
        }
        while (deleted == BatchSize);

        return total;
    }

    /// <summary>The predicate one run deletes by: the declared one, or the kept one with <paramref name="keep" /> bound into it.</summary>
    internal Expression<Func<T, bool>> Which(TimeSpan keep)
    {
        if (_which is not null)
        {
            return _which;
        }

        // Read through a closure, as a captured local is, so the provider sends it as a parameter rather than a literal.
        Expression<Func<TimeSpan>> kept = () => keep;
        var body = new Binding(_whichKept!.Parameters[1], kept.Body).Visit(_whichKept.Body);
        return Expression.Lambda<Func<T, bool>>(body, _whichKept.Parameters[0]);
    }

    private sealed class Binding(ParameterExpression parameter, Expression value) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == parameter ? value : node;
    }
}
