using System.ComponentModel;
using Rask.Core.Authorization;
using Rask.Wire;

namespace Rask.Data;

/// <summary>
///     How a generated <c>Form.For</c> writes a list of children through the aggregate's own verbs —
///     <c>AddLine</c>, <c>ChangeLine</c>, <c>RemoveLine</c> — in the same save as the operation it was opened for.
/// </summary>
/// <remarks>
///     <para>
///         Called by generated code only; not an API to write against. The form's submit hands <see cref="Around{TAggregate}" />
///         what to run on the aggregate the entry loads, and calls the entry inside it: the entry runs its own step, then
///         those verbs, then its one save — so the step and every row's verb commit or roll back together.
///     </para>
///     <para>
///         Each verb's own <c>[Authorize]</c> is asked as it is called (<see cref="Demand{TAggregate}" />), and a
///         <c>Conflict</c> it throws is told under the row it was called for (<see cref="Refuse" />), every row's at once.
///     </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedRowVerbs
{
    /// <summary>What a row says when a member its change verb does not take was changed.</summary>
    internal const string UnchangeableMessage = "This cannot be changed once the row is saved: remove the row and add it again.";

    /// <summary>What the form says when a row was taken away that no verb removes.</summary>
    internal const string KeptMessage = "A row was taken away, but these rows cannot be removed.";

    // The verbs waiting for the entry in flight, keyed by the aggregate they run on.
    private static readonly AsyncLocal<Pending?> Waiting = new();

    /// <summary>
    ///     Runs <paramref name="then" /> on the <typeparamref name="TAggregate" /> keyed <paramref name="key" /> that the
    ///     entry called inside the returned scope loads — after its own step and before its save.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the entry writes.</typeparam>
    /// <param name="key">Its id.</param>
    /// <param name="then">The verbs, called on the loaded aggregate.</param>
    /// <returns>The scope: dispose it once the entry has returned.</returns>
    public static IDisposable Around<TAggregate>(object key, Func<TAggregate, CancellationToken, Task> then)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(then);

        var before = Waiting.Value;
        Waiting.Value = new Pending(typeof(TAggregate), key, (aggregate, cancellationToken) => then((TAggregate)aggregate, cancellationToken));
        return new Scope(before);
    }

    /// <summary>Asks the <c>[Authorize]</c> of the verb <paramref name="verb" /> of the aggregate in hand, as its own entry would.</summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="aggregate">The aggregate the verb is called on.</param>
    /// <param name="verb">The verb's name.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>A task that completes once the verb is admitted.</returns>
    /// <exception cref="Forbidden">Its rule does not admit the principal.</exception>
    public static ValueTask Demand<TAggregate>(TAggregate aggregate, string verb, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(aggregate);
        ArgumentException.ThrowIfNullOrWhiteSpace(verb);
        return OperationRules.TryGet(typeof(TAggregate), verb, out var rule) && rule.Length > 0
            ? WriteAuthorization.Demand(typeof(TAggregate), rule, aggregate, verb, cancellationToken)
            : default;
    }

    /// <summary>
    ///     Tells what a verb refused under <paramref name="field" /> — the row it was called for — or over the whole form
    ///     when it is null; a failure the refusal names a field of itself keeps it.
    /// </summary>
    /// <param name="refused">What the verb threw.</param>
    /// <param name="field">The row's field, <c>Lines[1].Quantity</c>; null for a row no longer drawn.</param>
    /// <param name="failures">Where the failures go.</param>
    public static void Refuse(Conflict refused, string? field, ICollection<FieldFailure> failures)
    {
        ArgumentNullException.ThrowIfNull(refused);
        ArgumentNullException.ThrowIfNull(failures);
        foreach (var failure in refused.Failures)
        {
            failures.Add(failure.Fields.Count == 0 && field is not null ? failure with { Fields = [field] } : failure);
        }
    }

    /// <summary>What a row says under a member its change verb does not take, or that no verb changes, when it was changed.</summary>
    /// <param name="field">The member's field: <c>Lines[1].Product</c>.</param>
    /// <returns>The failure.</returns>
    public static FieldFailure Unchangeable(string field) => new(UnchangeableMessage, [field]);

    /// <summary>What the form says when a row was taken away from a list the aggregate writes no remove verb for.</summary>
    /// <returns>The failure, about the form as a whole: the row is no longer drawn.</returns>
    public static FieldFailure Kept() => new(KeptMessage, []);

    /// <summary>What a row says whose child is no longer held: it was removed since the form was read.</summary>
    /// <param name="field">The row's field.</param>
    /// <returns>The failure.</returns>
    public static FieldFailure Gone(string field) => new(StaleWrite.GoneSentence(), [field]);

    /// <summary>Runs the verbs waiting for <paramref name="aggregate" />, once: what the entry does after its own step.</summary>
    internal static Task Ran<TAggregate>(TAggregate aggregate, object key, CancellationToken cancellationToken)
        where TAggregate : class
    {
        if (Waiting.Value is not { } pending || pending.Type != typeof(TAggregate) || !Equals(pending.Key, key))
        {
            return Task.CompletedTask;
        }

        Waiting.Value = null;
        return pending.Then(aggregate, cancellationToken);
    }

    private sealed record Pending(Type Type, object Key, Func<object, CancellationToken, Task> Then);

    private sealed class Scope(Pending? before) : IDisposable
    {
        public void Dispose() => Waiting.Value = before;
    }
}
