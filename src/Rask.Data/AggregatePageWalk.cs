using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The walk behind <see cref="AggregatePages{TAggregate}" />: a page of keys read through the read face, after the last
///     key of the page before, then those aggregates loaded whole on a context of their own and handed out one by one.
/// </summary>
/// <typeparam name="TAggregate">The aggregate walked.</typeparam>
/// <typeparam name="TRead">Its read face, which the query filters.</typeparam>
/// <typeparam name="TKey">The key both hold as <c>Id</c>.</typeparam>
internal static class AggregatePageWalk<
    [DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate,
    [DynamicallyAccessedMembers(DataTrimming.Entity)] TRead,
    TKey>
    where TAggregate : class, IAggregate
    where TRead : class, IReadModel
{
    private const string Key = "Id";

    // A comparison of two keys whatever their type — a typed id has no operator of its own. The database compares the
    // column and the parameter itself (the method is never called), as it orders them for the page.
    private static readonly MethodInfo After =
        ((MethodCallExpression)((Expression<Func<TKey, TKey, bool>>)((a, b) => IsAfter(a, b))).Body).Method;

    /// <summary>Walks the aggregates <paramref name="query" /> matches, <paramref name="size" /> to a page.</summary>
    internal static async IAsyncEnumerable<TAggregate> Walk(
        ModelQuery<TRead> query, int size, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken = Ambient.Or(cancellationToken);
        TenantInFlight.DemandForWrite(typeof(TAggregate));

        // Held in a box the queries read through, so each page's key is a parameter and the query is compiled once.
        var last = new StrongBox<TKey>();
        var keyed = false;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var page = await query.Read((_, rows, ct) => Keys(rows, keyed ? last : null, size, ct), cancellationToken)
                .ConfigureAwait(false);
            if (page.Count == 0)
            {
                yield break;
            }

            foreach (var aggregate in await Load(page, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return aggregate;
            }

            if (page.Count < size)
            {
                yield break;
            }

            last.Value = page[^1];
            keyed = true;
        }
    }

    // Never called: it only lets the comparison be written for a key type with no operator.
    private static bool IsAfter(TKey left, TKey right) => Comparer<TKey>.Default.Compare(left, right) > 0;

    // The next page's keys, in key order, after `last` when there is one.
    private static Task<List<TKey>> Keys(IQueryable<TRead> rows, StrongBox<TKey>? last, int size, CancellationToken cancellationToken)
    {
        Expression<Func<TRead, TKey>> key = r => EF.Property<TKey>(r, Key);
        if (last is not null)
        {
            Expression<Func<TKey>> bound = () => last.Value!;
            var after = Expression.MakeBinary(ExpressionType.GreaterThan, key.Body, bound.Body, liftToNull: false, After);
            rows = rows.Where(Expression.Lambda<Func<TRead, bool>>(after, key.Parameters));
        }

        return rows.TagWith(GeneratedAggregatePages.PageTag).OrderBy(key).Select(key).Take(size).ToListAsync(cancellationToken);
    }

    // The page's aggregates whole, as Find loads one: tracked on a context about to be disposed, only so what was read is
    // remembered for each one's Save(). A row deleted since its key was read is passed over.
    private static async Task<List<TAggregate>> Load(List<TKey> keys, CancellationToken cancellationToken)
    {
        using var loading = RowLoading.Read();
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);

        var key = BulkKeys.Of<TAggregate>(context, "Where(…) walked by await foreach");
        if (!string.Equals(key.Name, Key, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"{typeof(TAggregate).Name} is keyed by {key.Name}, not Id, so its read face cannot be walked by its key.");
        }

        var loaded = await context.Set<TAggregate>()
            .Where(a => keys.Contains(EF.Property<TKey>(a, Key)))
            .OrderBy(a => EF.Property<TKey>(a, Key))
            .WithChildren(context)
            .AsSplitQuery()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        foreach (var aggregate in loaded)
        {
            AggregateSave.Remember(context, aggregate);
        }

        return loaded;
    }
}
