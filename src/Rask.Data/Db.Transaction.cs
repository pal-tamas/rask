using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Wire;

namespace Rask.Data;

public static partial class Db
{
    /// <summary>
    ///     Runs <paramref name="work" /> in one database transaction: committed when it completes, rolled back when it
    ///     throws — and the exception rethrown.
    /// </summary>
    /// <param name="work">
    ///     The work. Every read (<c>Find</c>, <c>Where</c>, <c>Any</c>, <c>Count</c>, a read face) and every write
    ///     (<c>Create</c>, <c>Update</c>, <c>Save</c>, the unique checks) it makes WITHOUT a <c>db:</c> runs on this
    ///     transaction's connection, inside it.
    /// </param>
    /// <param name="isolation">
    ///     The isolation level to begin it at, or <see langword="null" /> to send none and get the database's own
    ///     default (read committed on SQL Server and PostgreSQL; SQLite is serializable, one writer at a time).
    /// </param>
    /// <param name="cancellationToken">Cancels the transaction; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the transaction has committed.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Called inside another <c>Db.Transaction</c> with a different <paramref name="isolation" />.
    /// </exception>
    /// <remarks>
    ///     <code>
    /// await Db.Transaction(async () =>
    /// {
    ///     if (await Seat.Count(s => ids.Contains(s.Id)) != ids.Count) return;
    ///     await Booking.Update(id, b => b.Move(ids));
    /// }, isolation: IsolationLevel.Serializable);
    ///     </code>
    ///     <para>
    ///         A <c>Db.Transaction</c> inside another one joins it: same connection, same transaction, committed or
    ///         rolled back by the outermost. It is not a savepoint — a throw inside rolls back the whole work unless
    ///         the outer catches it — and it may not ask for another isolation level.
    ///     </para>
    ///     <para>
    ///         A context handed in as <c>db:</c> joins the work and stays the caller's: once the transaction ends,
    ///         however it ends, the context is out of it and on its own connection again. So does the app's own context
    ///         on the same database used inside the block without <c>db:</c> — a LINQ read, <c>SaveChanges</c>, raw SQL —
    ///         even one created before it: it is enlisted before its first command and handed back the same way. Domain
    ///         events, the outbox's wake-up and the data-changed notices go out after the commit, and not at
    ///         all after a rollback. The work shares one connection, so its reads and writes run one at a time
    ///         (no <c>Task.WhenAll</c> over them). On a context whose execution strategy retries, a transient
    ///         failure runs the whole work again from the top.
    ///     </para>
    ///     <para>
    ///         A job or a mail queued inside is a row of the transaction and goes out only when it commits. The cache takes no
    ///         part: what the work stores in it or forgets there stays when the transaction is rolled back.
    ///     </para>
    /// </remarks>
    public static Task Transaction(Func<Task> work, IsolationLevel? isolation = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        return Transaction(
            async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            },
            isolation,
            cancellationToken);
    }

    /// <summary>
    ///     Runs <paramref name="work" /> in one database transaction and hands back what it returned, once committed.
    /// </summary>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <param name="work">The work; see <see cref="Transaction(Func{Task}, IsolationLevel?, CancellationToken)" />.</param>
    /// <param name="isolation">The isolation level, or <see langword="null" /> for the database's default.</param>
    /// <param name="cancellationToken">Cancels the transaction; unset, the work this call belongs to does.</param>
    /// <returns>What <paramref name="work" /> returned, after the commit.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Called inside another <c>Db.Transaction</c> with a different <paramref name="isolation" />.
    /// </exception>
    /// <remarks>
    ///     <code>
    /// var order = await Db.Transaction(async () => await Order.Create(model));
    ///     </code>
    /// </remarks>
    public static Task<T> Transaction<T>(
        Func<Task<T>> work, IsolationLevel? isolation = null, CancellationToken cancellationToken = default) =>
        Run(work, manyAggregates: null, isolation, cancellationToken);

    /// <summary>
    ///     Runs <paramref name="work" /> in one database transaction that writes more than one aggregate, saying why they
    ///     must commit together — committed when it completes, rolled back when it throws.
    /// </summary>
    /// <param name="work">The work; see <see cref="Transaction(Func{Task}, IsolationLevel?, CancellationToken)" />.</param>
    /// <param name="manyAggregates">
    ///     Why these aggregates are only valid together — <c>"The IBC filling and its withdrawals are only valid
    ///     together"</c>. An aggregate is the transaction boundary, so a transaction that writes a second one is a
    ///     decision, and this is where it is written down; <see cref="AggregatePolicy" /> refuses or reports a second
    ///     aggregate written without one.
    /// </param>
    /// <param name="isolation">The isolation level, or <see langword="null" /> for the database's default.</param>
    /// <param name="cancellationToken">Cancels the transaction; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the transaction has committed.</returns>
    /// <exception cref="ArgumentException"><paramref name="manyAggregates" /> is empty.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Called inside another <c>Db.Transaction</c> with a different <paramref name="isolation" />.
    /// </exception>
    /// <remarks>
    ///     <code>
    /// await Db.Transaction(async () =>
    /// {
    ///     await filling.Save();
    ///     foreach (var withdrawal in withdrawals) await withdrawal.Save();
    /// }, manyAggregates: "The IBC filling and its withdrawals are only valid together");
    ///     </code>
    ///     Inside another <c>Db.Transaction</c> it joins that one, and its reason then covers the whole of it: the
    ///     outermost block is the one transaction there is.
    /// </remarks>
    public static Task Transaction(
        Func<Task> work, string manyAggregates, IsolationLevel? isolation = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentException.ThrowIfNullOrWhiteSpace(manyAggregates);
        return Run(
            async () =>
            {
                await work().ConfigureAwait(false);
                return true;
            },
            manyAggregates,
            isolation,
            cancellationToken);
    }

    /// <summary>
    ///     Runs <paramref name="work" /> in one database transaction that writes more than one aggregate, saying why, and
    ///     hands back what it returned, once committed.
    /// </summary>
    /// <typeparam name="T">What the work returns.</typeparam>
    /// <param name="work">The work; see <see cref="Transaction(Func{Task}, IsolationLevel?, CancellationToken)" />.</param>
    /// <param name="manyAggregates">Why these aggregates are only valid together; see <see cref="Transaction(Func{Task}, string, IsolationLevel?, CancellationToken)" />.</param>
    /// <param name="isolation">The isolation level, or <see langword="null" /> for the database's default.</param>
    /// <param name="cancellationToken">Cancels the transaction; unset, the work this call belongs to does.</param>
    /// <returns>What <paramref name="work" /> returned, after the commit.</returns>
    /// <exception cref="ArgumentException"><paramref name="manyAggregates" /> is empty.</exception>
    /// <exception cref="InvalidOperationException">
    ///     Called inside another <c>Db.Transaction</c> with a different <paramref name="isolation" />.
    /// </exception>
    public static Task<T> Transaction<T>(
        Func<Task<T>> work, string manyAggregates, IsolationLevel? isolation = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(manyAggregates);
        return Run(work, manyAggregates, isolation, cancellationToken);
    }

    private static async Task<T> Run<T>(
        Func<Task<T>> work, string? manyAggregates, IsolationLevel? isolation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(work);
        cancellationToken = Ambient.Or(cancellationToken);

        if (AmbientTransaction.Current is { } outer)
        {
            RefuseAnotherIsolation(outer, isolation);
            outer.AllowManyAggregates(manyAggregates);
            return await work().ConfigureAwait(false);
        }

        var owner = CreateOwnContext();
        await using var ownerScope = owner.ConfigureAwait(false);

        // Inside the strategy, so a retrying one accepts a transaction it did not open — and suspends itself for
        // every context the work opens, which would otherwise refuse the transaction they join.
        List<Action<bool>> onceOver = [];
        var committed = false;
        T result;
        IReadOnlyList<Func<Task>> afterCommit;
        try
        {
            (result, afterCommit) = await owner.Database.CreateExecutionStrategy().ExecuteAsync(
                (owner, work, isolation, manyAggregates, onceOver),
                static (_, state, token) => Attempt(state.owner, state.work, state.isolation, state.manyAggregates, state.onceOver, token),
                verifySucceeded: null,
                cancellationToken).ConfigureAwait(false);
            committed = true;
        }
        finally
        {
            // Over, whichever way, and its locks are gone: a page refused inside reads its rows again now.
            AmbientTransaction.Over(onceOver, committed);
        }

        // Committed: what waited for it runs, each step whatever the one before did, and a failure is met as
        // RaskDataOptions.AfterCommitFailures says — logged by default, since the work it would report has happened.
        await AfterCommitSteps.Run(afterCommit).ConfigureAwait(false);

        return result;
    }

    private static async Task<(T Result, IReadOnlyList<Func<Task>> AfterCommit)> Attempt<T>(
        DbContext owner, Func<Task<T>> work, IsolationLevel? isolation, string? manyAggregates, List<Action<bool>> onceOver,
        CancellationToken cancellationToken)
    {
        // No level asked, or one that does not outlive its transaction: no extra round trip.
        if (IsolationReset.After(owner, isolation) is not { } reset)
        {
            return await InTransaction(owner, work, isolation, manyAggregates, onceOver, cancellationToken).ConfigureAwait(false);
        }

        // Held open past the transaction's end — commit, rollback or a throw — so the level it set is taken back on
        // this connection before the owner's dispose returns it to the pool, where the next read would inherit it.
        // The contexts the work joined share this one connection, so this covers them too.
        await owner.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await InTransaction(owner, work, isolation, manyAggregates, onceOver, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await IsolationReset.Run(owner, reset).ConfigureAwait(false);
            await owner.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }

    private static async Task<(T Result, IReadOnlyList<Func<Task>> AfterCommit)> InTransaction<T>(
        DbContext owner, Func<Task<T>> work, IsolationLevel? isolation, string? manyAggregates, List<Action<bool>> onceOver,
        CancellationToken cancellationToken)
    {
        // A retried attempt: the one before it rolled back.
        AmbientTransaction.Over(onceOver, committed: false);

        // No level asked, none sent: the database's own default, not one Rask picked for it.
        var transaction = isolation is { } level
            ? await owner.Database.BeginTransactionAsync(level, cancellationToken).ConfigureAwait(false)
            : await owner.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using var transactionScope = transaction.ConfigureAwait(false);

        IReadOnlyList<Func<Task>> afterCommit;
        IReadOnlyList<Func<Task>> onRollback;
        T result;
        using (var scope = AmbientTransaction.Enter(owner, transaction, isolation, manyAggregates, onceOver))
        {
            try
            {
                result = await work().ConfigureAwait(false);
            }
            catch
            {
                // The transaction is never committed now: what it could not take part in is taken back.
                await UndoAsync(scope.Abandon()).ConfigureAwait(false);
                throw;
            }

            (afterCommit, onRollback) = scope.End();
        }

        try
        {
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A commit that fails (a deferred constraint, a serialization failure, the connection lost) rolls back as surely as
            // work that threw: a file it stored is taken back too, or it stays behind with no row naming it.
            await UndoAsync(onRollback).ConfigureAwait(false);
            throw;
        }

        return (result, afterCommit);
    }

    private static async Task UndoAsync(IReadOnlyList<Func<Task>> undoes)
    {
        foreach (var undo in undoes)
        {
            await undo().ConfigureAwait(false);
        }
    }

    private static void RefuseAnotherIsolation(AmbientTransaction outer, IsolationLevel? asked)
    {
        if (asked is { } level && level != outer.Isolation)
        {
            throw new InvalidOperationException(
                $"This Db.Transaction asks for {level} isolation inside another Db.Transaction running at " +
                $"{outer.Isolation?.ToString() ?? "the database's default isolation"}. A nested Db.Transaction joins " +
                $"the outer one and cannot change its level: ask for {level} on the outermost Db.Transaction.");
        }
    }
}
