using System.Diagnostics.CodeAnalysis;
using Rask.Core.Globalization;
using Rask.Core.Messaging;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     A delete a page's event calls — <c>Supply.Delete(id)</c>, <c>Supply.Delete(supply)</c>, a row menu's, an editor's — is
///     judged by what its reader has before them, as a form's save is: a save since that changed nothing shown deletes
///     silently, and one that did is told once.
/// </summary>
/// <remarks>
///     <para>
///         An archive and a restore are the same press with another verb — <c>Lorry.Archive(id)</c>, <c>Lorry.Restore(id)</c>,
///         a row menu's — and are judged here too; only a row gone meanwhile is said in a change's words.
///     </para>
///     <para>
///         Told, the page reads the aggregate again and the next press is checked against what is stored now, so it deletes
///         unless somebody saved it once more. A rule that refuses the delete on the aggregate as it now stands
///         (<see cref="StaleExplanation" />) says its own sentence instead, and a row already deleted says that.
///     </para>
///     <para>
///         Inside the app's own <c>Db.Transaction</c> the delete is tried once, judged before it by a read inside that
///         transaction: a save landing between the two is told. What a refusal does to the page waits for the end of that
///         transaction (<see cref="SpawnedWork.OnceOver" />).
///     </para>
///     <para>
///         A version the caller gave is strict at every press, and outside a page — a job, a request, a test's own call —
///         there is no reader to tell.
///     </para>
/// </remarks>
internal static class ShownDeletes
{
    // A row written all the time is told to the reader after this many, rather than raced for ever.
    private const int MostTries = 3;

    /// <summary>Runs <paramref name="delete" /> at the version it is to be checked at, null for as the row stands.</summary>
    /// <param name="page">The page whose event called it, or null.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="given">The version the call gave: strict.</param>
    /// <param name="held">The version of the aggregate the call was handed.</param>
    /// <param name="delete">One try of the delete, at a version.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <param name="deletes">False for a press that is no delete: a row gone meanwhile is what it wanted to change.</param>
    internal static async Task Run<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        IPageVersions? page, object key, RowVersion? given, RowVersion? held, Func<RowVersion?, Task> delete, CancellationToken cancellationToken,
        bool deletes = true)
        where TAggregate : class, IAggregate
    {
        if (page is null)
        {
            await delete(given ?? held).ConfigureAwait(false);
            return;
        }

        var shown = given is null ? page.ShownToDelete(typeof(TAggregate), ReadModelRegistry.ReadTypeOf(typeof(TAggregate)), key, held) : null;
        var at = given ?? shown?.Version ?? held;

        // Inside a transaction of the caller's a try that was refused is part of it: it is not made again there. So what is
        // shown is judged before the only one.
        var alone = AmbientTransaction.Current is null;
        var tries = alone ? MostTries : 0;
        if (!alone && shown is not null)
        {
            at = await Judged<TAggregate>(key, shown, at, cancellationToken).ConfigureAwait(false);
        }

        while (true)
        {
            try
            {
                await delete(at).ConfigureAwait(false);
                return;
            }
            catch (Stale stale) when (shown is not null && !stale.Reread)
            {
                at = await Again<TAggregate>(page, key, shown, at, stale, mayTry: tries > 0, deletes, cancellationToken).ConfigureAwait(false);
                tries--;
            }
            catch (NotFound missing) when (missing is not RowMissing { Reread: true })
            {
                if (await GeneratedModelWrites.FindUnnoted<TAggregate>(key, cancellationToken).ConfigureAwait(false) is not null)
                {
                    throw;
                }

                throw Gone<TAggregate>(page, key, missing, deletes);
            }
        }
    }

    /// <summary>
    ///     What a try of the delete loads. A row that is gone, which the page of the event showed, says what the delete itself
    ///     would, <see cref="RaskString.DeletedAlready" /> — and nothing is told to the page, as nothing was done.
    /// </summary>
    /// <param name="page">The page whose event asked, or null.</param>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="version">The version the caller read, or null.</param>
    /// <param name="find">Loads the aggregate, refusing one that is not there.</param>
    internal static async Task<TAggregate> Found<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        IPageVersions? page, object key, RowVersion? version, Func<Task<TAggregate>> find)
        where TAggregate : class, IAggregate
    {
        // Asked before the first await, where the flow is still the event's.
        var shown = page?.ShownToDelete(typeof(TAggregate), ReadModelRegistry.ReadTypeOf(typeof(TAggregate)), key, version) is not null;
        try
        {
            return await find().ConfigureAwait(false);
        }
        catch (NotFound missing) when (shown)
        {
            throw Already(key, missing);
        }
    }

    // The version stored now, read inside the caller's transaction, when nothing shown has changed since; else the one shown,
    // which the delete is then refused at.
    internal static async Task<RowVersion?> Judged<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, IShownAggregate shown, RowVersion? at, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        if (await GeneratedModelWrites.FindUnnoted<TAggregate>(key, cancellationToken).ConfigureAwait(false) is not { } stored)
        {
            return at;
        }

        var version = ((IStoredAggregate)stored).Version;
        return version != at && await shown.StillShows(stored, version).ConfigureAwait(false) ? version : at;
    }

    // The version to try again at when nothing shown has changed, and what the reader is told when something has.
    private static async Task<RowVersion> Again<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        IPageVersions page, object key, IShownAggregate shown, RowVersion? at, Stale stale, bool mayTry, bool deletes, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        if (await GeneratedModelWrites.FindUnnoted<TAggregate>(key, cancellationToken).ConfigureAwait(false) is not { } stored)
        {
            throw Gone<TAggregate>(page, key, stale, deletes);
        }

        var version = ((IStoredAggregate)stored).Version;

        // Its own rule refused it as it now stands: tried again it would only be refused again.
        if (mayTry && version != at && stale.InnerException is not Stale && await shown.StillShows(stored, version).ConfigureAwait(false))
        {
            return version;
        }

        shown.Told(stored, version);
        throw ChangedMeanwhile.Reread(stale);
    }

    // What the reader is told of a row somebody deleted, which the page reads again.
    internal static RowMissing Gone<TAggregate>(IPageVersions page, object key, Exception cause, bool deletes)
    {
        page.Refused(typeof(TAggregate), key, current: null);
        return deletes ? Already(key, cause) : ChangedMeanwhile.Deleted(key, cause);
    }

    private static RowMissing Already(object key, Exception cause) =>
        new(RaskStrings.Get(RaskString.DeletedAlready, ShownWrites.DeletedAlreadyMessage), cause) { Reread = true, Key = key };
}
