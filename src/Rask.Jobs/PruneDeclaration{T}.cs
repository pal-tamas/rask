using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Rask.Data;

namespace Rask.Background;

/// <summary>The prune of <typeparamref name="T" />: its predicate, kept as an expression so each batch reads it anew.</summary>
/// <typeparam name="T">The aggregate pruned.</typeparam>
internal sealed class PruneDeclaration<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
    string entity, Expression<Func<T, bool>> which, int batchSize)
    : PruneDeclaration(typeof(T), entity, batchSize)
    where T : class, IAggregate
{
    public override async Task<int> Run(CancellationToken cancellationToken)
    {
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
}
