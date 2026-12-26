using System.Diagnostics.CodeAnalysis;
using Rask.Core.Globalization;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     An entry called from a page's event with no version is checked against the version the page showed
///     (<see cref="IPageVersions" />): what the reader saw is what they save over, with no version in any call.
/// </summary>
/// <remarks>
///     <para>
///         A version the caller gave wins. Outside a page — a job, an HTTP request, a test's own call, a live-event
///         handler — there is nothing to check against, and the write is checked from its own load to its own save, as
///         it always was. An id the page never showed is written unchecked (the page logs it in Development).
///     </para>
///     <para>
///         Refused as stale, the page reads the aggregate again and the reader is told so in the formal sentence
///         (<see cref="RaskString.ChangedMeanwhileReread" />) — unless the step itself refuses on the aggregate as it now
///         stands (<see cref="StaleExplanation" />), whose own sentence says more. Committed, the page remembers the
///         version it saved at, so it never refuses its own next write. A row somebody deleted meanwhile is said too —
///         <see cref="RaskString.DeletedAlready" /> for a delete, <see cref="RaskString.DeletedMeanwhile" /> for a change —
///         and the page reads it again; the app catches nothing.
///     </para>
/// </remarks>
internal static class ShownWrites
{
    /// <summary>The sentence of a write refused against what the page showed, in English.</summary>
    internal const string Message = "Someone changed this meanwhile. We reloaded it — review it and try again.";

    /// <summary>The sentence of a page's delete whose row somebody deleted already, in English.</summary>
    internal const string DeletedAlreadyMessage = "Someone deleted this in the meantime.";

    /// <summary>The sentence of a page's change whose row somebody deleted, in English.</summary>
    internal const string DeletedMeanwhileMessage = "Someone deleted this meanwhile.";

    /// <summary>The version a write by <paramref name="key" /> checks: <paramref name="given" />, else the one the page showed.</summary>
    internal static RowVersion? Checked<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        IPageVersions? page, object key, RowVersion? given)
        where TAggregate : class, IAggregate =>
        given ?? page?.Shown(typeof(TAggregate), ReadModelRegistry.ReadTypeOf(typeof(TAggregate)), key);

    /// <summary>
    ///     Runs <paramref name="write" /> for a page: a commit is remembered at the version <paramref name="saved" /> holds,
    ///     and a stale refusal of a version the page showed (<paramref name="shown" />) reads the aggregate again and says so.
    /// </summary>
    internal static async Task<T> Written<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, T>(
        IPageVersions page,
        object key,
        bool shown,
        bool deletes,
        Func<Task<T>> write,
        Func<TAggregate?> saved,
        CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        T result;
        try
        {
            result = await write().ConfigureAwait(false);
        }
        catch (Stale stale) when (shown)
        {
            var current = await GeneratedModelWrites.FindUnnoted<TAggregate>(key, cancellationToken).ConfigureAwait(false);
            page.Refused(typeof(TAggregate), key, (current as IStoredAggregate)?.Version);
            throw Reread(stale);
        }
        catch (NotFound missing) when (missing is not RowMissing { Reread: true })
        {
            // Gone meanwhile: the page reads it again and the reader is told, with nothing for the app to catch.
            if (await GeneratedModelWrites.FindUnnoted<TAggregate>(key, cancellationToken).ConfigureAwait(false) is not null)
            {
                throw;
            }

            page.Refused(typeof(TAggregate), key, current: null);
            throw new RowMissing(
                deletes
                    ? RaskStrings.Get(RaskString.DeletedAlready, DeletedAlreadyMessage)
                    : RaskStrings.Get(RaskString.DeletedMeanwhile, DeletedMeanwhileMessage),
                missing)
            { Reread = true, Key = key };
        }

        if (saved() is IStoredAggregate { DeleteMarked: false } aggregate)
        {
            page.Saved(typeof(TAggregate), key, aggregate.Version);
        }

        return result;
    }

    // The step's own refusal on the fresh aggregate says more than "changed meanwhile", and stays; the bare concurrency
    // refusal becomes the sentence that says the page has read it again.
    private static Stale Reread(Stale stale) =>
        stale.InnerException is Stale
            ? new Stale(stale.Sentence, stale.Failures, stale) { Reread = true }
            : new Stale(RaskStrings.Get(RaskString.ChangedMeanwhileReread, Message), innerException: stale) { Reread = true };
}
