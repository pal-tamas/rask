using System.Diagnostics.CodeAnalysis;
using Rask.Values;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     What a versioned write refused because the version moved on says instead, when it can say more: the same step tried
///     as a dry run (<see cref="DryRun" />) on the aggregate as it now stands — read afresh, nothing saved, its events
///     discarded.
/// </summary>
/// <remarks>
///     <para>
///         Two people close the same period from two screens read at version 3. The second save finds version 4 and is
///         refused — but "someone else changed this" sends them to reload a page only to be told "already closed". So the
///         step is tried on the fresh period: its own refusal, its <c>Saving()</c>, <c>Updating(changed)</c> or <c>Deleting()</c>, and the
///         store's rules asked as queries. When that refuses, its refusal (its sentence, under its field) is the answer;
///         a row deleted meanwhile says it is gone. When the step would go through on the fresh state, the concurrency
///         refusal stands: what the reader saw is not what they would save over, so they review it and save again.
///     </para>
///     <para>
///         Nothing is written either way. The dry run stages on a context that is never saved, refuses a save tried inside
///         it (<see cref="DryRun.RefuseSave" />) and takes no lock — which is why a step must stay pure: it changes its own
///         aggregate and calls nothing outside it (no mail, no HTTP, no other aggregate's save).
///     </para>
/// </remarks>
internal static class StaleExplanation
{
    /// <summary>
    ///     Runs <paramref name="write" />; when it is refused as stale and <paramref name="version" /> was given, answers
    ///     with what <paramref name="tryFresh" /> finds instead, or the stale refusal when it finds nothing.
    /// </summary>
    internal static async Task<T> Explained<T>(
        RowVersion? version, Func<Task<T>> write, Func<Task<IReadOnlyList<FieldFailure>>> tryFresh)
    {
        if (version is null)
        {
            return await write().ConfigureAwait(false);
        }

        try
        {
            return await write().ConfigureAwait(false);
        }
        catch (Stale stale)
        {
            var failures = await tryFresh().ConfigureAwait(false);
            if (failures.Count == 0)
            {
                throw;
            }

            throw new Stale(RefusalSentences.Said(failures, StaleWrite.Sentence()), failures, stale);
        }
    }

    /// <summary>What <paramref name="apply" /> would be refused for on the aggregate as it now stands; a row deleted meanwhile is gone.</summary>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="admitted">Asks the operation's rule of the aggregate as it now stands: whoever may not run it is told that alone.</param>
    /// <param name="apply">The step.</param>
    /// <param name="cancellationToken">Cancels the try.</param>
    internal static Task<IReadOnlyList<FieldFailure>> Step<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, Func<TAggregate, ValueTask> admitted, Func<TAggregate, Task> apply, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate =>
        DryRun.Of(async () =>
        {
            var fresh = await GeneratedOperations.Stored<TAggregate>(key, cancellationToken).ConfigureAwait(false);
            await admitted(fresh).ConfigureAwait(false);
            WriteAuthorization.Admit(fresh);
            await apply(fresh).ConfigureAwait(false);
            return fresh;
        }, cancellationToken);

    /// <summary>What the delete of the aggregate as it now stands would be refused for; a row deleted meanwhile is gone.</summary>
    /// <param name="key">The id of the aggregate.</param>
    /// <param name="admitted">Asks the delete's rule of the aggregate as it now stands.</param>
    /// <param name="cancellationToken">Cancels the try.</param>
    internal static Task<IReadOnlyList<FieldFailure>> Deletion<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        object key, Func<TAggregate, ValueTask> admitted, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate =>
        DryRun.OfDelete(async () =>
        {
            var fresh = await GeneratedOperations.Stored<TAggregate>(key, cancellationToken).ConfigureAwait(false);
            await admitted(fresh).ConfigureAwait(false);
            return fresh;
        }, cancellationToken);
}
