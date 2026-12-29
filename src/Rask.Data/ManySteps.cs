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
///         <see cref="RowsRefused{TRow}" /> names every row and why: gone, not the caller's, not to be done now, not valid. A
///         save the database refuses is undone alone, to EF Core's savepoint. SQL Server has none to go back to
///         (<c>XACT_ABORT</c>): it ends the transaction there, and the rows found so far are the ones named.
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

        List<(TAggregate Saved, TResult Result)> done;
        try
        {
            done = await GeneratedOperations.InTransaction(manyAggregates, async () =>
            {
                await GeneratedOperations.Asked(given, cancellationToken).ConfigureAwait(false);
                return await Attempt(rows, Step, cancellationToken).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (RowsRefused<TId> refused) when (!AmbientTransaction.HasEnded)
        {
            throw await Told(page, rows, refused, Admitted, apply, cancellationToken).ConfigureAwait(false);
        }

        for (var i = 0; page is not null && i < rows.Length; i++)
        {
            page.Saved(typeof(TAggregate), rows[i].Id, ((IStoredAggregate)done[i].Saved).Version);
        }

        return [.. done.Select(static row => row.Result)];

        async Task<(TAggregate, TResult)> Step(Row<TId> row)
        {
            if (forUpdate is not null)
            {
                await forUpdate(row.Id, cancellationToken).ConfigureAwait(false);
            }

            var aggregate = await GeneratedOperations.Found<TAggregate>(row.Id, row.Shown, cancellationToken).ConfigureAwait(false);
            await Admitted(aggregate).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);
            var result = await apply(aggregate).ConfigureAwait(false);
            await ManyCreate.SaveAlone(aggregate, row.Index, cancellationToken).ConfigureAwait(false);
            return (aggregate, result);
        }

        ValueTask Admitted(TAggregate aggregate) => WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken);
    }

    // Every row in order; those refused thrown together once the last was tried, which rolls all of them back.
    private static async Task<List<T>> Attempt<TId, T>(Row<TId>[] rows, Func<Row<TId>, Task<T>> step, CancellationToken cancellationToken)
        where TId : notnull
    {
        var done = new List<T>(rows.Length);
        var refused = new List<RefusedRow<TId>>();
        foreach (var row in rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                done.Add(await step(row).ConfigureAwait(false));
            }
            catch (Exception thrown) when (thrown is IRefusal refusal)
            {
                refused.Add(new RefusedRow<TId>(row.Index, row.Id, refusal));
            }

            if (refused.Count > 0 && AmbientTransaction.HasEnded)
            {
                break;
            }
        }

        return refused.Count == 0 ? done : throw new RowsRefused<TId>(refused);
    }

    // As one row's press is told (StaleExplanation, ShownWrites), for each of those the page showed otherwise.
    private static async Task<RowsRefused<TId>> Told<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId, TResult>(
        IPageVersions? page, Row<TId>[] rows, RowsRefused<TId> refused, Func<TAggregate, ValueTask> admitted, Func<TAggregate, Task<TResult>> apply,
        CancellationToken cancellationToken)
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

        async Task<IRefusal> Reread(Stale stale, TId id)
        {
            IReadOnlyList<FieldFailure> failures;
            try
            {
                failures = await StaleExplanation.Step(id, admitted, apply, cancellationToken).ConfigureAwait(false);
            }
            catch (Forbidden kept)
            {
                return kept;
            }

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

    // One id, where it was given first, and the version the page showed of it.
    private sealed record Row<TId>(int Index, TId Id, RowVersion? Shown);
}
