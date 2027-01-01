using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data;

/// <summary>
///     The generated <c>X.Create(rows)</c>: every row made by the opener <c>X.Create(row)</c> runs, and all of them saved by
///     one save in one <c>Db.Transaction</c> — its own, or the one in progress.
/// </summary>
/// <remarks>
///     <para>
///         The openers run in the order of the rows, one after another: each up to where it would save
///         (<see cref="RowTurn{TAggregate}" />), its draft's rules, its roles, its <c>before</c> and its policy asked as for one
///         row. Then the set is saved, and each opener ends, again in order. No row is stored while an opener builds, so one
///         that reads the table finds none of the others.
///     </para>
///     <para>
///         A row refused refuses the call, and the transaction rolls back. The rules that need no write are still asked of
///         the other rows, so <see cref="RowsRefused{TRow}" /> names every row they refuse, whichever refusal it is
///         (<see cref="IRefusal" />). A fault, and roles the caller does not hold, end the call as they end <c>X.Create(row)</c>.
///     </para>
///     <para>
///         It counts as one write of the set (<see cref="SavedRows.Set" />), as <c>X.Where(…).ExecuteUpdate(…)</c> does: one operation
///         over many of one aggregate, whose rows are only wanted together.
///     </para>
/// </remarks>
internal static class ManyCreate
{
    internal static async Task<IReadOnlyList<TAggregate>> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        IEnumerable<TRow> rows, Func<TRow, Task<TAggregate>> opener, string? manyAggregates, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(opener);
        cancellationToken = Ambient.Or(cancellationToken);

        // Read once, before the transaction: a retried attempt opens the same rows again.
        TRow[] given = [.. rows];
        return given.Length == 0
            ? []
            : await GeneratedOperations.InTransaction(manyAggregates, () => Attempt(given, opener, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<TAggregate>> Attempt<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        TRow[] rows, Func<TRow, Task<TAggregate>> opener, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var turns = new List<RowTurn<TAggregate>>(rows.Length);
        try
        {
            var refused = await Open(rows, opener, turns, cancellationToken).ConfigureAwait(false);
            if (refused.Count > 0)
            {
                refused.AddRange(await RefusedByTheirRules(rows, turns, cancellationToken).ConfigureAwait(false));
                throw new RowsRefused<TRow>([.. refused.OrderBy(static row => row.Index)]);
            }

            await Save(rows, turns, cancellationToken).ConfigureAwait(false);
            return await Finish(rows, turns).ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            foreach (var turn in turns)
            {
                await turn.Abandon(failure).ConfigureAwait(false);
            }

            throw;
        }
    }

    // Every opener up to its save, in order; the rows a rule refused on the way.
    private static async Task<List<RefusedRow<TRow>>> Open<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        TRow[] rows, Func<TRow, Task<TAggregate>> opener, List<RowTurn<TAggregate>> turns, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var refused = new List<RefusedRow<TRow>>();
        for (var i = 0; i < rows.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = rows[i];
            var index = i;
            var turn = new RowTurn<TAggregate>(made => SaveAlone(made, index, cancellationToken));
            turns.Add(turn);
            try
            {
                await turn.Start(() => opener(row)).ConfigureAwait(false);
            }
            catch (Exception thrown) when (OfRow(thrown) is { } refusal)
            {
                refused.Add(new RefusedRow<TRow>(i, row, refusal));
            }
            catch (DbException) when (refused.Count > 0)
            {
                // The database ended the transaction with the refusal before: what is known already is the answer.
                break;
            }

            if (refused.Count > 0 && AmbientTransaction.HasEnded)
            {
                break;
            }
        }

        return refused;
    }

    // The one save of every row that waits for it. An opener that ended by itself saved its row, or found it stored.
    private static async Task Save<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        TRow[] rows, List<RowTurn<TAggregate>> turns, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        if (!turns.Exists(static turn => turn.Built is not null))
        {
            return;
        }

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        await Stage(context, turns, cancellationToken).ConfigureAwait(false);
        try
        {
            await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (UnprocessableContent refusal) when (Split(rows, refusal) is { Count: > 0 } refused)
        {
            throw new RowsRefused<TRow>(refused, refusal);
        }
        catch (Exception thrown) when (OfRow(thrown) is not null)
        {
            // A rule said no and no field says whose: each row is asked alone, until the ones that say so are known.
            throw await RefusedAlone(rows, turns, cancellationToken).ConfigureAwait(false) is { Count: > 0 } refused
                ? new RowsRefused<TRow>(refused, thrown)
                : thrown;
        }

        foreach (var turn in turns)
        {
            if (turn.Built is { } saved)
            {
                AggregateSave.RememberUnlessKnown(context, saved);
            }
        }
    }

    // The save of the one row whose opener cannot wait: of the set still, and refused as X.Create(row) is.
    internal static async Task SaveAlone<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        TAggregate aggregate, int row, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        await Stage(context, SavedRows.On(context, typeof(TAggregate)), aggregate, row, cancellationToken).ConfigureAwait(false);
        try
        {
            await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (UnprocessableContent refusal) when (RowFields.ByRow(refusal.Failures) is { } failures && failures.TryGetValue(row, out var own))
        {
            throw new FieldsRefused(own, refusal);
        }

        // What was deleted has no next save to compare with.
        if (aggregate is not IStoredAggregate { DeleteMarked: true })
        {
            AggregateSave.RememberUnlessKnown(context, aggregate);
        }
    }

    // Each opener's own end, in order: what it does with the aggregate saved, and what it hands back.
    private static async Task<IReadOnlyList<TAggregate>> Finish<TAggregate, TRow>(TRow[] rows, List<RowTurn<TAggregate>> turns)
        where TAggregate : class, IAggregate
    {
        var made = new TAggregate[rows.Length];
        for (var i = 0; i < made.Length; i++)
        {
            try
            {
                made[i] = await turns[i].Finish().ConfigureAwait(false);
            }
            catch (Exception thrown) when (OfRow(thrown) is { } refusal)
            {
                throw new RowsRefused<TRow>([new RefusedRow<TRow>(i, rows[i], refusal)]);
            }
        }

        return made;
    }

    // What Saving(), Creating() and the columns refuse of the rows that did open, asked as the save would, with nothing
    // written: the call is refused already, and says every row at once.
    private static async Task<List<RefusedRow<TRow>>> RefusedByTheirRules<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        TRow[] rows, List<RowTurn<TAggregate>> turns, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        if (AmbientTransaction.HasEnded)
        {
            return [];
        }

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        try
        {
            await Stage(context, turns, cancellationToken).ConfigureAwait(false);
            await DomainValidation.CheckAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (UnprocessableContent refusal) when (Split(rows, refusal) is { Count: > 0 } split)
        {
            return split;
        }
        catch (Exception thrown) when (OfRow(thrown) is not null)
        {
            return await RefusedAlone(rows, turns, cancellationToken).ConfigureAwait(false);
        }
        catch (DbException)
        {
            // A rule that reads found the transaction gone: the rows refused already are the answer.
        }

        return [];
    }

    // The rules of each row that opened, asked of it alone: what refuses the whole of an aggregate — a Conflict its Saving()
    // throws — names no field, and so no row.
    private static async Task<List<RefusedRow<TRow>>> RefusedAlone<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        TRow[] rows, List<RowTurn<TAggregate>> turns, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var refused = new List<RefusedRow<TRow>>();
        for (var i = 0; i < turns.Count && !AmbientTransaction.HasEnded; i++)
        {
            if (turns[i].Built is not { } aggregate)
            {
                continue;
            }

            var context = Db.CreateContext();
            await using var contextScope = context.ConfigureAwait(false);
            try
            {
                await Stage(context, SavedRows.On(context, typeof(TAggregate)), aggregate, i, cancellationToken).ConfigureAwait(false);
                await DomainValidation.CheckAsync(context, cancellationToken).ConfigureAwait(false);
            }
            catch (UnprocessableContent refusal) when (Split(rows, refusal) is { Count: > 0 } split)
            {
                refused.AddRange(split);
            }
            catch (Exception thrown) when (OfRow(thrown) is { } refusal)
            {
                refused.Add(new RefusedRow<TRow>(i, rows[i], refusal));
            }
        }

        return refused;
    }

    // What is wrong with a row; the roles the caller does not hold are wrong with the call, and end it as they end one row's.
    private static IRefusal? OfRow(Exception thrown) => thrown is NotAdmitted { ByRole: true } ? null : thrown as IRefusal;

    // Stages every row that waits for the save on one context, each told which row it is.
    private static async Task Stage<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        DbContext context, List<RowTurn<TAggregate>> turns, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var saved = SavedRows.On(context, typeof(TAggregate));
        for (var i = 0; i < turns.Count; i++)
        {
            if (turns[i].Built is { } aggregate)
            {
                await Stage(context, saved, aggregate, i, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static Task<TAggregate> Stage<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        DbContext context, SavedRows saved, TAggregate aggregate, int row, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        saved.Add(aggregate, row);

        // Its opener's rule was asked as it was built, so the save asks no other.
        WriteAuthorization.Admit(aggregate);
        return GeneratedModelWrites.Save(aggregate, context, cancellationToken);
    }

    // The save's refusal, row by row; empty when it names no row.
    private static List<RefusedRow<TRow>> Split<TRow>(TRow[] rows, UnprocessableContent refusal) =>
        RowFields.ByRow(refusal.Failures) is { } failures
            ? [.. failures.Select(row => new RefusedRow<TRow>(row.Key, rows[row.Key], new FieldsRefused(row.Value, refusal)))]
            : [];
}
