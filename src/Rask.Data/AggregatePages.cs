using System.Diagnostics.CodeAnalysis;

namespace Rask.Data;

/// <summary>
///     Every aggregate a query of its read face matches, loaded whole a page at a time — what
///     <c>await foreach (var fueling in Fueling.Where(f =&gt; f.Code == code))</c> walks, as Rails' <c>find_each</c> and
///     Laravel's <c>chunkById</c> do.
/// </summary>
/// <remarks>
///     <para>
///         Each aggregate is handed back as <c>Find</c> hands one back — whole, detached, what was read remembered — so its
///         own method and <c>await fueling.Save()</c> change and save that one, in a transaction of its own. A plain loop is
///         the bulk write: one save per aggregate, its rules, events and notices as for one.
///     </para>
///     <para>
///         The pages are read in key order, each after the last key of the one before (keyset, not <c>Skip</c>): a row
///         the loop changes so it no longer matches does not shift the next page, so none is skipped and none visited
///         twice. Each page is read on fresh contexts that are disposed before the next, so memory stays flat however
///         many rows match. An ordering of the query's own is replaced by the key's.
///     </para>
///     <para>
///         The tenant in flight scopes both the query and the loads, and a tenant-scoped aggregate is refused with no
///         tenant resolved. The token handed to <c>WithCancellation</c> — unset, <c>Current.Cancellation</c> — stops the
///         walk between two aggregates.
///     </para>
/// </remarks>
/// <typeparam name="TAggregate">The aggregate walked.</typeparam>
public sealed class AggregatePages<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate> : IAsyncEnumerable<TAggregate>
    where TAggregate : class, IAggregate
{
    private readonly Func<int, CancellationToken, IAsyncEnumerable<TAggregate>> _walk;
    private readonly int _size;

    internal AggregatePages(Func<int, CancellationToken, IAsyncEnumerable<TAggregate>> walk, int size)
    {
        _walk = walk;
        _size = size;
    }

    /// <summary>The same walk, <paramref name="size" /> aggregates to a page instead of 500.</summary>
    /// <param name="size">How many aggregates one page loads; 1 to 10 000.</param>
    /// <returns>The walk, which reads nothing until it is enumerated.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is outside 1 to 10 000.</exception>
    public AggregatePages<TAggregate> InPagesOf(int size)
    {
        BulkBatch.Check(size, nameof(size));
        return new AggregatePages<TAggregate>(_walk, size);
    }

    /// <summary>
    ///     Runs <paramref name="each" /> on every aggregate, one after the other, and saves each one after it — its rules,
    ///     events and notices as for one, in a transaction of its own:
    ///     <c>await Fueling.Where(f =&gt; f.Code == code).ForEach(f =&gt; f.Rematch())</c>.
    /// </summary>
    /// <param name="each">The change, through the aggregate's own method.</param>
    /// <returns>The walk to its end.</returns>
    /// <remarks>
    ///     <para>
    ///         Never in parallel: each call is awaited before the next aggregate is handed out. A refusal stops the walk and
    ///         is thrown; the aggregates saved before it stay saved, so the change should be one that can run twice. Stopped
    ///         by <c>Current.Cancellation</c> between two aggregates. A save of an aggregate the step did not change writes
    ///         nothing.
    ///     </para>
    ///     <para>
    ///         Over the app's tenants — the aggregate that says <see cref="ITenant" /> — each step runs inside its tenant, as
    ///         the system: <c>await Tenant.Where(t =&gt; t.ArchivedAt == null).ForEach(t =&gt; Rematch.Run())</c> reads and
    ///         writes that tenant's rows, nobody is signed in to it and no <c>[Authorize]</c> is asked. No
    ///         <c>Tenant.Use</c> is written.
    ///     </para>
    /// </remarks>
    /// <exception cref="UnprocessableContent">An aggregate's rules refused the change.</exception>
    public Task ForEach(Action<TAggregate> each)
    {
        ArgumentNullException.ThrowIfNull(each);
        return ForEach(aggregate =>
        {
            each(aggregate);
            return Task.CompletedTask;
        });
    }

    /// <summary>
    ///     Awaits <paramref name="each" /> on every aggregate, one after the other, and saves each one after it, as the
    ///     synchronous overload does: <c>await Supply.Where(…).ForEach(async s =&gt; s.Distribute(await Plan.For(s.Id)))</c>.
    /// </summary>
    /// <param name="each">The change, through the aggregate's own method; it may await reads of its own.</param>
    /// <returns>The walk to its end.</returns>
    /// <exception cref="UnprocessableContent">An aggregate's rules refused the change.</exception>
    public async Task ForEach(Func<TAggregate, Task> each)
    {
        ArgumentNullException.ThrowIfNull(each);
        // The app's tenants, as the generated registration of the aggregate that says ITenant names them.
        var tenants = CurrentRows.TenantAggregate == typeof(TAggregate);
        await foreach (var aggregate in this.ConfigureAwait(false))
        {
            if (tenants)
            {
                await InItsTenant(aggregate, each).ConfigureAwait(false);
            }
            else
            {
                await each(aggregate).ConfigureAwait(false);
                await GeneratedModelWrites.Save(aggregate).ConfigureAwait(false);
            }
        }
    }

    // One tenant's turn, as the system: the step inside the tenant, then the tenant's own save.
    private static async Task InItsTenant(TAggregate tenant, Func<TAggregate, Task> each)
    {
        using var system = SystemWork.Use();
        using var actor = WorkActor.Stamp();
        using (TenantInFlight.Use(CarriedTenantKey.Of(KeyOf(tenant))))
        {
            await each(tenant).ConfigureAwait(false);
        }

        await GeneratedModelWrites.Save(tenant).ConfigureAwait(false);
    }

    // The walk is keyed by Id (AggregatePageWalk refuses any other key), so the tenant's key is its Id.
    private static object KeyOf(TAggregate tenant) =>
        typeof(TAggregate).GetProperty("Id")?.GetValue(tenant)
        ?? throw new InvalidOperationException($"{typeof(TAggregate).Name} has no Id to work in its tenant by.");

    /// <summary>Starts the walk.</summary>
    /// <param name="cancellationToken">Stops the walk between two aggregates; unset, the work in progress's does.</param>
    /// <returns>The enumerator, which reads the first page as it is first moved.</returns>
    public IAsyncEnumerator<TAggregate> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
        _walk(_size, cancellationToken).GetAsyncEnumerator(cancellationToken);
}
