using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;

namespace Rask.Data;

/// <summary>
///     The generated <c>X.CreateOrUpdate(key…, create, update)</c>: the aggregate a unique key finds, changed through its own
///     method and saved — or, when none has the key, a new one built by its factory and saved. The generated
///     <c>X.FindOrCreate(key…, create)</c> is the same without the change: the one found is handed back as it is stored.
/// </summary>
/// <remarks>
///     <para>
///         The key is read first, outside any transaction; a found row is then loaded whole, tracked, changed and saved in one
///         write, as <c>X.Update(id, …)</c> does. Two callers that both find none both build one; the unique index lets one
///         insert through and refuses the other — and that refusal is the race lost, not an error: the key is read again and
///         the update runs, once, on the row that won. Only a refusal by the key's own index is taken so; any other surfaces
///         as from any save.
///     </para>
///     <para>
///         A filtered key — <c>.IsUnique().Where(s =&gt; s.ExternalId != null)</c> — finds only the rows its filter keeps.
///         Inside a <c>Db.Transaction</c> the refusal surfaces, as <c>FindOrCreate</c>'s does: the database refused that
///         transaction, and PostgreSQL has ended it.
///     </para>
/// </remarks>
internal static class BulkCreateOrUpdate
{
    // With no update it is the generated `X.FindOrCreate(key…, create)`: the row found is handed back as it is stored.
    internal static async Task<(T Row, bool Created)> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        Expression<Func<T, bool>> key, Func<Task<T>> create, Func<T, Task>? update, CancellationToken cancellationToken)
        where T : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(create);
        var write = update is null ? "FindOrCreate" : "CreateOrUpdate";
        cancellationToken = Ambient.Or(cancellationToken);
        TenantInFlight.DemandForWrite(typeof(T));

        var match = WithinTheIndex(key);
        if (await BulkFindOrCreate.KeyAsync(match, write, cancellationToken).ConfigureAwait(false) is { } found)
        {
            return (await UpdateAsync(found, update, cancellationToken).ConfigureAwait(false), false);
        }

        try
        {
            // The opener inside: it saves what it makes, so the race is lost there as well as in the save here.
            var made = await create().ConfigureAwait(false);
            return (await GeneratedModelWrites.Save(made, cancellationToken: cancellationToken).ConfigureAwait(false), true);
        }
        catch (Exception refused) when (AmbientTransaction.Current is null && BulkFindOrCreate.RefusedByTheMatchedIndex(refused, key))
        {
            // Another caller inserted the key between the read and this insert: its row is the one to change.
            var winner = await BulkFindOrCreate.KeyAsync(match, write, cancellationToken).ConfigureAwait(false);
            if (winner is null)
            {
                // The index holds a row the key does not find (another tenant's, say): nobody won the race, so the refusal stands.
                throw;
            }

            return (await UpdateAsync(winner, update, cancellationToken).ConfigureAwait(false), false);
        }
    }

    private static Task<T> UpdateAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        object id, Func<T, Task>? update, CancellationToken cancellationToken)
        where T : class, IAggregate =>
        update is null
            ? GeneratedModelWrites.FindUnnotedOrMissing<T>(id, cancellationToken)
            : GeneratedModelWrites.Updated(id, version: null, update, db: null, page: null, cancellationToken);

    // The key, narrowed to the rows its index holds: a filtered index's `.Where(…)` keeps a row out of the key, so a row it
    // leaves out is never the one found.
    private static Expression<Func<T, bool>> WithinTheIndex<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(
        Expression<Func<T, bool>> key)
        where T : class
    {
        using var context = Db.CreateContext();
        var index = MatchedIndexes.Exact(context.Model.FindEntityType(typeof(T)), key);
        if (index is null || FilteredRows.Of(index) is not { } rows)
        {
            return key;
        }

        var row = key.Parameters[0];
        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(key.Body, FilteredRows.On(rows, row)), row);
    }
}
