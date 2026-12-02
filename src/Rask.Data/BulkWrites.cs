using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
using Rask.Cqrs;

namespace Rask.Data;

/// <summary>
///     The writes over many rows of one aggregate type, on the type itself: <c>Pairing.DeleteWhere(…)</c>,
///     <c>Period.UpdateWhere(…)</c>, <c>Fueling.UpdateEach(…)</c>, <c>Card.FindOrCreate(…)</c>, <c>Transaction.Import(…)</c>.
/// </summary>
/// <remarks>
///     <para>
///         Two shapes, for two needs. <b>A set write</b> — <c>UpdateWhere</c>, <c>DeleteWhere</c> — is one statement over
///         every row a predicate matches: no row is loaded, so the aggregate's own methods do not run, and it is for an
///         aggregate no rule is about (a flag, a stamp, a session row) — one that declares <c>Validate()</c> or
///         <c>ValidateDelete()</c> is refused, and written row by row instead. It still keeps what a save keeps:
///         the tenant and soft-delete filters, <c>UpdatedAt</c> and <c>Version</c>, the declared locks (<c>LockedBy</c>),
///         the unique and referenced-row messages, the data-changed notices. <b>A load per row</b> — <c>UpdateEach</c>,
///         <c>FindOrCreate</c>, <c>Import</c> — goes through the aggregate: its methods, its rules, its events.
///     </para>
///     <para>
///         Every one runs in a <c>Db.Transaction</c> of its own, or joins the one in progress. A set write counts as one
///         write of its type (<c>Pairing (set)</c>) toward <see cref="RaskDataOptions.OneAggregatePerTransaction" />; a
///         batch of <c>UpdateEach</c> or <c>Import</c> says why it writes many — each row is its own aggregate — and is let
///         through.
///     </para>
/// </remarks>
public static class BulkWrites
{
    extension<[DynamicallyAccessedMembers(DataTrimming.Entity)] T>(T)
        where T : class, IAggregate
    {
        /// <summary>
        ///     Deletes every row <paramref name="where" /> matches, in one statement — a soft-deleted aggregate's stamped
        ///     instead — and tells the pages showing them: <c>await Pairing.DeleteWhere(p =&gt; p.Pump == pumpId)</c>.
        /// </summary>
        /// <param name="where">Which rows, translated to the database's SQL; the tenant and soft-delete filters still apply.</param>
        /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
        /// <returns>How many rows were deleted.</returns>
        /// <exception cref="RaskValidationException">A row's parent is locked (<c>LockedBy</c>), or another row still refers to one.</exception>
        /// <exception cref="InvalidOperationException">
        ///     The aggregate says neither IDeletable nor ISoftDeletes, or it — or a child it holds — declares a rule a statement
        ///     cannot ask (<c>DeletionRules()</c>, a child's <c>LockedBy</c>): delete those one by one through <c>X.Delete(id)</c>.
        /// </exception>
#pragma warning disable CA1000 // the aggregate's own static is the DX
        public static Task<int> DeleteWhere(Expression<Func<T, bool>> where, CancellationToken cancellationToken = default) =>
            BulkSetWrite.Delete(where, cancellationToken);

        /// <summary>
        ///     Changes every row <paramref name="where" /> matches, in one statement, stamping <c>UpdatedAt</c> and bumping
        ///     <c>Version</c> as a save would: <c>await Period.UpdateWhere(p =&gt; p.Id == id, s =&gt; s.SetProperty(p =&gt; p.Closed, true))</c>.
        /// </summary>
        /// <param name="where">Which rows, translated to the database's SQL; the tenant and soft-delete filters still apply.</param>
        /// <param name="set">The columns to set, as EF Core's <c>ExecuteUpdate</c> takes them.</param>
        /// <param name="cancellationToken">Cancels the update; unset, the work this call belongs to does.</param>
        /// <returns>How many rows were changed.</returns>
        /// <remarks>
        ///     No row is loaded, so no <c>Rules()</c> could be asked: an aggregate that overrides them is refused, and
        ///     changes through <c>UpdateEach</c>, which loads each one. Its locks are asked — of the parent a row has, and the
        ///     one it is moved to — and a reference it sets is asked, as a save asks it, to name a row of the tenant in flight.
        /// </remarks>
        /// <exception cref="RaskValidationException">
        ///     A row's parent is locked (<c>LockedBy</c>), a reference it sets names another tenant's row (or none), or a
        ///     unique index refuses the change.
        /// </exception>
        /// <exception cref="InvalidOperationException">
        ///     The aggregate overrides <c>Rules()</c> (change it through <c>UpdateEach</c>), or the setters set a tenant-scoped
        ///     aggregate's <c>TenantId</c>, which would move its rows to another tenant.
        /// </exception>
        public static Task<int> UpdateWhere(
            Expression<Func<T, bool>> where, Action<UpdateSettersBuilder<T>> set, CancellationToken cancellationToken = default) =>
            BulkSetWrite.Update(where, set, cancellationToken);

        /// <summary>
        ///     Loads every aggregate <paramref name="where" /> matches, changes it through its own method and saves it — its
        ///     rules, events and notices as for one — <paramref name="batchSize" /> to a transaction:
        ///     <c>await Fueling.UpdateEach(f =&gt; codes.Contains(f.DriverChip), f =&gt; f.Match(plan))</c>.
        /// </summary>
        /// <param name="where">Which aggregates: the ones that match when it starts, in key order.</param>
        /// <param name="apply">The change, through the aggregate's own method.</param>
        /// <param name="batchSize">How many aggregates one transaction saves; 1 to 10 000.</param>
        /// <param name="cancellationToken">Cancels the rest; unset, the work this call belongs to does.</param>
        /// <returns>How many aggregates were saved.</returns>
        /// <remarks>
        ///     A refused batch rolls back alone and the refusal is thrown; the batches before it stay committed, so the change
        ///     should be one that can run twice. Inside a <c>Db.Transaction</c> it joins that one instead.
        /// </remarks>
        /// <exception cref="RaskValidationException">An aggregate's rules refused the change.</exception>
        public static Task<int> UpdateEach(
            Expression<Func<T, bool>> where, Action<T> apply, int batchSize = 500, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(apply);
            return BulkEach.Update<T>(where, aggregate =>
            {
                apply(aggregate);
                return Task.CompletedTask;
            }, batchSize, cancellationToken);
        }

        /// <summary>
        ///     Loads every aggregate <paramref name="where" /> matches, changes it through its own asynchronous method and saves
        ///     it, <paramref name="batchSize" /> to a transaction — as the synchronous overload does.
        /// </summary>
        /// <param name="where">Which aggregates: the ones that match when it starts, in key order.</param>
        /// <param name="apply">The change, through the aggregate's own method.</param>
        /// <param name="batchSize">How many aggregates one transaction saves; 1 to 10 000.</param>
        /// <param name="cancellationToken">Cancels the rest; unset, the work this call belongs to does.</param>
        /// <returns>How many aggregates were saved.</returns>
        /// <exception cref="RaskValidationException">An aggregate's rules refused the change.</exception>
        public static Task<int> UpdateEach(
            Expression<Func<T, bool>> where, Func<T, Task> apply, int batchSize = 500, CancellationToken cancellationToken = default) =>
            BulkEach.Update(where, apply, batchSize, cancellationToken);

        /// <summary>
        ///     The one aggregate <paramref name="match" /> finds, as it is stored — or, when none does, a new one
        ///     <paramref name="create" /> builds, saved through its rules:
        ///     <c>var card = await Card.FindOrCreate(c =&gt; c.Number == number, () =&gt; Card.FromFile(number))</c>.
        ///     A change to it is the aggregate's own operation, then <c>Save()</c>.
        /// </summary>
        /// <param name="match">
        ///     What makes one unique — back it with a unique index: when two callers create at once, the index refuses the
        ///     second insert and that caller is handed the row that won. A soft-deleted row is filtered out, so it never matches.
        /// </param>
        /// <param name="create">Builds the new one, through the aggregate's factory; not called when one matches.</param>
        /// <param name="cancellationToken">Cancels it; unset, the work this call belongs to does.</param>
        /// <returns>The aggregate found, loaded whole, or the one made, as saved.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="match" /> matched more than one.</exception>
        /// <exception cref="RaskValidationException">
        ///     The new one's rules refused it, or a unique index the match does not pin down did (inside a <c>Db.Transaction</c>,
        ///     the one behind the match too).
        /// </exception>
        public static Task<T> FindOrCreate(Expression<Func<T, bool>> match, Func<T> create, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(create);
            return BulkFindOrCreate.Run(match, () => Task.FromResult(create()), cancellationToken);
        }

        /// <summary>
        ///     The one aggregate <paramref name="match" /> finds, or a new one saved, as the synchronous overload does —
        ///     through an asynchronous factory.
        /// </summary>
        /// <param name="match">What makes one unique — back it with a unique index.</param>
        /// <param name="create">Builds the new one; not called when one matches.</param>
        /// <param name="cancellationToken">Cancels it; unset, the work this call belongs to does.</param>
        /// <returns>The aggregate found, loaded whole, or the one made, as saved.</returns>
        /// <exception cref="InvalidOperationException"><paramref name="match" /> matched more than one.</exception>
        /// <exception cref="RaskValidationException">The new one's rules refused it, or a unique index the match does not pin down did.</exception>
        public static Task<T> FindOrCreate(
            Expression<Func<T, bool>> match, Func<Task<T>> create, CancellationToken cancellationToken = default) =>
            BulkFindOrCreate.Run(match, create, cancellationToken);

        /// <summary>
        ///     Imports <paramref name="rows" />: each made by <paramref name="make" /> — the aggregate's factory — and saved
        ///     through its rules, a batch to a transaction, with a fresh change tracker for each:
        ///     <c>var result = await Transaction.Import(lines, line =&gt; Loaded(file, line), o =&gt; o.OnInvalid = ImportFailure.Collect)</c>.
        /// </summary>
        /// <typeparam name="TRow">The rows: a file's lines, an API's records.</typeparam>
        /// <param name="rows">The rows, read once, a batch at a time.</param>
        /// <param name="make">Builds the aggregate of one row; a <see cref="RaskValidationException" /> from it refuses the row.</param>
        /// <param name="configure">
        ///     <see cref="ImportOptions.BatchSize" /> and <see cref="ImportOptions.OnInvalid" />.
        /// </param>
        /// <param name="cancellationToken">Cancels the rest; unset, the work this call belongs to does.</param>
        /// <returns>How many were inserted, and the rows set aside with why.</returns>
        /// <exception cref="RaskValidationException">A row was refused, and <see cref="ImportOptions.OnInvalid" /> is <see cref="ImportFailure.Stop" />.</exception>
        /// <exception cref="InvalidOperationException"><see cref="ImportFailure.Collect" /> asked inside a <c>Db.Transaction</c>.</exception>
        public static Task<ImportResult<TRow>> Import<TRow>(
            IEnumerable<TRow> rows, Func<TRow, T> make, Action<ImportOptions>? configure = null,
            CancellationToken cancellationToken = default) =>
            BulkImport.Run(rows, make, configure, cancellationToken);
#pragma warning restore CA1000
    }
}
