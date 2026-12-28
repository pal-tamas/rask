using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The persistence half of the writes generated on every aggregate — <c>Product.Find(id)</c>,
///     <c>product.Save()</c>, <c>Product.Update(id, …)</c> and <c>Product.Delete(id)</c>.
/// </summary>
/// <remarks>
///     <para>
///         Called by generated code, which lives in the application's assembly and so cannot reach an
///         <c>internal</c> member. Not an API to write against: call the members on the aggregate.
///     </para>
///     <para>
///         Each write makes one change through the change tracker, so the auditing and
///         domain-event interceptors all see it. <b>Who saves depends on who owns the context.</b> Without one
///         the write opens its own, saves, and disposes it — the whole write is one transaction. Handed one,
///         the write only STAGES its change and returns: the caller saves, which is what makes several writes
///         on one context a single transaction with no explicit transaction to start.
///     </para>
///     <para>
///         An unset token is the work in progress's (<c>Current.Cancellation</c>), as it is for a read, so
///         <c>await product.Save()</c> is cancelled with the request, job or dispatch it runs in.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static partial class GeneratedModelWrites
{
    /// <summary>Inserts <paramref name="entity" />.</summary>
    /// <param name="entity">The entity to insert.</param>
    /// <param name="db">
    ///     The context to insert through, or <c>null</c> to open one. A given context is only STAGED — the
    ///     caller saves it, and it is not disposed.
    /// </param>
    /// <param name="cancellationToken">Cancels the save; unset, the work this call belongs to does.</param>
    /// <returns>
    ///     The inserted entity. Its store-generated key is filled in only once the row is saved, so with
    ///     <paramref name="db" /> given an integer key is still 0 until the caller saves; a Guid key was
    ///     assigned before the insert and is already there.
    /// </returns>
    public static Task<TEntity> Create<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        TEntity entity,
        DbContext? db = null,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(entity);
        // An insert the app's own code makes asks what every write of it asks, not Create's own rule: that one guards the
        // generated entry a user calls.
        WriteAuthorization.DemandNow(typeof(TEntity), entity, WriteAuthorization.Save);

        return InContextAsync(db, async context =>
        {
            await WriteAuthorization.Demand(typeof(TEntity), entity, WriteAuthorization.Save, cancellationToken).ConfigureAwait(false);
            context.Add(entity);
            return entity;
        }, cancellationToken);
    }

    /// <summary>
    ///     Saves <paramref name="entity" /> as it now stands — what <c>order.Save()</c> does: inserted when it
    ///     has no row yet, otherwise written over its row, children synced by key.
    /// </summary>
    /// <param name="entity">The aggregate, from <c>Find</c> or freshly built.</param>
    /// <param name="db">
    ///     The context to save through, or <c>null</c> to open one. A given context is only STAGED — the
    ///     caller saves it, and it is not disposed.
    /// </param>
    /// <param name="cancellationToken">Cancels the load and the save; unset, the work this call belongs to does.</param>
    /// <returns>The saved aggregate, its version and times refreshed.</returns>
    /// <exception cref="NotFound">Its row has been deleted since it was read.</exception>
    /// <exception cref="UnprocessableContent">Its row was saved by someone else since it was read.</exception>
    public static async Task<TEntity> Save<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        TEntity entity,
        DbContext? db = null,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(entity);

        // `x.Delete(); await x.Save();`: the aggregate's own Delete() marked it, and the save deletes it.
        if (entity is IStoredAggregate { DeleteMarked: true })
        {
            await Delete(entity, db, cancellationToken).ConfigureAwait(false);
            return entity;
        }

        if (db is not null)
        {
            AmbientTransaction.Admit(db);
            await AggregateSave.StageAsync(db, entity, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await AggregateSave.SaveAsync(entity, cancellationToken).ConfigureAwait(false);
        }

        return entity;
    }

    /// <summary>
    ///     Loads the row with <paramref name="key" />, applies <paramref name="apply" /> to it and saves —
    ///     so only the columns whose values actually changed are written.
    /// </summary>
    /// <param name="key">The primary key of the row to update.</param>
    /// <param name="version">
    ///     The <see cref="Columns.Version" /> the caller's copy was read at, or <c>null</c> to skip the
    ///     optimistic-concurrency check.
    /// </param>
    /// <param name="apply">Sets the caller's values on the loaded entity.</param>
    /// <param name="db">
    ///     The context to load and change through, or <c>null</c> to open one. A given context is only STAGED
    ///     — the caller saves it, and it is not disposed; a row it already tracks is the one updated.
    /// </param>
    /// <param name="cancellationToken">Cancels the load and the save; unset, the work this call belongs to does.</param>
    /// <returns>The updated entity.</returns>
    /// <exception cref="NotFound">No row has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">The row's version is no longer <paramref name="version" />.</exception>
    public static Task<TEntity> Update<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion? version,
        Action<TEntity> apply,
        DbContext? db = null,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(apply);

        return Update<TEntity>(key, version, entity =>
        {
            apply(entity);
            return Task.CompletedTask;
        }, db, cancellationToken);
    }

    /// <summary>
    ///     Loads the row with <paramref name="key" />, awaits <paramref name="apply" /> on it and saves — the form of
    ///     <see cref="Update{TEntity}(object, RowVersion?, Action{TEntity}, DbContext?, CancellationToken)" /> for a change that
    ///     reads first: <c>Supply.Update(id, async s =&gt; await s.Distribute(…), version: m.Version)</c>.
    /// </summary>
    /// <param name="key">The primary key of the row to update.</param>
    /// <param name="version">
    ///     The <see cref="Columns.Version" /> the caller's copy was read at, or <c>null</c> to skip the
    ///     optimistic-concurrency check.
    /// </param>
    /// <param name="apply">Changes the loaded entity; it may await reads of its own.</param>
    /// <param name="db">
    ///     The context to load and change through, or <c>null</c> to open one. A given context is only STAGED
    ///     — the caller saves it, and it is not disposed; a row it already tracks is the one updated.
    /// </param>
    /// <param name="cancellationToken">Cancels the load and the save; unset, the work this call belongs to does.</param>
    /// <returns>The updated entity.</returns>
    /// <exception cref="NotFound">No row has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">The row's version is no longer <paramref name="version" />.</exception>
    public static Task<TEntity> Update<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion? version,
        Func<TEntity, Task> apply,
        DbContext? db = null,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate =>
        Updated(key, version, apply, db, db is null ? Rask.Wire.PageVersions.Page : null, cancellationToken);

    // Update(…) for a page's event — checked against what the page showed when no version is given — or, with no page
    // (a job, a request, the bulk writes), from its own load to its own save.
    internal static Task<TEntity> Updated<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion? version,
        Func<TEntity, Task> apply,
        DbContext? db,
        Rask.Wire.IPageVersions? page,
        CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(apply);
        WriteAuthorization.DemandNow(typeof(TEntity), aggregate: null, WriteAuthorization.Update);
        if (page is not null)
        {
            var checkedAt = ShownWrites.Checked<TEntity>(page, key, version);
            TEntity? saved = null;
            return ShownWrites.Written<TEntity, TEntity>(
                page, key, version is null && checkedAt is not null, deletes: false,
                async () => saved = await UpdatedOnce(key, checkedAt, apply, db, cancellationToken).ConfigureAwait(false),
                () => saved, cancellationToken);
        }

        return UpdatedOnce(key, version, apply, db, cancellationToken);
    }

    private static Task<TEntity> UpdatedOnce<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key, RowVersion? version, Func<TEntity, Task> apply, DbContext? db, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        // Saved here, a stale version is answered by the change itself on the fresh row when it refuses there; staged on
        // the caller's context, the caller's save throws EF's exception, which is theirs.
        return StaleExplanation.Explained(db is null ? version : null, () => InContextAsync(db, async context =>
        {
            var entity = await LoadAsync<TEntity>(context, key, cancellationToken).ConfigureAwait(false);

            ExpectVersion(context, entity, version);
            await WriteAuthorization.Demand(typeof(TEntity), entity, WriteAuthorization.Update, cancellationToken).ConfigureAwait(false);
            await apply(entity).ConfigureAwait(false);

            // At once, not at the save: a caller's context may load or change more before it saves. A refill
            // written `Lines = [.. rows]` left a read-only collection, which the match writes into.
            WritableChildren.Ensure(context);
            ReplacedChildren.Match(context);

            return entity;
        }, cancellationToken), () => StaleExplanation.Step(key, apply, cancellationToken));
    }

    /// <summary>
    ///     Loads the row with <paramref name="key" />, calls the aggregate's own public <c>Delete()</c> on it and deletes it
    ///     through the change tracker: the row and its children.
    /// </summary>
    /// <param name="key">The primary key of the row to delete.</param>
    /// <param name="version">
    ///     The <see cref="Columns.Version" /> the caller last saw, or <c>null</c> to delete whatever the
    ///     current version is.
    /// </param>
    /// <param name="delete">Calls the aggregate's own public <c>Delete()</c> — <c>static x =&gt; x.Delete()</c>.</param>
    /// <param name="db">
    ///     The context to load and delete through, or <c>null</c> to open one. A given context is only STAGED
    ///     — the caller saves it, and it is not disposed.
    /// </param>
    /// <param name="cancellationToken">Cancels the load and the save; unset, the work this call belongs to does.</param>
    /// <exception cref="NotFound">No row has <paramref name="key" />.</exception>
    /// <exception cref="UnprocessableContent">The row's version is no longer <paramref name="version" />.</exception>
    /// <exception cref="InvalidOperationException">The aggregate declares no public <c>Delete()</c>.</exception>
    public static async Task Delete<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion? version,
        Action<TEntity> delete,
        DbContext? db = null,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(delete);

        RefuseUndeletable<TEntity>();
        WriteAuthorization.DemandNow(typeof(TEntity), aggregate: null, WriteAuthorization.Delete);

        // From a page's event with no version, the one the page showed is checked (ShownWrites).
        if ((db is null ? Rask.Wire.PageVersions.Page : null) is { } page)
        {
            var checkedAt = ShownWrites.Checked<TEntity>(page, key, version);
            await ShownWrites.Written<TEntity, TEntity>(
                page, key, version is null && checkedAt is not null, deletes: true,
                () => DeletedOnce(key, checkedAt, delete, db, cancellationToken),
                static () => null, cancellationToken).ConfigureAwait(false);
            return;
        }

        await DeletedOnce(key, version, delete, db, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Deletes the aggregate the caller holds — what <c>product.Delete(); await product.Save();</c> does — from what <c>Find</c> read,
    ///     with no read first: the row and its children.
    /// </summary>
    /// <param name="entity">The aggregate, from <c>Find</c> or saved.</param>
    /// <param name="db">
    ///     The context to delete through, or <c>null</c> to open one. A given context is only STAGED — the caller saves
    ///     it, and it is not disposed.
    /// </param>
    /// <param name="cancellationToken">Cancels the save; unset, the work this call belongs to does.</param>
    /// <exception cref="InvalidOperationException">It was never saved, or declares no public <c>Delete()</c>.</exception>
    /// <exception cref="NotFound">Its row has been deleted since it was read, and it has no Version to say so.</exception>
    /// <exception cref="UnprocessableContent">Its row was changed or deleted by someone else since it was read.</exception>
    public static async Task Delete<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        TEntity entity,
        DbContext? db = null,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(entity);
        RefuseUndeletable<TEntity>();
        WriteAuthorization.DemandNow(typeof(TEntity), entity, WriteAuthorization.Delete);
        await WriteAuthorization.Demand(typeof(TEntity), entity, WriteAuthorization.Delete, cancellationToken).ConfigureAwait(false);

        if (db is not null)
        {
            AmbientTransaction.Admit(db);
            await AggregateSave.StageDeleteAsync(db, entity, cancellationToken).ConfigureAwait(false);
            return;
        }

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        await AggregateSave.StageDeleteAsync(context, entity, cancellationToken).ConfigureAwait(false);
        await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);
    }

    private static Task<TEntity> DeletedOnce<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key, RowVersion? version, Action<TEntity> delete, DbContext? db, CancellationToken cancellationToken)
        where TEntity : class, IAggregate =>
        StaleExplanation.Explained(db is null ? version : null, () => InContextAsync(db, async context =>
        {
            var entity = await LoadAsync<TEntity>(context, key, cancellationToken).ConfigureAwait(false);

            ExpectVersion(context, entity, version);
            await WriteAuthorization.Demand(typeof(TEntity), entity, WriteAuthorization.Delete, cancellationToken).ConfigureAwait(false);

            // Its own Delete() first — the app's, when it checks or records something — and the row goes once it has
            // called base.Delete(); a Delete() that returned without it leaves the row, its other changes saved.
            delete(entity);
            if (entity is IStoredAggregate { DeleteMarked: true })
            {
                TrackedReferenceRefusal.Remove(context, entity);
            }

            return entity;
        }, cancellationToken), () => StaleExplanation.Deletion<TEntity>(key, cancellationToken));

    /// <summary>
    ///     Loads the aggregate with <paramref name="key" /> whole — what <c>Product.Find(id)</c> returns, to change
    ///     through its own methods and <c>Save()</c>.
    /// </summary>
    /// <param name="key">The primary key of the row to load.</param>
    /// <param name="cancellationToken">Cancels the load; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate and its children.</returns>
    /// <exception cref="NotFound">No row has that key, or another tenant's.</exception>
    /// <remarks>
    ///     Always through a context of its own, and handed back DETACHED with what it read remembered beside it: that
    ///     snapshot is what <c>Save()</c> diffs against, so the row is read once however it is saved. A read that only
    ///     shows a row belongs on the read face (<c>Product.Where(…)</c>).
    /// </remarks>
    public static async Task<TEntity> Find<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate =>
        await FindOrDefault<TEntity>(key, cancellationToken).ConfigureAwait(false) ?? throw Missing<TEntity>(key);

    /// <summary>
    ///     Loads the aggregate with <paramref name="key" /> whole, as <see cref="Find{TEntity}(object, CancellationToken)" />
    ///     does — and refuses it when it is no longer at <paramref name="version" />, the one a form was filled from.
    /// </summary>
    /// <param name="key">The primary key of the row to load.</param>
    /// <param name="version">The <see cref="Columns.Version" /> the caller's copy was read at.</param>
    /// <param name="cancellationToken">Cancels the load; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate and its children.</returns>
    /// <exception cref="NotFound">No row has that key, or another tenant's.</exception>
    /// <exception cref="Stale">Somebody saved it since <paramref name="version" />.</exception>
    /// <exception cref="InvalidOperationException">The aggregate's configuration ignored its <c>Version</c>.</exception>
    public static async Task<TEntity> Find<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion version,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate =>
        await FindOrDefault<TEntity>(key, version, admits: null, cancellationToken).ConfigureAwait(false) ?? throw Missing<TEntity>(key);

    /// <summary>
    ///     Loads the aggregate with <paramref name="key" /> whole, as <see cref="Find{TEntity}(object, CancellationToken)" />
    ///     does — or <c>null</c> when no row has that key: what <c>Product.FindOrDefault(id)</c> returns.
    /// </summary>
    /// <param name="key">The primary key of the row to load.</param>
    /// <param name="cancellationToken">Cancels the load; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate and its children, or <c>null</c> when no row has that key.</returns>
    /// <remarks>
    ///     Loaded for a page — in its hook, its handler or a query of it — the version it was read at is noted for the page,
    ///     so an entry its event calls with no version is checked against it (<see cref="ShownWrites" />).
    /// </remarks>
    public static Task<TEntity?> FindOrDefault<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        // Read here, while the flow is still the caller's: the hook's context is gone after the first await.
        var page = Rask.Wire.PageVersions.Page;
        return page is null ? FindUnnoted<TEntity>(key, cancellationToken) : FoundFor<TEntity>(page, key, cancellationToken);
    }

    // The load a page's code made by hand, noted for that page at the version it read.
    private static async Task<TEntity?> FoundFor<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        Rask.Wire.IPageVersions page, object key, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        var found = await FindUnnoted<TEntity>(key, cancellationToken).ConfigureAwait(false);
        if (found is IStoredAggregate stored)
        {
            page.Loaded(typeof(TEntity), key, stored.Version);
        }

        return found;
    }

    // Find(key) as a write reads its own aggregate: noted for no page.
    internal static async Task<TEntity> FindUnnotedOrMissing<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key, CancellationToken cancellationToken)
        where TEntity : class, IAggregate =>
        await FindUnnoted<TEntity>(key, cancellationToken).ConfigureAwait(false) ?? throw Missing<TEntity>(key);

    // FindOrDefault(key) as a write reads its own aggregate: noted for no page, which it would otherwise check itself against.
    internal static async Task<TEntity?> FindUnnoted<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(key);

        // Tracked in a context about to be discarded, only so what was read can be remembered for Save().
        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        var found = await AggregateLoad.FindAsync<TEntity>(context, [key], cancellationToken, tracked: true)
            .ConfigureAwait(false);

        if (found is not null)
        {
            AggregateSave.Remember(context, found);
        }

        return found;
    }

    // Find(key, version) with null for no row: the operations' entries say a row missing at a version as deleted since.
    // `admits` answers in place of the version: a request read earlier is taken when nothing it holds has changed.
    internal static async Task<TEntity?> FindOrDefault<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion version,
        Func<TEntity, bool>? admits,
        CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        cancellationToken = Ambient.Or(cancellationToken);
        ArgumentNullException.ThrowIfNull(key);

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        var found = await AggregateLoad.FindAsync<TEntity>(context, [key], cancellationToken, tracked: true)
            .ConfigureAwait(false);

        if (found is null)
        {
            return null;
        }

        // Asked first: an aggregate whose configuration ignores its Version is refused by name.
        var isAtVersion = VersionToken(context, found, version).CurrentValue is RowVersion read && read == version;
        if (!(admits?.Invoke(found) ?? isAtVersion))
        {
            throw StaleWrite.Refusal();
        }

        AggregateSave.Remember(context, found);
        return found;
    }

    /// <summary>
    ///     Loads the aggregate with <paramref name="key" /> whole, and refuses it when it is missing — what a typed id's
    ///     <c>await id.Load(version, forUpdate: true)</c> does inside a static operation that writes it.
    /// </summary>
    /// <param name="key">The primary key of the row to load.</param>
    /// <param name="version">The <see cref="Columns.Version" /> the caller read, or <see langword="null" /> to ask none.</param>
    /// <param name="forUpdate">
    ///     Locks its row first, to the end of the <c>Db.Transaction</c> it is loaded in, so nobody changes it before this
    ///     transaction has.
    /// </param>
    /// <param name="cancellationToken">Cancels the load; unset, the work this call belongs to does.</param>
    /// <returns>The aggregate and its children.</returns>
    /// <exception cref="NotFound">No row has <paramref name="key" />.</exception>
    /// <exception cref="Stale">Somebody saved it since <paramref name="version" />.</exception>
    /// <exception cref="InvalidOperationException"><paramref name="forUpdate" /> outside a <c>Db.Transaction</c>.</exception>
    public static async Task<TEntity> Load<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(
        object key,
        RowVersion? version = null,
        bool forUpdate = false,
        CancellationToken cancellationToken = default)
        where TEntity : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        if (forUpdate)
        {
            await GeneratedLocks.Row<TEntity>(key, cancellationToken).ConfigureAwait(false);
        }

        return version is { } read
            ? await Find<TEntity>(key, read, cancellationToken).ConfigureAwait(false)
            : await Find<TEntity>(key, cancellationToken).ConfigureAwait(false);
    }

    // The generated Product.Delete is not emitted for such an aggregate; this closes the direct call — and a bare Delete()
    // inside one, which binds to the protected base.
    private static void RefuseUndeletable<TEntity>()
    {
        if (!ConventionRegistry.IsDeletable(typeof(TEntity)))
        {
            throw new InvalidOperationException(
                $"{typeof(TEntity).Name} declares no public Delete(), so it is never deleted; opt in with " +
                "'public new void Delete() => base.Delete();', or retire it through a method of its own (Cancel, Archive).");
        }
    }

    // The one place the "given or owned" rule lives, and it decides BOTH questions: a caller's context is
    // theirs to dispose and theirs to save, one opened here is disposed and saved here — including when the
    // write throws. That is what makes `db:` mean "the caller owns the unit of work": two writes staged on one
    // context commit together under the caller's single SaveChangesAsync, with no transaction to start by hand.
    private static async Task<TResult> InContextAsync<TResult>(
        DbContext? db,
        Func<DbContext, Task<TResult>> write,
        CancellationToken cancellationToken)
    {
        if (db is not null)
        {
            // Inside Db.Transaction a handed-in context joins it, or is refused — it never commits on its own beside it.
            AmbientTransaction.Admit(db);
            return await write(db).ConfigureAwait(false);
        }

        var context = Db.CreateContext();
        await using var contextScope = context.ConfigureAwait(false);
        var result = await write(context).ConfigureAwait(false);

        await StaleWrite.SaveAsync(context, cancellationToken).ConfigureAwait(false);
        return result;
    }

    // Tracked, and whole: a write that applied a change to a collection which had not been loaded would see an
    // empty one and sync it away. The read path loads by key the same way, so both halves of "load one root"
    // agree about what a root is.
    private static async Task<TEntity> LoadAsync<[DynamicallyAccessedMembers(DataTrimming.Entity)] TEntity>(DbContext context, object key, CancellationToken cancellationToken)
        where TEntity : class, IAggregate
    {
        // Before the load, which would only report the row missing: with no tenant resolved every row is.
        TenantInFlight.DemandForWrite(typeof(TEntity));

        var entity = await context.Set<TEntity>().FindAsync([key], cancellationToken).ConfigureAwait(false)
                     ?? throw Missing<TEntity>(key);

        await AggregateChildren
            .LoadChildrenAsync(context, entity, cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return entity;
    }

    /// <summary>What a load or a write says of a key no row has: one sentence for <c>Find</c>, the writes and the operations.</summary>
    internal static NotFound Missing<TEntity>(object key) => MissingSentence.NotFound(typeof(TEntity), key);

    // The save's WHERE clause compares against the ORIGINAL value of a concurrency token, and a freshly
    // loaded row's original is whatever the database holds now — which would make every check pass. Pinning
    // the original to the version the caller read is what turns "someone saved since" into an exception.
    private static void ExpectVersion(DbContext context, IAggregate entity, RowVersion? version)
    {
        if (version is not { } expected)
        {
            return;
        }

        VersionToken(context, entity, expected).OriginalValue = expected;
    }

    private static PropertyEntry VersionToken(DbContext context, IAggregate entity, RowVersion expected)
    {
        var entry = context.Entry(entity);

        if (entry.Metadata.FindProperty(Columns.Version) is null)
        {
            throw new InvalidOperationException(
                $"{entry.Metadata.ClrType.Name}'s configuration ignores its Version, so it has none to compare " +
                $"{expected} with. Take the Ignore(x => x.Version) out: every aggregate has a Version.");
        }

        return entry.Property(Columns.Version);
    }
}
