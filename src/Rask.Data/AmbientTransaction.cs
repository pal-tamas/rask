using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Rask.Data;

/// <summary>
///     The transaction <see cref="Db.Transaction(Func{Task}, IsolationLevel?, CancellationToken)" /> holds open, and
///     what every context opened inside it joins.
/// </summary>
/// <remarks>
///     <para>
///         A context is still opened per read and per write, and disposed by whoever opened it — joining only points
///         it at this connection and this transaction. Its owner never disposes them, so a context closing does not
///         end the work around it.
///     </para>
///     <para>
///         What must wait for the commit — a data change told to a session, a domain event published, the outbox
///         woken — is queued here instead of on the joined context, which commits nothing itself and is long
///         disposed by the time this commits.
///     </para>
/// </remarks>
internal sealed class AmbientTransaction
{
    private static readonly AsyncLocal<AmbientTransaction?> Open = new();

    private readonly DbConnection _connection;
    private readonly string? _connectionString;
    private readonly DbTransaction _transaction;
    private readonly List<Func<Task>> _afterCommit = [];
    private readonly List<Func<Task>> _onRollback = [];
    private readonly List<AdmittedContext> _admitted = [];
    private readonly List<Action<bool>> _onceOver;
    private bool _ended;

    private AmbientTransaction(
        DbContext owner, DbTransaction transaction, IsolationLevel? isolation, string? manyAggregates, List<Action<bool>> onceOver)
    {
        _onceOver = onceOver;
        _connection = owner.Database.GetDbConnection();
        _connectionString = owner.Database.GetConnectionString();
        _transaction = transaction;
        Isolation = isolation;
        ManyAggregates = manyAggregates;
    }

    /// <summary>The level the outermost call asked for, or <see langword="null" /> for the database's default.</summary>
    internal IsolationLevel? Isolation { get; }

    /// <summary>
    ///     Why this transaction may write more than one aggregate — the <c>manyAggregates:</c> its outermost call, or a
    ///     call that joined it, stated — or <see langword="null" /> while none has.
    /// </summary>
    internal string? ManyAggregates { get; private set; }

    /// <summary>The aggregates its saves have written so far, each once (<see cref="OneAggregatePerTransactionInterceptor" />).</summary>
    internal WrittenAggregates Written { get; } = new();

    /// <summary>Whether a <see cref="TransactionRecording" /> waits for this transaction, so its writes are counted.</summary>
    internal bool Recorded { get; private set; }

    /// <summary>
    ///     Lets a joined <c>Db.Transaction(…, manyAggregates: …)</c> state its reason for the whole transaction: a nested
    ///     block is not a transaction of its own, so what it writes is the outermost one's to answer for.
    /// </summary>
    internal void AllowManyAggregates(string? reason) => ManyAggregates ??= reason;

    /// <summary>
    ///     The transaction in progress in this flow, or <see langword="null" />. One that has ended — a task started
    ///     inside and still running after the commit — is not in progress: that task opens contexts of its own again.
    /// </summary>
    internal static AmbientTransaction? Current => Open.Value is { _ended: false } open ? open : null;

    /// <summary>
    ///     Whether the database has ended the transaction in progress on a refused statement (SQL Server under
    ///     <c>XACT_ABORT ON</c>): nothing more can run in it, though the block has yet to hear of it.
    /// </summary>
    internal static bool HasEnded => Current is { _transaction.Connection: null };

    /// <summary>The ambient transaction <paramref name="context" /> joined, or <see langword="null" />.</summary>
    internal static AmbientTransaction? Of(DbContext? context) =>
        context is not null && Current is { } current &&
        ReferenceEquals(context.Database.CurrentTransaction?.GetDbTransaction(), current._transaction)
            ? current
            : null;

    // Once, as Rask.Data loads — not first-wins on every Enter: an event published inside reaches the live pages that
    // handle it once this commits, and not on a rollback; and what Rask starts from inside — a repaint, a render a
    // StateHasChanged asks for, a query's fetch — runs outside. Both read the flow's transaction, never a host's.
#pragma warning disable CA2255 // a library module initializer is the point: in place before any transaction opens
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void KnowTheFlow()
    {
        LiveEvents.DeferUntilCommit = DeferUntilCommit;
        SpawnedWork.Leave = Leave;
        SpawnedWork.InProgress = static () => Current is not null;
        SpawnedWork.Keep = Keep;
    }

    /// <summary>
    ///     Makes <paramref name="transaction" /> the one every context in this flow joins, until disposed. What waits for its
    ///     end, however it ends, is kept in <paramref name="onceOver" />, for whoever opened it to run.
    /// </summary>
    internal static Scope Enter(
        DbContext owner, IDbContextTransaction transaction, IsolationLevel? isolation, string? manyAggregates = null,
        List<Action<bool>>? onceOver = null)
    {
        var entered = new AmbientTransaction(owner, transaction.GetDbTransaction(), isolation, manyAggregates, onceOver ?? []);

        // A test's Db.Record() hears of the transaction once it commits, with what it wrote.
        if (TransactionRecording.Current is { } recording)
        {
            entered.Recorded = true;
            entered.AfterCommit(() => recording.Add(new RecordedTransaction([.. entered.Written.All], entered.ManyAggregates)));
        }

        return new Scope(entered);
    }

    /// <summary>
    ///     Clears the transaction in progress from this flow until disposed, for work Rask starts from inside the block
    ///     to run beside or after it: its reads open connections of their own, at the database's default isolation,
    ///     and never take the transaction's locks. <see langword="null" />, allocating nothing, when there is none.
    /// </summary>
    internal static IDisposable? Leave() => Current is null ? null : new Left(Open.Value);

    /// <summary>
    ///     Clears the transaction in progress from this flow until disposed when the database has already ended it — SQL
    ///     Server under <c>XACT_ABORT ON</c> rolls the whole transaction back on a refused statement, and its
    ///     <see cref="DbTransaction.Connection" /> is gone — so a read Rask makes about the refusal (the row a store
    ///     sentence names) runs on a connection of its own instead of failing to enlist. <see langword="null" /> while the
    ///     transaction is alive, or when there is none.
    /// </summary>
    internal static IDisposable? LeaveIfEnded() => HasEnded ? new Left(Open.Value) : null;

    private static bool Keep(Action<bool> work)
    {
        if (Current is not { } open)
        {
            return false;
        }

        open._onceOver.Add(work);
        return true;
    }

    /// <summary>Runs what waited for a transaction's end, now that it has: the last first, so what it takes back is taken back in order.</summary>
    internal static void Over(List<Action<bool>> onceOver, bool committed)
    {
        Action<bool>[] waited = [.. onceOver];
        onceOver.Clear();
        Array.Reverse(waited);
        foreach (var work in waited)
        {
            work(committed);
        }
    }

    private static bool DeferUntilCommit(Func<Task> work)
    {
        if (Current is not { } open)
        {
            return false;
        }

        open.AfterCommit(work);
        return true;
    }

    /// <summary>
    ///     <paramref name="context" />, freshly opened by its caller, enlisted in the transaction in progress — or as it
    ///     was when there is none. A battery's queue (<c>Jobs.Enqueue</c>, <c>Mail.Send</c>) opens its context here, so
    ///     its row commits with the work and is gone on a rollback.
    /// </summary>
    /// <exception cref="InvalidOperationException">The context is on another database than the transaction.</exception>
    /// <remarks>
    ///     Not handed back: a joined context is the opener's own, opened for this one write and disposed by it.
    /// </remarks>
    internal static TContext Join<TContext>(TContext context)
        where TContext : DbContext
    {
        if (Current is not { } current)
        {
            return context;
        }

        try
        {
            current.Enlist(context);
            return context;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    /// <summary>
    ///     A context the caller handed in as <c>db:</c>, enlisted in the transaction in progress when there is one. It is
    ///     the caller's: never disposed here, and handed back as it came — out of the transaction, on its own connection —
    ///     however the transaction ends.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The context is on another database, is in a transaction of its own, or has its connection open already.
    /// </exception>
    internal static void Admit(DbContext context) => Current?.Admitted(context);

    /// <summary>
    ///     Joins <paramref name="context" /> — the app's own, about to run a command or open its connection — to the
    ///     transaction in progress, so raw SQL it runs inside the block runs inside the transaction. Handed back as it came
    ///     once the transaction ends, like a <c>db:</c> context. Left alone when it is on another database, in a
    ///     transaction of its own or on a connection its owner opened: there it runs as it always did, and a <c>db:</c>
    ///     call with it is still refused.
    /// </summary>
    /// <returns><see langword="true" /> when it joined just now, so the connection it was about to open stays closed.</returns>
    internal static bool JoinBeforeUse(DbContext? context)
    {
        if (Joinable(context) is not { } current)
        {
            return false;
        }

        current.Admitted(context!);
        return true;
    }

    /// <summary>
    ///     Refuses a transaction of its own on <paramref name="context" /> when it is inside the transaction in progress
    ///     — joined already, or joining at its first use — instead of EF Core's "already in a transaction".
    /// </summary>
    /// <exception cref="InvalidOperationException">The context is inside <c>Db.Transaction</c>.</exception>
    internal static void RefuseOwnTransaction(DbContext context)
    {
        if (Of(context) is not null || Joinable(context) is not null)
        {
            throw new InvalidOperationException(
                $"This {context.GetType().Name} is already inside Db.Transaction(...), and the block's transaction is " +
                "the one it uses, so it cannot begin another. Remove the BeginTransaction call — Db.Transaction " +
                "commits this work with the rest, or rolls it all back — or run this outside the block.");
        }
    }

    /// <summary>
    ///     Refuses <c>Migrate</c>, <c>EnsureCreated</c> and the rest of EF Core's schema work on a context inside the
    ///     transaction in progress, which would change the schema in a transaction the block may still roll back.
    /// </summary>
    /// <exception cref="InvalidOperationException">The context has joined <c>Db.Transaction</c>.</exception>
    internal static void RefuseSchemaWork(DbContext? context)
    {
        if (Of(context) is not null)
        {
            throw new InvalidOperationException(
                $"This {context!.GetType().Name} is inside Db.Transaction(...), so Migrate or EnsureCreated would " +
                "change the schema inside a transaction the block may still roll back. Run schema work outside " +
                "Db.Transaction — at startup, before any block begins.");
        }
    }

    // The transaction in progress when the context would join it at its first use, else null: it is on the same
    // database, in no transaction of its own and on no connection its owner opened.
    private static AmbientTransaction? Joinable(DbContext? context) =>
        context is not null && Current is { } current && context.Database.CurrentTransaction is null &&
        string.Equals(context.Database.GetConnectionString(), current._connectionString, StringComparison.Ordinal) &&
        context.Database.GetDbConnection().State == ConnectionState.Closed
            ? current
            : null;

    // Enlists a context the caller still holds, and remembers it to hand back once this ends.
    private void Admitted(DbContext context)
    {
        if (Enlist(context) is { } admitted)
        {
            _admitted.Add(admitted);
        }
    }

    // Points the context at this transaction's connection and enlists it — refusing, never silently running it outside.
    // Hands back what it was on before, or null when it had joined already.
    private AdmittedContext? Enlist(DbContext context)
    {
        if (ReferenceEquals(context.Database.CurrentTransaction?.GetDbTransaction(), _transaction))
        {
            return null;
        }

        if (context.Database.CurrentTransaction is not null)
        {
            throw Refused(context, "is in a transaction of its own");
        }

        if (!string.Equals(context.Database.GetConnectionString(), _connectionString, StringComparison.Ordinal))
        {
            throw Refused(context, "is on another database (its connection string differs)");
        }

        var connection = context.Database.GetDbConnection();
        if (!ReferenceEquals(connection, _connection) && connection.State != ConnectionState.Closed)
        {
            throw Refused(context, "already has its own connection open");
        }

        var admitted = AdmittedContext.Capture(context);
        context.Database.SetDbConnection(_connection, contextOwnsConnection: false);
        context.Database.UseTransaction(_transaction);
        return admitted;
    }

    // Every db: context back as its caller handed it in. One its caller disposed meanwhile has nothing to get back.
    private void HandBack()
    {
        foreach (var admitted in _admitted)
        {
            try
            {
                admitted.Restore(_transaction);
            }
            catch (ObjectDisposedException)
            {
                // Disposed by its caller inside the work: nobody holds it any more.
            }
        }

        _admitted.Clear();
    }

    private static InvalidOperationException Refused(DbContext context, string why) =>
        new($"A {context.GetType().Name} used inside Db.Transaction {why}, so it cannot join the transaction — and " +
            "running it outside would let it commit what the transaction rolls back. Use a context on the same " +
            "connection string, opened inside the Db.Transaction, or move this work out of it.");

    /// <summary>Runs <paramref name="work" /> once this transaction commits; never, when it rolls back.</summary>
    internal void AfterCommit(Func<Task> work) => _afterCommit.Add(work);

    /// <summary>Runs <paramref name="work" /> once this transaction commits; never, when it rolls back.</summary>
    internal void AfterCommit(Action work) =>
        _afterCommit.Add(() =>
        {
            work();
            return Task.CompletedTask;
        });

    /// <summary>
    ///     Runs <paramref name="undo" /> once the work throws and this transaction rolls back; never, when it commits.
    ///     For what was written where the transaction cannot reach — a file's bytes on a disk or in a bucket — so a
    ///     rollback takes it back too. It runs outside the transaction, and must not throw: it is a cleanup on the way
    ///     out of a failure, and the failure is what reaches the caller.
    /// </summary>
    internal void OnRollback(Func<Task> undo) => _onRollback.Add(undo);

    // The flow outside the transaction, for as long as the work Rask starts there takes to start.
    private sealed class Left : IDisposable
    {
        private readonly AmbientTransaction? _left;

        internal Left(AmbientTransaction? left)
        {
            _left = left;
            Open.Value = null;
        }

        public void Dispose() => Open.Value = _left;
    }

    /// <summary>What the outermost call holds: the flow's binding, restored on dispose.</summary>
    internal sealed class Scope : IDisposable
    {
        private readonly AmbientTransaction? _previous;
        private readonly AmbientTransaction _entered;

        internal Scope(AmbientTransaction entered)
        {
            _previous = Open.Value;
            _entered = entered;
            Open.Value = entered;
        }

        /// <summary>
        ///     Ends the transaction for this flow and hands back what waits for its commit, and what undoes it should the
        ///     commit itself fail.
        /// </summary>
        internal (IReadOnlyList<Func<Task>> AfterCommit, IReadOnlyList<Func<Task>> OnRollback) End()
        {
            _entered._ended = true;
            Open.Value = _previous;
            return (_entered._afterCommit, _entered._onRollback);
        }

        /// <summary>Ends the transaction for this flow, the work having thrown, and hands back what undoes it.</summary>
        internal IReadOnlyList<Func<Task>> Abandon()
        {
            _entered._ended = true;
            Open.Value = _previous;
            return _entered._onRollback;
        }

        /// <summary>Ends the transaction for this flow and hands every <c>db:</c> context back as it came.</summary>
        public void Dispose()
        {
            _entered._ended = true;
            Open.Value = _previous;
            _entered.HandBack();
        }
    }
}
