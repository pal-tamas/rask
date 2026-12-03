using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Rask.Cqrs;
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
///         In order, inside one <c>Db.Transaction</c>: the roles its <c>b.Operation(x =&gt; x.M, roles: …)</c> names
///         are asked of the signed-in principal, before anything is read; the aggregate is loaded at the version the
///         caller read (<c>Find(id, version)</c>); the method runs on it; and it is saved, which asks its
///         <c>Validate()</c> first. A refusal anywhere — a stale version, a rule, a <c>Refuse</c> — rolls back the
///         whole operation and reaches the caller as the <see cref="RaskValidationException" /> a form shows.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedOperations
{
    /// <summary>Runs one operation of <typeparamref name="TAggregate" /> as one write.</summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="operation">The method's name, for the refusal a missing role gets.</param>
    /// <param name="roles">
    ///     The roles its <c>Configure</c> names, comma-separated as <c>[Authorize(Roles = …)]</c> takes them — any one
    ///     admits — or <see langword="null" /> for none asked.
    /// </param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="apply">Calls the method on the loaded aggregate.</param>
    /// <param name="cancellationToken">Cancels the operation; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the operation has committed.</returns>
    /// <exception cref="ForbiddenException">The principal holds none of <paramref name="roles" />.</exception>
    /// <exception cref="KeyNotFoundException">No aggregate has <paramref name="key" />, or it is soft-deleted.</exception>
    /// <exception cref="RaskValidationException">
    ///     It was saved by someone else since <paramref name="version" />, or a rule refused the change.
    /// </exception>
    public static Task Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        string? roles,
        object key,
        int? version,
        Func<TAggregate, Task> apply,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate =>
        Run(operation, roles, manyAggregates: null, forUpdate: null, key, version, apply, given: null, cancellationToken);

    /// <summary>
    ///     Runs one operation of <typeparamref name="TAggregate" /> as one write, as
    ///     <see cref="Run{TAggregate}(string, string?, object, int?, Func{TAggregate, Task}, CancellationToken)" /> does —
    ///     with the reason its <c>Configure</c> gives for writing more than one aggregate
    ///     (<c>b.Operation(x =&gt; x.M, manyAggregates: "…")</c>), and the rows it locks before the load
    ///     (<c>forUpdate: true</c>, <c>forUpdate: x =&gt; x.Parts</c>).
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="operation">The method's name, for the refusal a missing role gets.</param>
    /// <param name="roles">The roles that admit, comma-separated, or <see langword="null" /> for none asked.</param>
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
    /// <exception cref="ForbiddenException">The principal holds none of <paramref name="roles" />.</exception>
    /// <exception cref="KeyNotFoundException">No aggregate has <paramref name="key" />, or it is soft-deleted.</exception>
    /// <exception cref="RaskValidationException">
    ///     It was saved by someone else since <paramref name="version" />, a rule refused the change, or an id it was
    ///     handed names no row.
    /// </exception>
    public static Task Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        string? roles,
        string? manyAggregates,
        Func<object, CancellationToken, Task>? forUpdate,
        object key,
        int? version,
        Func<TAggregate, Task> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);

        // A shared aggregate's step that changes only its tenant's own values may wait for its save to say so.
        if (!Admits(roles) && !TenantOnlyWrites.Wait(typeof(TAggregate), operation, roles!, context: null))
        {
            throw WriteRoles.Forbidden(typeof(TAggregate), operation, roles);
        }

        // A stale version is answered by the step itself on the fresh aggregate when it refuses there (StaleExplanation).
        return StaleExplanation.Explained(version, () => InTransaction(manyAggregates, async () =>
        {
            if (forUpdate is not null)
            {
                await forUpdate(key, cancellationToken).ConfigureAwait(false);
            }

            await Asked(given, cancellationToken).ConfigureAwait(false);
            var aggregate = await Found<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
            WriteRoles.Admit(aggregate);
            await apply(aggregate).ConfigureAwait(false);
            await GeneratedModelWrites.Save(aggregate, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken), () => StaleExplanation.Step(key, apply, cancellationToken));
    }

    /// <summary>
    ///     Builds a new <typeparamref name="TAggregate" /> and saves it as one write — what a generated
    ///     <c>var supply = await Supply.Create(…)</c> does: the roles asked, then the factory called and the aggregate
    ///     saved (its rules asked) in one <c>Db.Transaction</c>, and handed back as Rails' <c>create</c> hands it back.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the factory builds.</typeparam>
    /// <param name="operation">The factory's name, for the refusal a missing role gets.</param>
    /// <param name="roles">The roles its <c>Configure</c> names, comma-separated, or <see langword="null" /> for none.</param>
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
    /// <exception cref="ForbiddenException">The principal holds none of <paramref name="roles" />.</exception>
    /// <exception cref="RaskValidationException">A rule refused what the factory built, or an id it was handed names no row.</exception>
    public static async Task<TAggregate> Build<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        string? roles,
        string? manyAggregates,
        Func<Task<TAggregate>> build,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(build);
        cancellationToken = Ambient.Or(cancellationToken);

        Demand<TAggregate>(operation, roles);

        return await InTransaction(manyAggregates, async () =>
        {
            await Asked(given, cancellationToken).ConfigureAwait(false);
            var aggregate = await build().ConfigureAwait(false);
            WriteRoles.Admit(aggregate);
            await GeneratedModelWrites.Save(aggregate, cancellationToken: cancellationToken).ConfigureAwait(false);
            return aggregate;
        }, cancellationToken).ConfigureAwait(false);
    }

    // The ids the operation is handed, asked in its own flow — so its save, later in that flow, does not ask them again.
    private static Task Asked(GivenIds? given, CancellationToken cancellationToken)
    {
        if (given is null)
        {
            return Task.CompletedTask;
        }

        GivenIds.Enter(given);
        return given.RefuseMissingAsync(cancellationToken);
    }

    // The operation's one transaction, stating the reason its Configure gave for a second aggregate.
    private static Task<T> InTransaction<T>(string? manyAggregates, Func<Task<T>> work, CancellationToken cancellationToken) =>
        manyAggregates is null
            ? Db.Transaction(work, cancellationToken: cancellationToken)
            : Db.Transaction(work, manyAggregates, cancellationToken: cancellationToken);

    /// <summary>
    ///     Deletes one aggregate as one write — what a generated <c>await Supply.Delete(id, version)</c> does: the roles of
    ///     <c>b.Operation(nameof(Delete), roles: …)</c> asked first, then, in one <c>Db.Transaction</c>, the aggregate
    ///     loaded at <paramref name="version" /> and deleted, its <c>DeletionRules()</c> asked by the delete.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to delete.</typeparam>
    /// <param name="operation">The entry's name, for the refusal a missing role gets.</param>
    /// <param name="roles">The roles that admit, comma-separated, or <see langword="null" /> for none asked.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="cancellationToken">Cancels the delete; unset, the work this call belongs to does.</param>
    /// <returns>A task that completes once the delete has committed.</returns>
    /// <exception cref="ForbiddenException">The principal holds none of <paramref name="roles" />.</exception>
    /// <exception cref="KeyNotFoundException">No aggregate has <paramref name="key" />, or it is soft-deleted.</exception>
    /// <exception cref="RaskValidationException">It was saved since <paramref name="version" />, or its rules refuse the delete.</exception>
    public static Task Remove<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        string? roles,
        object key,
        int? version,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken = Ambient.Or(cancellationToken);

        Demand<TAggregate>(operation, roles);

        return DependentDeletion.Has(typeof(TAggregate)) && AmbientTransaction.Current is null
            ? RemoveWithDependents<TAggregate>(key, version, cancellationToken)
            : RemoveAlone<TAggregate>(key, version, cancellationToken);
    }

    // The dependents go first, a batch to a transaction of their own — not inside the one the aggregate is deleted in,
    // which would hold every batch until the last.
    private static async Task RemoveWithDependents<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, int? version, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        await DependentDeletion.Clear<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
        await RemoveAlone<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
    }

    private static Task<bool> RemoveAlone<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, int? version, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate =>
        StaleExplanation.Explained(version, () => Db.Transaction(async () =>
        {
            var aggregate = await Found<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
            WriteRoles.Admit(aggregate);
            await GeneratedModelWrites.Delete(aggregate, cancellationToken: cancellationToken).ConfigureAwait(false);
            return true;
        }, cancellationToken: cancellationToken), () => StaleExplanation.Deletion<TAggregate>(key, cancellationToken));

    /// <summary>
    ///     Tries the delete of one aggregate without doing it — what a generated <c>Supply.DryRunDelete(id, version)</c>
    ///     does, and an editor's delete asks before it confirms: its <c>DeletionRules()</c> and a stale version, with
    ///     nothing deleted.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to try the delete of.</typeparam>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <returns>Every failure the delete would be refused for; empty when it would go through.</returns>
    public static Task<IReadOnlyList<FieldFailure>> TryRemove<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key,
        int? version,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        cancellationToken = Ambient.Or(cancellationToken);
        return DependentDeletion.Has(typeof(TAggregate))
            ? TryRemoveWithDependents<TAggregate>(key, version, cancellationToken)
            : DryRun.OfDelete(() => Found<TAggregate>(key, version, cancellationToken), cancellationToken);
    }

    // The aggregate's own rules first, then each of its dependents' — the first refusal is the answer, as the delete's.
    private static async Task<IReadOnlyList<FieldFailure>> TryRemoveWithDependents<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, int? version, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        var refused = await DryRun.OfDelete(() => Found<TAggregate>(key, version, cancellationToken), cancellationToken).ConfigureAwait(false);
        return refused.Count > 0 ? refused : await DependentDeletion.Refusals(typeof(TAggregate), key, demandRoles: false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Tries the delete of one aggregate as it is stored now — what the editor dialog's Delete asks before it confirms:
    ///     its <c>DeletionRules()</c>, and a row somebody deleted since the dialog opened, with
    ///     nothing deleted.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate to try the delete of.</typeparam>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <returns>Every failure the delete would be refused for — a row gone among them; empty when it would go through.</returns>
    public static Task<IReadOnlyList<FieldFailure>> TryRemoveAsStored<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        return StaleExplanation.Deletion<TAggregate>(key, Ambient.Or(cancellationToken));
    }

    /// <summary>
    ///     Loads one aggregate as it is stored now, refusing a row deleted meanwhile with the whole-form sentence a form
    ///     shows — what the editor dialog's Delete reads the version to delete at with.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="cancellationToken">Cancels the load; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate as stored.</returns>
    /// <exception cref="RaskValidationException">No row has <paramref name="key" /> any more.</exception>
    public static async Task<TAggregate> Stored<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        Tenant.DemandForWrite(typeof(TAggregate));
        return await GeneratedModelWrites.Find<TAggregate>(key, Ambient.Or(cancellationToken)).ConfigureAwait(false)
               ?? throw StaleWrite.Gone();
    }

    // With no tenant resolved every row is missing, so the entry refuses by name first, as the generated writes do. A
    // row the caller read at a version and that is missing now was deleted meanwhile: said to the form as gone.
    internal static async Task<TAggregate> Found<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, int? version, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        Tenant.DemandForWrite(typeof(TAggregate));
        if (version is not { } read)
        {
            return await GeneratedModelWrites.Find<TAggregate>(key, cancellationToken).ConfigureAwait(false)
                   ?? throw GeneratedModelWrites.Missing<TAggregate>(key);
        }

        return await GeneratedModelWrites.Find<TAggregate>(key, read, cancellationToken).ConfigureAwait(false)
               ?? throw StaleWrite.Gone();
    }

    /// <summary>
    ///     Tries one operation without doing it — what a generated <c>Supply.DryRunChange(id, version, …)</c> does, and
    ///     a form over the operation asks as it is filled in: the aggregate loaded afresh at <paramref name="version" />,
    ///     the method run on that copy, and the rules a save would ask asked of it, with nothing written, locked or
    ///     announced.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the operation belongs to.</typeparam>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or <see langword="null" /> for an aggregate with none.</param>
    /// <param name="apply">Calls the method on the copy.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <param name="given">The ids of other aggregates the operation is handed; <see langword="null" /> for none.</param>
    /// <returns>
    ///     Every failure the operation would be refused for — a stale version, a <c>Refuse</c>, a rule, an id it is handed
    ///     that names no row — each under the field it names; empty when it would go through.
    /// </returns>
    /// <exception cref="KeyNotFoundException">No aggregate has <paramref name="key" />, or it is soft-deleted.</exception>
    public static Task<IReadOnlyList<FieldFailure>> Try<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key,
        int? version,
        Func<TAggregate, Task> apply,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        cancellationToken = Ambient.Or(cancellationToken);

        return Tried(given, () => DryRun.Of(async () =>
        {
            var aggregate = await Found<TAggregate>(key, version, cancellationToken).ConfigureAwait(false);
            await apply(aggregate).ConfigureAwait(false);
            return aggregate;
        }, cancellationToken), cancellationToken);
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
    /// <param name="build">Calls the factory.</param>
    /// <param name="cancellationToken">Cancels the try; unset, the work this call belongs to does.</param>
    /// <param name="given">The ids of other aggregates the factory is handed; <see langword="null" /> for none.</param>
    /// <returns>Every failure the save would be refused for, each under the field it names; empty when none.</returns>
    public static Task<IReadOnlyList<FieldFailure>> TryBuild<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        Func<Task<TAggregate>> build,
        GivenIds? given,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(build);
        cancellationToken = Ambient.Or(cancellationToken);
        return Tried(given, () => DryRun.Of(build, cancellationToken), cancellationToken);
    }

    /// <summary>
    ///     Makes one argument of an operation from a form's field, keeping what its rules refuse instead of throwing it,
    ///     so a form hears every field it got wrong at once — what a generated <c>Form.For</c> reads its fields with.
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
        catch (RaskValidationException refused)
        {
            foreach (var failure in refused.Failures)
            {
                failures.Add(failure);
            }
            return default;
        }
    }

    /// <summary>
    ///     Marks <paramref name="aggregate" /> deleted: its next <c>Save()</c> deletes it — what <c>x.Delete()</c> does, after
    ///     the aggregate's own <c>Delete()</c> has run its rules. Written by generated code only.
    /// </summary>
    /// <param name="aggregate">The aggregate.</param>
    /// <exception cref="InvalidOperationException">It is no aggregate a save can delete.</exception>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void MarkDeleted(object aggregate)
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        if (aggregate is not IStoredAggregate stored)
        {
            throw new InvalidOperationException($"{aggregate.GetType().Name} is no aggregate, so nothing deletes it on Save().");
        }

        stored.MarkDeleted();
    }

    /// <summary>
    ///     Whether the principal of the work in flight holds one of <paramref name="roles" /> — what a generated
    ///     <c>Supply.MaySetOpening</c> answers.
    /// </summary>
    /// <param name="roles">The roles, comma-separated; <see langword="null" /> or empty admits anyone.</param>
    /// <returns>True when it may run the operation.</returns>
    public static bool Admits(string? roles) =>
        RolesOf(roles) is not { Length: > 0 } named || named.Any(static role => Current.IsInRole(role));

    /// <summary>
    ///     Tells Rask the roles <typeparamref name="TAggregate" />'s writes ask, so the writes that are no entry ask them as
    ///     the entries do: a save that inserts one (<c>X.New(…)</c> then <c>Save()</c>, <c>X.Create(x)</c>) asks
    ///     <paramref name="create" />, <c>X.Update(id, x =&gt; …)</c> asks <paramref name="update" />, a delete
    ///     <paramref name="delete" />, and a save over a stored one <paramref name="writes" />. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="create">The roles of <c>Create</c> — or of every write — or <see langword="null" /> for none.</param>
    /// <param name="update">The roles of <c>Update</c> — or of every write — or <see langword="null" /> for none.</param>
    /// <param name="delete">The roles of <c>Delete</c> — or of every write — or <see langword="null" /> for none.</param>
    /// <param name="writes">The roles of every write (<c>b.Writes(roles: …)</c>), or <see langword="null" /> for none.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void WrittenBy<TAggregate>(string? create, string? update, string? delete, string? writes)
        where TAggregate : class, IAggregate =>
        WriteRoles.Declare(typeof(TAggregate), new WriteRoles.Named(create, update, delete, writes));

    /// <summary>
    ///     Tells Rask the roles <paramref name="operation" /> of <typeparamref name="TAggregate" /> names itself: what a save that
    ///     changes nothing but a tenant's own values (<see cref="BelongsToTenant{TAggregate}" />) asks. Written by generated code only.
    /// </summary>
    /// <typeparam name="TAggregate">The shared aggregate.</typeparam>
    /// <param name="operation">The write: a step's name, <c>Update</c>.</param>
    /// <param name="roles">The roles it names, comma-separated.</param>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static void OwnRoles<TAggregate>(string operation, string roles)
        where TAggregate : class, IAggregate =>
        TenantOnlyWrites.DeclareOwn(typeof(TAggregate), operation, roles);

    private static void Demand<TAggregate>(string operation, string? roles)
    {
        if (!Admits(roles))
        {
            throw WriteRoles.Forbidden(typeof(TAggregate), operation, roles);
        }
    }

    private static string[]? RolesOf(string? roles) =>
        roles?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
