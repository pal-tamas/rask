using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Rask.Core.Messaging;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The generated <c>X.Step(ids, …)</c>: the step run on each aggregate, one after another, and each saved, in one
///     <c>Db.Transaction</c> — its own, or the one in progress. Every row, or none.
/// </summary>
/// <remarks>
///     <para>
///         A row is run as <c>X.Step(id, …)</c> runs it: loaded, its policy asked, the step called, saved with its rules. One
///         refused refuses the call and the transaction rolls back, but the others are still tried, so
///         <see cref="RowsRefused{TRow}" /> names every row and why: gone, not the caller's, not to be done now, not valid.
///         What is wrong with the call itself — roles the caller does not hold, an argument that names no row — is no row's,
///         and ends it with its own refusal. So does a fault.
///     </para>
///     <para>
///         An id given twice is run once, and stands where it was given first. It counts as one write of the set
///         (<see cref="SavedRows.Set" />), so it needs no <c>manyAggregates:</c>.
///     </para>
///     <para>
///         Called from a page's event, each row is checked at the version the page showed (<see cref="ShownWrites" />): the
///         reader is told once of those changed or deleted meanwhile, and the next press is judged by them as they stand.
///     </para>
/// </remarks>
internal static class ManySteps
{
    internal static async Task<IReadOnlyList<TResult>> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId, TResult>(
        string operation, IAuthorizeData[]? rule, string? manyAggregates, Func<object, CancellationToken, Task>? forUpdate,
        IEnumerable<TId> ids, Func<TAggregate, Task<TResult>> apply, GivenIds? given, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);

        // Read once, and while the flow is still the event's: a retried attempt runs the same rows again.
        var page = PageVersions.Page;
        var rows = ids.Select(static (id, index) => (Id: id, Index: index)).DistinctBy(static row => row.Id)
            .Select(row => new Row<TId>(row.Index, row.Id, ShownWrites.Checked<TAggregate>(page, row.Id, given: null)))
            .ToArray();
        if (rows.Length == 0)
        {
            return [];
        }

        var tried = new Tried();
        List<(TAggregate Saved, TResult Result)> done;
        try
        {
            done = await InOne(from: 0).ConfigureAwait(false);
        }
        catch (RowsRefused<TId> refused) when (!AmbientTransaction.HasEnded)
        {
            var all = await TheRest(refused, rows, tried, InOne).ConfigureAwait(false);
            throw await Told(page, rows, all, apply, cancellationToken).ConfigureAwait(false);
        }

        for (var i = 0; page is not null && i < rows.Length; i++)
        {
            page.Saved(typeof(TAggregate), rows[i].Id, ((IStoredAggregate)done[i].Saved).Version);
        }

        return [.. done.Select(static row => row.Result)];

        Task<List<(TAggregate Saved, TResult Result)>> InOne(int from) => GeneratedOperations.InTransaction(manyAggregates, async () =>
        {
            await GeneratedOperations.Asked(given, cancellationToken).ConfigureAwait(false);
            return await Attempt(rows, from, tried, Step, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);

        async Task<(TAggregate, TResult)> Step(Row<TId> row)
        {
            if (forUpdate is not null)
            {
                await forUpdate(row.Id, cancellationToken).ConfigureAwait(false);
            }

            var aggregate = await GeneratedOperations.Found<TAggregate>(row.Id, row.Shown, cancellationToken).ConfigureAwait(false);
            await WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken).ConfigureAwait(false);
            var result = await apply(aggregate).ConfigureAwait(false);
            await ManyCreate.SaveAlone(aggregate, row.Index, cancellationToken).ConfigureAwait(false);
            return (aggregate, result);
        }
    }

    // Every row in order; those refused thrown together once the last was tried, which rolls all of them back. The rows from
    // `from` on are only asked: the call is refused already.
    private static async Task<List<T>> Attempt<TId, T>(
        Row<TId>[] rows, int from, Tried tried, Func<Row<TId>, Task<T>> step, CancellationToken cancellationToken)
        where TId : notnull
    {
        var done = new List<T>(rows.Length);
        var refused = new List<RefusedRow<TId>>();
        for (var i = from; i < rows.Length; i++)
        {
            var row = rows[i];
            cancellationToken.ThrowIfCancellationRequested();
            tried.Rows = i + 1;
            try
            {
                done.Add(await step(row).ConfigureAwait(false));
            }
            catch (Exception thrown) when (thrown is IRefusal refusal)
            {
                refused.Add(new RefusedRow<TId>(row.Index, row.Id, refusal));
            }

            // The database ended the transaction with a refusal, as SQL Server does with its own: the rest are asked in another.
            if (refused.Count > 0 && AmbientTransaction.HasEnded)
            {
                break;
            }
        }

        return refused.Count == 0 && from == 0 ? done : throw new RowsRefused<TId>(refused);
    }

    // The rows a transaction the database ended left untried, asked in transactions of their own, each rolled back. In one of
    // the caller's there is no other to ask them in.
    private static async Task<RowsRefused<TId>> TheRest<TId, T>(RowsRefused<TId> refused, Row<TId>[] rows, Tried tried, Func<int, Task<T>> ask)
        where TId : notnull
    {
        var all = refused.Rows.ToList();
        while (tried.Rows < rows.Length && AmbientTransaction.Current is null)
        {
            try
            {
                await ask(tried.Rows).ConfigureAwait(false);
            }
            catch (RowsRefused<TId> more)
            {
                all.AddRange(more.Rows);
            }
        }

        return all.Count == refused.Rows.Count ? refused : new RowsRefused<TId>(all, refused);
    }

    // As one row's press is told (StaleExplanation, ShownWrites), for each of those the page showed otherwise.
    private static async Task<RowsRefused<TId>> Told<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId, TResult>(
        IPageVersions? page, Row<TId>[] rows, RowsRefused<TId> refused, Func<TAggregate, Task<TResult>> apply, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        if (page is null)
        {
            return refused;
        }

        // A local of its own, which the two functions below know is one.
        var showing = page;
        var shown = rows.Where(static row => row.Shown is not null).Select(static row => row.Index).ToHashSet();
        var told = new List<RefusedRow<TId>>(refused.Rows.Count);
        foreach (var row in refused.Rows)
        {
            told.Add(row.Refusal switch
            {
                Stale stale when shown.Contains(row.Index) => row with { Refusal = await Reread(stale, row.Row).ConfigureAwait(false) },
                NotFound missing and not RowMissing { Reread: true } => row with { Refusal = await Gone(missing, row.Row).ConfigureAwait(false) },
                _ => row,
            });
        }

        return new RowsRefused<TId>(told, refused);

        async Task<Stale> Reread(Stale stale, TId id)
        {
            var failures = await StaleExplanation.Step<TAggregate>(id, apply, cancellationToken).ConfigureAwait(false);
            var said = failures.Count == 0 ? stale : new Stale(RefusalSentences.Said(failures, StaleWrite.Sentence()), failures, stale);
            var current = await GeneratedModelWrites.FindUnnoted<TAggregate>(id, cancellationToken).ConfigureAwait(false);
            showing.Refused(typeof(TAggregate), id, (current as IStoredAggregate)?.Version);
            return ChangedMeanwhile.Reread(said);
        }

        async Task<NotFound> Gone(NotFound missing, TId id)
        {
            if (await GeneratedModelWrites.FindUnnoted<TAggregate>(id, cancellationToken).ConfigureAwait(false) is not null)
            {
                return missing;
            }

            showing.Refused(typeof(TAggregate), id, current: null);
            return ChangedMeanwhile.Deleted(id, missing);
        }
    }

    // How many of the rows were tried; a retried attempt counts them again.
    private sealed class Tried
    {
        internal int Rows { get; set; }
    }

    // One id, where it was given first, and the version the page showed of it.
    private sealed record Row<TId>(int Index, TId Id, RowVersion? Shown);
}
