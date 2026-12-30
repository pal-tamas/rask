using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.AspNetCore.Authorization;
using Rask.Core.Authorization;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     The run of every generated operation entry — <c>await Supply.Change(id, version, details, parts)</c> — that a
///     public method of an aggregate gets: one transaction around the load, the method and the save.
/// </summary>
/// <remarks>
///     <para>
///         Called by generated code, which lives in the application's assembly and so cannot reach an
///         <c>internal</c> member. Not an API to write against: call the entry on the aggregate.
///     </para>
///     <para>
///         In order, inside one <c>Db.Transaction</c>: the roles of its <c>[Authorize]</c> are asked of the signed-in
///         principal, before anything is read; the aggregate is loaded at the version the caller read
///         (<c>Find(id, version)</c>) and its policy, if any, asked of it; the method runs on it; and it is saved, which asks its
///         <c>Validate()</c> first. A refusal anywhere — a stale version, a rule, a <c>Refuse</c> — rolls back the
///         whole operation and reaches the caller as the <see cref="UnprocessableContent" /> a form shows.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedOperations
{
    /// <summary>Runs one operation of <typeparamref name="TAggregate" /> as one write.</summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks — every attribute met — or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">
    ///     It was saved by someone else since <paramref name="version" />, or a rule refused the change.
    /// </exception>
    public static Task Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        RowVersion? version,
        Func<TAggregate, Task> apply,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate =>
        Run(operation, rule, manyAggregates: null, forUpdate: null, key, version, apply, given: null, cancellationToken);

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> as one write, as
    ///     <see cref="Run{TAggregate}(string, IAuthorizeData[], object, RowVersion?, Func{TAggregate, Task}, CancellationToken)" /> does —
    ///     with the reason its <c>Configure</c> gives for writing more than one aggregate
    ///     (<c>b.Operation(x =&gt; x.M, manyAggregates: "…")</c>), and the rows it locks before the load
    ///     (<c>forUpdate: true</c>, <c>forUpdate: x =&gt; x.Parts</c>).
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">
    ///     Why the operation writes more than one aggregate, for <c>Db.Transaction(…, manyAggregates: …)</c>, or
    ///     <see langword="null" /> for one that writes its own alone.
    /// </param>
    /// <param name="forUpdate">
    ///     Locks the rows the operation reads before it changes them, given the id (<see cref="GeneratedLocks" />), or
    ///     <see langword="null" /> for none.
    /// </param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <param name="given">
    ///     The ids of other aggregates the operation is handed, asked before the method runs; <see langword="null" /> for none.
    /// </param>
    /// <returns>A task that completes once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">
    ///     It was saved by someone else since <paramref name="version" />, a rule refused the change, or an id it was
    ///     handed names no row.
    /// </exception>
    public static Task Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        RowVersion? version,
        Func<TAggregate, Task> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);

        return Ran<TAggregate, bool>(operation, rule, manyAggregates, forUpdate, key, version, async aggregate =>
        {
            await apply(aggregate).ConfigureAwait(false);
            return true;
        }, given, new TAggregate?[1], cancellationToken);
    }

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> as one write, as
    ///     <see cref="Run{TAggregate}(string, IAuthorizeData[], object, RowVersion?, Func{TAggregate, Task}, CancellationToken)" /> does —
    ///     and hands back what the step returns: the aggregate itself, saved, for a generated <c>Update</c> or a step that
    ///     returns its own aggregate.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <typeparam name="TResult">What the step returns.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>What <paramref name="apply" /> returned, once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">A rule refused the change.</exception>
    /// <exception cref="Stale">It was saved by someone else since <paramref name="version" />.</exception>
    public static Task<TResult> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TResult>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        RowVersion? version,
        Func<TAggregate, Task<TResult>> apply,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate =>
        Run<TAggregate, TResult>(operation, rule, manyAggregates: null, forUpdate: null, key, version, apply, given: null, cancellationToken);

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> as one write and hands back what the step returns, as
    ///     <see cref="Run{TAggregate}(string, IAuthorizeData[], string, Func{object, CancellationToken, Task}, object, RowVersion?, Func{TAggregate, Task}, GivenIds, CancellationToken)" />
    ///     runs it.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <typeparam name="TResult">What the step returns.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">Why the operation writes more than one aggregate, or <see langword="null" />.</param>
    /// <param name="forUpdate">Locks the rows the operation reads before it changes them, or <see langword="null" />.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>What <paramref name="apply" /> returned, once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">A rule refused the change, or an id it was handed names no row.</exception>
    /// <exception cref="Stale">It was saved by someone else since <paramref name="version" />.</exception>
    public static Task<TResult> Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TResult>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        RowVersion? version,
        Func<TAggregate, Task<TResult>> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);
        return Ran(operation, rule, manyAggregates, forUpdate, key, version, apply, given, new TAggregate?[1], cancellationToken);
    }

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> with the request it was called with, checked by what the
    ///     request was read as (<see cref="GeneratedRequest{TAggregate}" />) — what a generated
    ///     <c>Supply.Update(id, request)</c> does.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">Why the operation writes more than one aggregate, or <see langword="null" />.</param>
    /// <param name="forUpdate">Locks the rows the operation reads before it changes them, or <see langword="null" />.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="request">The request the entry was called with.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">A rule refused the change, or an id it was handed names no row.</exception>
    /// <exception cref="Stale">Something the request holds was saved by someone else since it was read.</exception>
    public static Task RunRequest<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        GeneratedRequest<TAggregate> request,
        Func<TAggregate, Task> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(apply);
        return RunRequest<TAggregate, bool>(operation, rule, manyAggregates, forUpdate, key, request, async aggregate =>
        {
            await apply(aggregate).ConfigureAwait(false);
            return true;
        }, given, cancellationToken);
    }

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> with the request it was called with, checked by what the
    ///     request was read as (<see cref="GeneratedRequest{TAggregate}" />) — what a generated
    ///     <c>Supply.Update(id, request)</c> does.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <typeparam name="TResult">What the step returns.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">Why the operation writes more than one aggregate, or <see langword="null" />.</param>
    /// <param name="forUpdate">Locks the rows the operation reads before it changes them, or <see langword="null" />.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="request">The request the entry was called with.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>What <paramref name="apply" /> returned, once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">A rule refused the change, or an id it was handed names no row.</exception>
    /// <exception cref="Stale">Something the request holds was saved by someone else since it was read.</exception>
    public static Task<TResult> RunRequest<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TResult>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        GeneratedRequest<TAggregate> request,
        Func<TAggregate, Task<TResult>> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);
        if (!request.WasReadOff(key))
        {
            return Unread();
        }

        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);
        var saved = default(TAggregate);
        if (PageVersions.Page is not { } page)
        {
            return Written(onPage: null);
        }

        // The request answers a save made since itself; what is left is a row gone meanwhile, and the page's own commit.
        return ShownWrites.Written(page, key, shown: false, () => Written(page), () => saved, cancellationToken);

        async Task<TResult> Unread()
        {
            var stored = new TAggregate?[1];
            var result = await Ran(operation, rule, manyAggregates, forUpdate, key, request.Version, apply, given, stored, cancellationToken).ConfigureAwait(false);
            request.NoteSaved(stored[0]);
            return result;
        }

        Task<TResult> Written(IPageVersions? onPage) => request.Written(key, onPage, async stored =>
        {
            var result = await RanOnce(
                operation, rule, manyAggregates, forUpdate, key, request.Version, apply, given, stored, request.Admits, cancellationToken).ConfigureAwait(false);
            saved = stored[0];
            return result;
        }, cancellationToken);
    }

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> on each aggregate whose id is given, as one write — what a
    ///     generated <c>await Parcel.MoveTo(ids, shelf)</c> does: every row, or none. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <typeparam name="TId">Its id.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">Why the operation writes a second aggregate type, or <see langword="null" />.</param>
    /// <param name="forUpdate">Locks the rows the operation reads before it changes them, or <see langword="null" />.</param>
    /// <param name="ids">The aggregates' ids; one given twice is run once, and none runs nothing.</param>
    /// <param name="apply">Calls the method on a loaded aggregate.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once all of them have committed.</returns>
    /// <exception cref="RowsRefused{TRow}">Rows were refused, so nothing was saved: each of them, and why.</exception>
    public static Task RunMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        IEnumerable<TId> ids,
        Func<TAggregate, Task> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        ArgumentNullException.ThrowIfNull(apply);
        return RunMany<TAggregate, TId, bool>(operation, rule, manyAggregates, forUpdate, ids, async aggregate =>
        {
            await apply(aggregate).ConfigureAwait(false);
            return true;
        }, given, cancellationToken);
    }

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> on each aggregate whose id is given, as one write — what a
    ///     generated <c>await Parcel.MoveTo(ids, shelf)</c> does: every row, or none. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <typeparam name="TId">Its id.</typeparam>
    /// <typeparam name="TResult">What the step returns.</typeparam>
    /// <param name="operation">The method's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">Why the operation writes a second aggregate type, or <see langword="null" />.</param>
    /// <param name="forUpdate">Locks the rows the operation reads before it changes them, or <see langword="null" />.</param>
    /// <param name="ids">The aggregates' ids; one given twice is run once, and none runs nothing, in no transaction.</param>
    /// <param name="apply">Calls the method on a loaded aggregate.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>What <paramref name="apply" /> returned for each, in the order of the ids, once all of them have committed.</returns>
    /// <exception cref="RowsRefused{TRow}">Rows were refused, so nothing was saved: each of them, and why.</exception>
    public static Task<IReadOnlyList<TResult>> RunMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId, TResult>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        IEnumerable<TId> ids,
        Func<TAggregate, Task<TResult>> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(apply);
        return ManySteps.Run(
            new ManyOperation(ManyKind.Step, operation, rule) { ManyAggregates = manyAggregates, ForUpdate = forUpdate, Given = given },
            ids, apply, cancellationToken);
    }

    /// <summary>
    ///     Deletes each aggregate whose id is given, as one write — what a generated <c>await Parcel.Delete(ids)</c> does: every
    ///     row, or none, each as <see cref="Remove{TAggregate}" /> deletes one. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to delete.</typeparam>
    /// <typeparam name="TId">Its id.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="ids">The aggregates' ids; one given twice is deleted once, and none deletes nothing.</param>
    /// <param name="delete">Calls the aggregate's own public <c>Delete()</c> — <c>static x =&gt; x.Delete()</c>.</param>
    /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once all of them have committed.</returns>
    /// <exception cref="RowsRefused{TRow}">Rows were refused, so nothing was deleted: each of them, and why.</exception>
    public static Task RemoveMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId>(
        string operation,
        IAuthorizeData[]? rule,
        IEnumerable<TId> ids,
        Action<TAggregate> delete,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
        where TId : notnull =>
        Pressing(ManyKind.Delete, operation, rule, ids, delete, cancellationToken);

    /// <summary>
    ///     Runs an operation that takes nothing but the row it is pressed on for each aggregate whose id is given, as one write —
    ///     what a generated <c>await Parcel.Archive(ids)</c> and <c>Parcel.Restore(ids)</c> do: every row, or none, each as
    ///     <see cref="RunPressed{TAggregate}" /> runs one. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <typeparam name="TId">Its id.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="ids">The aggregates' ids; one given twice is run once, and none runs nothing.</param>
    /// <param name="apply">Calls the aggregate's own method — <c>static x =&gt; x.Archive()</c>.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once all of them have committed.</returns>
    /// <exception cref="RowsRefused{TRow}">Rows were refused, so nothing was saved: each of them, and why.</exception>
    public static Task RunPressedMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId>(
        string operation,
        IAuthorizeData[]? rule,
        IEnumerable<TId> ids,
        Action<TAggregate> apply,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
        where TId : notnull =>
        Pressing(ManyKind.Press, operation, rule, ids, apply, cancellationToken);

    private static Task<IReadOnlyList<bool>> Pressing<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TId>(
        ManyKind kind, string operation, IAuthorizeData[]? rule, IEnumerable<TId> ids, Action<TAggregate> apply, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
        where TId : notnull
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(apply);
        return ManySteps.Run(new ManyOperation(kind, operation, rule), ids, (TAggregate aggregate) =>
        {
            apply(aggregate);
            return Task.FromResult(true);
        }, cancellationToken);
    }

    // The entry run for the page whose event called it, if one did; `saved` is handed the aggregate it saved.
    private static Task<TResult> Ran<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TResult>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        RowVersion? version,
        Func<TAggregate, Task<TResult>> apply,
        GivenIds? given,
        TAggregate?[] saved,
        CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);

        // Called from a page's event with no version, the one the page showed is checked (ShownWrites).
        if (PageVersions.Page is not { } page)
        {
            return RanOnce(operation, rule, manyAggregates, forUpdate, key, version, apply, given, saved, admits: null, cancellationToken);
        }

        var checkedAt = ShownWrites.Checked<TAggregate>(page, key, version);
        return ShownWrites.Written<TAggregate, TResult>(
            page, key, version is null && checkedAt is not null,
            () => RanOnce(operation, rule, manyAggregates, forUpdate, key, checkedAt, apply, given, saved, admits: null, cancellationToken),
            () => saved[0], cancellationToken);
    }

    // One run of the entry, at `version`; `saved` is handed the aggregate it saved, for the page that called it. A stale
    // version is answered by the step itself on the fresh aggregate when it refuses there (StaleExplanation).
    private static Task<TResult> RanOnce<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TResult>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        RowVersion? version,
        Func<TAggregate, Task<TResult>> apply,
        GivenIds? given,
        TAggregate?[] saved,
        Func<TAggregate, bool>? admits,
        CancellationToken cancellationToken)
        where TAggregate : class, IAggregate =>
        StaleExplanation.Explained(version, () => InTransaction(manyAggregates, async () =>
        {
            if (forUpdate is not null)
            {
                await forUpdate(key, cancellationToken).ConfigureAwait(false);
            }

            await Asked(given, cancellationToken).ConfigureAwait(false);
            var aggregate = await Found(key, version, admits, cancellationToken).ConfigureAwait(false);
            await WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);
            var result = await apply(aggregate).ConfigureAwait(false);
            await GeneratedModelWrites.Save(aggregate, cancellationToken: cancellationToken).ConfigureAwait(false);
            saved[0] = aggregate;

            return result;
        }, cancellationToken), () => StaleExplanation.Step<TAggregate>(
            key, fresh => WriteAuthorization.Demand(typeof(TAggregate), rule, fresh, operation, cancellationToken), apply, cancellationToken));

    /// <summary>
    ///     Builds a new <typeparamref name="TAggregate" /> and saves it as one write — what a generated
    ///     <c>var supply = await Supply.Create(…)</c> does: the roles asked, then the factory called, its policy asked of
    ///     what it built, and the aggregate saved (its rules asked) in one <c>Db.Transaction</c>, and handed back.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the factory builds.</typeparam>
    /// <param name="operation">The factory's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="manyAggregates">Why the factory writes more than one aggregate, or <see langword="null" />.</param>
    /// <param name="build">Calls the factory.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <param name="given">
    ///     The ids of other aggregates the factory is handed, asked before it runs; <see langword="null" /> for none.
    /// </param>
    /// <returns>
    ///     The saved aggregate, once committed: its id and version set and its state remembered, so a step of its own
    ///     and <c>Save()</c> write only what changed, at that version.
    /// </returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="UnprocessableContent">A rule refused what the factory built, or an id it was handed names no row.</exception>
    public static async Task<TAggregate> Build<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        string? manyAggregates,
        Func<Task<TAggregate>> build,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(build);
        cancellationToken = Ambient.Or(cancellationToken);

        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);

        return await InTransaction(manyAggregates, async () =>
        {
            await Asked(given, cancellationToken).ConfigureAwait(false);
            var aggregate = await Built(operation, rule, build, cancellationToken).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);
            await GeneratedModelWrites.Save(aggregate, cancellationToken: cancellationToken).ConfigureAwait(false);
            return aggregate;
        }, cancellationToken).ConfigureAwait(false);
    }

    // What a factory builds, its policy asked of it; the caller has asked its roles.
    internal static async Task<TAggregate> Built<TAggregate>(
        string operation, IAuthorizeData[]? rule, Func<Task<TAggregate>> build, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var aggregate = await build().ConfigureAwait(false);
        await WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken).ConfigureAwait(false);
        return aggregate;
    }

    // The ids the operation is handed, asked in its own flow — so its save, later in that flow, does not ask them again.
    internal static Task Asked(GivenIds? given, CancellationToken cancellationToken)
    {
        if (given is null)
        {
            return Task.CompletedTask;
        }

        GivenIds.Enter(given);
        return given.RefuseMissingAsync(cancellationToken);
    }

    // The operation's one transaction, stating the reason its Configure gave for a second aggregate.
    internal static Task<T> InTransaction<T>(string? manyAggregates, Func<Task<T>> work, CancellationToken cancellationToken) =>
        manyAggregates is null
            ? Db.Transaction(work, cancellationToken: cancellationToken)
            : Db.Transaction(work, manyAggregates, cancellationToken: cancellationToken);

    /// <summary>
    ///     Deletes one aggregate as one write — what a generated <c>await Supply.Delete(id, version)</c> does: the roles of
    ///     its delete's <c>[Authorize]</c> asked first, then, in one <c>Db.Transaction</c>, the aggregate loaded at
    ///     <paramref name="version" />, its policy asked of it, its own public <c>Delete()</c> called, and saved — deleted,
    ///     its deletion rules asked by the delete.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to delete.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="delete">Calls the aggregate's own public <c>Delete()</c> — <c>static x =&gt; x.Delete()</c>.</param>
    /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the delete has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">It was saved since <paramref name="version" />, or its rules refuse the delete.</exception>
    public static Task Remove<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        RowVersion? version,
        Action<TAggregate> delete,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(delete);
        return Removing(operation, rule, key, version, held: null, delete, cancellationToken);
    }

    /// <summary>
    ///     Deletes the aggregate in hand as one write — what a generated <c>await Supply.Delete(supply)</c> does: as
    ///     <see cref="Remove{TAggregate}" /> at the version it was read at. From a page's event the reader is told once when it
    ///     was changed since, and the next press deletes it; anywhere else a save since is refused.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to delete.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the aggregate in hand was read at.</param>
    /// <param name="delete">Calls the aggregate's own public <c>Delete()</c> — <c>static x =&gt; x.Delete()</c>.</param>
    /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the delete has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">It was saved since <paramref name="version" />, or its rules refuse the delete.</exception>
    public static Task RemoveHeld<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        RowVersion version,
        Action<TAggregate> delete,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(delete);
        return Removing(operation, rule, key, version: null, held: version, delete, cancellationToken);
    }

    /// <summary>
    ///     Runs one operation that takes nothing but the row it is pressed on — what a generated <c>await Lorry.Archive(id)</c>
    ///     and <c>Lorry.Restore(id)</c> do: as
    ///     <see cref="Run{TAggregate}(string, IAuthorizeData[], object, RowVersion?, Func{TAggregate, Task}, CancellationToken)" />
    ///     on the aggregate as it now stands. From a page's event it is judged as a delete is, by what the reader has before
    ///     them: a save since that changed nothing shown goes through, one that did is told once, and the next press goes
    ///     through.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="apply">Calls the aggregate's own method — <c>static x =&gt; x.Archive()</c>.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the operation has committed.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">What the page showed of it was changed since, or a rule refused the change.</exception>
    public static Task RunPressed<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        Action<TAggregate> apply,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);
        var page = PageVersions.Page;
        return ShownDeletes.Run<TAggregate>(page, key, given: null, held: null, Pressed, cancellationToken, deletes: false);

        async Task Pressed(RowVersion? at)
        {
            var saved = new TAggregate?[1];
            await RanOnce(
                operation, rule, manyAggregates: null, forUpdate: null, key, at,
                aggregate =>
                {
                    apply(aggregate);
                    return Task.FromResult(true);
                },
                given: null, saved, admits: null, cancellationToken).ConfigureAwait(false);

            // The page never refuses its own next press over what it has just written.
            if (page is not null && saved[0] is IStoredAggregate stored)
            {
                page.Saved(typeof(TAggregate), key, stored.Version);
            }
        }
    }

    // Called from a page's event with no version, what the page shows is what it is judged against (ShownDeletes).
    private static Task Removing<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation, IAuthorizeData[]? rule, object key, RowVersion? version, RowVersion? held, Action<TAggregate> delete,
        CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);
        return ShownDeletes.Run<TAggregate>(
            PageVersions.Page, key, version, held, at => Removed(operation, rule, key, at, delete, cancellationToken), cancellationToken);
    }

    // One delete of the aggregate, at `version`. A parent of dependents asks their rules in this transaction, then deletes
    // its row, which the database cascades.
    private static Task<bool> Removed<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation, IAuthorizeData[]? rule, object key, RowVersion? version, Action<TAggregate> delete,
        CancellationToken cancellationToken)
        where TAggregate : class, IAggregate =>
        StaleExplanation.Explained(version, () => Db.Transaction(async () =>
        {
            var aggregate = await Found<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
            await WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);

            // The aggregate's own Delete() — the app's, when it checks or records something first — marks it, and the save
            // deletes it: `x.Delete(); await x.Save();`.
            delete(aggregate);
            await GeneratedModelWrites.Save(aggregate, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken: cancellationToken), () => StaleExplanation.Deletion<TAggregate>(
            key, fresh => WriteAuthorization.Demand(typeof(TAggregate), rule, fresh, operation, cancellationToken), cancellationToken));

    /// <summary>
    ///     Tries the delete of one aggregate without doing it — what a generated <c>Supply.DryRunDelete(id, version)</c>
    ///     does, and an editor's delete asks before it confirms: its <c>Deleting()</c> and a stale version, with
    ///     nothing deleted.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to try the delete of.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, as the entry asks it, or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="delete">Calls the aggregate's own public <c>Delete()</c> on the copy — <c>static x =&gt; x.Delete()</c>.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <returns>Every failure the delete would be refused for; empty when it would go through.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    public static async Task<IReadOnlyList<FieldFailure>> TryRemove<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        RowVersion? version,
        Action<TAggregate> delete,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(delete);
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);
        var page = PageVersions.Page;
        return await DryRun.OfDelete(async () =>
        {
            var aggregate = await ShownDeletes.Found(page, key, version, () => Found<TAggregate>(key, version, cancellationToken)).ConfigureAwait(false);
            await WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);
            delete(aggregate);
            return aggregate;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads one aggregate as it is stored now, refusing a row deleted meanwhile with the whole-form sentence a form
    ///     shows.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="cancellationToken">Cancels the load; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate as stored.</returns>
    /// <exception cref="NotFound">No row has <paramref name="key" /> any more.</exception>
    public static async Task<TAggregate> Stored<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        TenantInFlight.DemandForWrite(typeof(TAggregate));
        return await GeneratedModelWrites.FindUnnoted<TAggregate>(key, Ambient.Or(cancellationToken)).ConfigureAwait(false)
               ?? throw StaleWrite.Gone();
    }

    // With no tenant resolved every row is missing, so the entry refuses by name first, as the generated writes do. A
    // row the caller read at a version and that is missing now was deleted meanwhile: said to the form as gone.
    internal static Task<TAggregate> Found<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, RowVersion? version, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate =>
        Found<TAggregate>(key, version, admits: null, cancellationToken);

    // The same, `admits` answering whether the aggregate may be at another version than the one read.
    private static async Task<TAggregate> Found<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, RowVersion? version, Func<TAggregate, bool>? admits, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        TenantInFlight.DemandForWrite(typeof(TAggregate));
        if (version is not { } read)
        {
            return await GeneratedModelWrites.FindUnnotedOrMissing<TAggregate>(key, cancellationToken).ConfigureAwait(false);
        }

        return await GeneratedModelWrites.FindOrDefault(key, read, admits, cancellationToken).ConfigureAwait(false)
               ?? throw StaleWrite.Gone();
    }

    /// <summary>
    ///     Tries one operation without doing it — what a generated <c>Supply.DryRunChange(id, version, …)</c> does, and
    ///     a form over the operation asks as it is filled in: the aggregate loaded afresh at <paramref name="version" />,
    ///     the method run on that copy, and the rules a save would ask asked of it, with nothing written, locked or
    ///     announced.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, as the entry asks it, or <see langword="null" /> for nothing.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">
    ///     The version the caller read, or <see langword="null" /> to try it on the aggregate as it now stands: what a form
    ///     over the operation asks, whose save compares the version.
    /// </param>
    /// <param name="apply">Calls the method on the copy.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <returns>
    ///     Every failure the operation would be refused for — a stale version, a <c>Refuse</c>, a rule, an id it is handed
    ///     that names no row — each under the field it names; empty when it would go through.
    /// </returns>
    /// <exception cref="NotFound">No aggregate has <paramref name="key" />.</exception>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    public static async Task<IReadOnlyList<FieldFailure>> Try<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        object key,
        RowVersion? version,
        Func<TAggregate, Task> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);

        return await Tried(given, () => DryRun.Of(async () =>
        {
            // With no version it is tried as stored now; a form's row is gone then, not one that never was.
            var aggregate = version is null
                ? await Stored<TAggregate>(key, cancellationToken).ConfigureAwait(false)
                : await Found<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
            await WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, operation, cancellationToken).ConfigureAwait(false);
            WriteAuthorization.Admit(aggregate);
            await apply(aggregate).ConfigureAwait(false);
            return aggregate;
        }, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    // A dry run that is handed ids asks them first: one that names no row is what the form hears, the step not tried.
    private static async Task<IReadOnlyList<FieldFailure>> Tried(
        GivenIds? given, Func<Task<IReadOnlyList<FieldFailure>>> dryRun, CancellationToken cancellationToken)
    {
        if (given is not null)
        {
            GivenIds.Enter(given);
            if (await given.MissingAsync(cancellationToken).ConfigureAwait(false) is { Count: > 0 } missing)
            {
                return missing;
            }
        }

        return await dryRun().ConfigureAwait(false);
    }

    /// <summary>
    ///     Tries a factory without saving what it builds — what a generated <c>Supply.DryRunRegister(…)</c> does: the
    ///     aggregate built and the rules a save would ask asked of it, with nothing written, locked or announced.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the factory builds.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a principal the rule does not admit gets.</param>
    /// <param name="rule">What its <c>[Authorize]</c> asks, as the entry asks it, or <see langword="null" /> for nothing.</param>
    /// <param name="build">Calls the factory.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <param name="given">The ids of other aggregates the factory is handed; <see langword="null" /> for none.</param>
    /// <returns>Every failure the save would be refused for, each under the field it names; empty when none.</returns>
    /// <exception cref="Forbidden"><paramref name="rule" /> does not admit the principal.</exception>
    public static async Task<IReadOnlyList<FieldFailure>> TryBuild<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        IAuthorizeData[]? rule,
        Func<Task<TAggregate>> build,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(build);
        cancellationToken = Ambient.Or(cancellationToken);
        WriteAuthorization.DemandNow(typeof(TAggregate), rule, operation);
        return await Tried(
            given, () => DryRun.Of(() => Built(operation, rule, build, cancellationToken), cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     What an aggregate's editor throws for an address whose id no row has, or one it cannot read: the page answers
    ///     404 with the app's not-found page. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the editor is over.</typeparam>
    /// <param name="key">The id as the address gave it.</param>
    /// <returns>The <see cref="NotFound" /> <c>Find(id)</c> throws for it: "No such driver: 7."</returns>
    public static NotFound Missing<TAggregate>(object key) => GeneratedModelWrites.Missing<TAggregate>(key);

    /// <summary>The refusal a generated form throws for the fields it could not read. Written by generated code only.</summary>
    /// <param name="failures">Every field it could not read, each under its own name.</param>
    /// <returns>An <see cref="UnprocessableContent" /> naming them.</returns>
    public static UnprocessableContent Refused(IReadOnlyList<FieldFailure> failures) => new FieldsRefused(failures);

    /// <summary>
    ///     Makes one argument of an operation from a form's field, keeping what its rules refuse instead of throwing it,
    ///     so a form hears every field it got wrong at once — what an entry's request is read with.
    /// </summary>
    /// <typeparam name="T">The argument: a value object made through its rules, or a value as given.</typeparam>
    /// <param name="make">Makes it: <c>() =&gt; DriverName.Create(input.Name, "Name")</c>.</param>
    /// <param name="failures">Where a refusal's failures go.</param>
    /// <returns>What <paramref name="make" /> made, or the default when its rules refused it.</returns>
    public static T? Given<T>(Func<T> make, ICollection<FieldFailure> failures)
    {
        ArgumentNullException.ThrowIfNull(make);
        ArgumentNullException.ThrowIfNull(failures);
        try
        {
            return make();
        }
        catch (UnprocessableContent refused)
        {
            foreach (var failure in refused.Failures)
            {
                failures.Add(failure);
            }
            return default;
        }
    }

    /// <summary>
    ///     A list of an entry's request that holds one at least, refused as a required field left empty is when it holds none.
    /// </summary>
    /// <typeparam name="TList">The list.</typeparam>
    /// <param name="list">The list the request holds.</param>
    /// <param name="field">Its field.</param>
    /// <param name="failures">Where the refusal goes.</param>
    /// <returns><paramref name="list" />.</returns>
    public static TList? Filled<TList>(TList? list, string field, ICollection<FieldFailure> failures)
        where TList : class, System.Collections.ICollection
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(failures);
        if (list is not { Count: > 0 })
        {
            failures.Add(new FieldFailure(Rules.Required, [field]));
        }

        return list;
    }

    /// <summary>
    ///     Whether the principal of the work in flight meets the roles and the sign-in of <paramref name="rule" />, the
    ///     half answered without the aggregate — what a form over an entry's request draws its controls enabled by, the entry
    ///     asking the policy, if any, when it is submitted.
    /// </summary>
    /// <param name="rule">What the write's <c>[Authorize]</c> asks; <see langword="null" /> or empty admits anyone.</param>
    /// <returns>True when the principal may.</returns>
    public static bool Admits(IAuthorizeData[]? rule) => AccessRule.AdmitsNow(Current.Principal, rule);

    /// <summary>
    ///     Tells Rask what each write of <typeparamref name="TAggregate" /> asks, under its name — every step and factory,
    ///     <c>Create</c>, <c>Update</c>, <c>Delete</c>, and <c>Save</c> for a save over a stored one — so the writes that
    ///     are no entry ask them as the entries do, and <c>Authorize(…)</c> and <c>Current.IsAuthorized(…)</c> answer by
    ///     them. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="rules">Each write's rule, an empty one for a write open to anyone.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void Authorized<TAggregate>(IReadOnlyDictionary<string, IAuthorizeData[]> rules)
        where TAggregate : class, IAggregate =>
        OperationRules.Declare(typeof(TAggregate), rules);
}
