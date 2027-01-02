using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Rask.Core.Messaging;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The generated <c>X.Step(ids, …)</c>, <c>X.Delete(ids)</c>, <c>X.Archive(ids)</c> and <c>X.Restore(ids)</c>: the step run
///     on each aggregate, one after another, and each saved, in one <c>Db.Transaction</c> — its own, or the one in progress.
///     Every row, or none.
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
///         reader is told once of those changed or deleted meanwhile, and the next press is judged by them as they stand. A
///         delete, an archive and a restore are judged by what the page shows of the row (<see cref="ShownDeletes" />), as one
///         row's are.
///     </para>
/// </remarks>
internal static class ManySteps
{
    internal static async Task<IReadOnlyList<TResult>> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId, TResult>(
        ManyOperation operation, IEnumerable<TId> ids, Func<TAggregate, Task<TResult>> apply, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), operation.Rule, operation.Name);

        // Read once, and while the flow is still the event's: a retried attempt runs the same rows again.
        var page = PageVersions.Page;
        var rows = ids.Select(static (id, index) => (Id: id, Index: index)).DistinctBy(static row => row.Id)
            .Select(row => RowOf<TAggregate, TId>(page, operation.Kind, row.Index, row.Id))
            .ToArray();
        if (rows.Length == 0)
        {
            return [];
        }

        List<(TAggregate Saved, TResult Result)> done;
        try
        {
            done = await GeneratedOperations.InTransaction(operation.ManyAggregates, async () =>
            {
                await GeneratedOperations.Asked(operation.Given, cancellationToken).ConfigureAwait(false);
                return await Attempt(rows, Step, cancellationToken).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (RowsRefused<TId> refused) when (page is not null && !AmbientTransaction.HasEnded)
        {
            throw await Told(page, operation.Kind, rows, refused, Admitted, apply, cancellationToken).ConfigureAwait(false);
        }

        for (var i = 0; page is not null && i < rows.Length; i++)
        {
            if ((IStoredAggregate)done[i].Saved is { DeleteMarked: false } saved)
            {
                page.Saved(typeof(TAggregate), rows[i].Id, saved.Version);
            }
        }

        return [.. done.Select(static row => row.Result)];

        async Task<(TAggregate, TResult)> Step(Row<TId> row)
        {
            if (operation.ForUpdate is { } forUpdate)
            {
                await forUpdate(row.Id, cancellationToken).ConfigureAwait(false);
            }

            // A press over a save that changed nothing shown goes through, at the version stored now.
            var at = row.Pressed is { } pressed
                ? await ShownDeletes.Judged<TAggregate>(row.Id, pressed, pressed.Version, cancellationToken).ConfigureAwait(false)
                : row.Shown;
            var aggregate = await GeneratedOperations.Found<TAggregate>(row.Id, at, cancellationToken).ConfigureAwait(false);
            await Admitted(aggregate).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);
            var result = await apply(aggregate).ConfigureAwait(false);
            await ManyCreate.SaveAlone(aggregate, row.Index, cancellationToken).ConfigureAwait(false);
            return (aggregate, result);
        }

        ValueTask Admitted(TAggregate aggregate) => WriteAuthorization.Demand(typeof(TAggregate), operation.Rule, aggregate, operation.Name, cancellationToken);
    }

    // The row and what the page showed of it, asked before anything is awaited.
    private static Row<TId> RowOf<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId>(IPageVersions? page, ManyKind kind, int index, TId id)
        where TAggregate : class, IAggregate
        where TId : notnull =>
        kind == ManyKind.Step
            ? new Row<TId>(index, id, ShownWrites.Checked<TAggregate>(page, id, given: null), Pressed: null)
            : new Row<TId>(index, id, Shown: null,
                page?.ShownToDelete(typeof(TAggregate), ReadModelRegistry.ReadTypeOf(typeof(TAggregate)), id, held: null));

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

    // As one row's press is told (StaleExplanation, ShownWrites, ShownDeletes), for each of those the page showed otherwise.
    private static async Task<RowsRefused<TId>> Told<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId, TResult>(
        IPageVersions page, ManyKind kind, Row<TId>[] rows, RowsRefused<TId> refused, Func<TAggregate, ValueTask> admitted,
        Func<TAggregate, Task<TResult>> apply, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        var shown = rows.Where(static row => row.Shown is not null || row.Pressed is not null).ToDictionary(static row => row.Index);
        var told = new List<RefusedRow<TId>>(refused.Rows.Count);
        foreach (var row in refused.Rows)
        {
            told.Add(row.Refusal switch
            {
                Stale stale when shown.TryGetValue(row.Index, out var given) => row with { Refusal = await Reread(stale, given).ConfigureAwait(false) },
                NotFound missing and not RowMissing { Reread: true } => row with { Refusal = await Gone(missing, row.Row).ConfigureAwait(false) },
                _ => row,
            });
        }

        return new RowsRefused<TId>(told, refused);

        async Task<IRefusal> Reread(Stale stale, Row<TId> row)
        {
            IReadOnlyList<FieldFailure> failures;
            try
            {
                failures = kind == ManyKind.Delete
                    ? await StaleExplanation.Deletion(row.Id, admitted, cancellationToken).ConfigureAwait(false)
                    : await StaleExplanation.Step(row.Id, admitted, apply, cancellationToken).ConfigureAwait(false);
            }
            catch (Forbidden kept)
            {
                return kept;
            }

            var said = failures.Count == 0 ? stale : new Stale(RefusalSentences.Said(failures, StaleWrite.Sentence()), failures, stale);
            if (await GeneratedModelWrites.FindUnnoted<TAggregate>(row.Id, cancellationToken).ConfigureAwait(false) is not { } current)
            {
                return Deleted(row.Id, stale);
            }

            var version = ((IStoredAggregate)current).Version;
            if (row.Pressed is { } pressed)
            {
                pressed.Told(current, version);
            }
            else
            {
                page.Refused(typeof(TAggregate), row.Id, version);
            }

            return ChangedMeanwhile.Reread(said);
        }

        async Task<IRefusal> Gone(NotFound missing, TId id) =>
            await GeneratedModelWrites.FindUnnoted<TAggregate>(id, cancellationToken).ConfigureAwait(false) is null ? Deleted(id, missing) : missing;

        RowMissing Deleted(TId id, Exception cause) => ShownDeletes.Gone<TAggregate>(page, id, cause, deletes: kind == ManyKind.Delete);
    }

    // One id, where it was given first, and what the page showed of it: its version, or for a press the row itself.
    private sealed record Row<TId>(int Index, TId Id, RowVersion? Shown, IShownAggregate? Pressed);
}
