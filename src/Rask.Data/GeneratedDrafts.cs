using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using Rask.Core.Authorization;
using Rask.Core.Forms;

namespace Rask.Data;

/// <summary>
///     What the generated code tells Rask of each aggregate's openers — how a draft becomes a new aggregate, how one is
///     written onto a stored aggregate, and the reason an opener gives for writing more than one aggregate — so the base
///     <c>Create&lt;X&gt;(draft)</c> and <c>Update(draft)</c> run the generated mapping without reflection.
/// </summary>
/// <remarks>
///     Called by generated code, which lives in the application's assembly. Not an API to write against: open a write
///     with <c>public static Task&lt;X&gt; Create(CreateRequest r) =&gt; Create&lt;X&gt;(r);</c>.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class GeneratedDrafts
{
    private static readonly ConcurrentDictionary<Type, Action<object, object>> Updates = new();

    // Set by Unsaved: the next opener in this flow builds its aggregate and hands it back, nothing asked or saved.
    private static readonly AsyncLocal<bool> UnsavedFlow = new();

    /// <summary>
    ///     Tells Rask how <typeparamref name="TAggregate" />'s drafts are mapped. Written by generated code only, at start-up.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="create">Builds a new aggregate from a draft, or <see langword="null" /> for one no draft creates.</param>
    /// <param name="update">Writes a draft onto a stored aggregate, or <see langword="null" /> for one no draft updates.</param>
    /// <param name="manyAggregates">The reason an opener of that name gives for writing more than one aggregate, or null.</param>
    public static void Declare<TAggregate>(
        Func<object, CancellationToken, Task<TAggregate>>? create,
        Action<TAggregate, object>? update,
        Func<string, string?>? manyAggregates)
        where TAggregate : class, IAggregate
    {
        Slot<TAggregate>.Create = create;
        Slot<TAggregate>.ManyAggregates = manyAggregates;
        if (update is not null)
        {
            Updates[typeof(TAggregate)] = (aggregate, draft) => update((TAggregate)aggregate, draft);
        }
    }

    /// <summary>
    ///     Runs an opener without saving what it builds — what a generated dry run calls: the draft mapped
    ///     (or the aggregate built) and its <c>before</c> run, with no roles asked, no transaction and nothing written.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the opener builds.</typeparam>
    /// <param name="opener">Calls the opener: <c>() =&gt; Product.Create(request)</c>.</param>
    /// <returns>The aggregate the opener built, not stored.</returns>
    public static async Task<TAggregate> Unsaved<TAggregate>(Func<Task<TAggregate>> opener)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(opener);

        // Set inside this async method, the flag reaches the opener it calls and is gone again for the caller.
        UnsavedFlow.Value = true;
        return await opener().ConfigureAwait(false);
    }

    /// <summary>
    ///     Creates one <typeparamref name="TAggregate" /> of each row through its opener — what a generated
    ///     <c>X.Create(rows)</c> calls — and saves them all in one save, in one <c>Db.Transaction</c>. Written by generated
    ///     code only.
    /// </summary>
    /// <typeparam name="TAggregate">The aggregate the opener builds.</typeparam>
    /// <typeparam name="TRow">What the opener is given.</typeparam>
    /// <param name="operation">The opener's name, for the reason it gives for writing more than one aggregate.</param>
    /// <param name="rows">What each is made of; none saves nothing.</param>
    /// <param name="opener">Calls the opener for one row: <c>static row =&gt; Product.Create(row)</c>.</param>
    /// <param name="cancellationToken">Cancels the call; unset, the work this call belongs to does.</param>
    /// <returns>The saved aggregates, in the order of the rows, once committed.</returns>
    /// <exception cref="RowsRefused{TRow}">A row was refused, so none was saved: every row a rule refused, and why.</exception>
    public static Task<IReadOnlyList<TAggregate>> OpenMany<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate, TRow>(
        string operation,
        IEnumerable<TRow> rows,
        Func<TRow, Task<TAggregate>> opener,
        CancellationToken cancellationToken = default)
        where TAggregate : class, IAggregate =>
        ManyCreate.Run(rows, opener, Slot<TAggregate>.ManyAggregates?.Invoke(operation), cancellationToken);

    /// <summary>The refusal a generated mapping throws for a draft of a type it was not written for.</summary>
    /// <typeparam name="TAggregate">The aggregate.</typeparam>
    /// <param name="draft">The draft handed in.</param>
    /// <returns>The exception to throw.</returns>
    public static InvalidOperationException Undrafted<TAggregate>(object? draft) =>
        new($"{typeof(TAggregate).Name} has no generated mapping for a draft of type '{draft?.GetType().Name ?? "null"}': "
            + "the opener's draft must be statically typed (RASK355).");

    // One opener's run: the draft's own rules (IRules) asked — the ones its form asked as it was filled in, every refusal
    // under its member at once — then the roles of the write its name says, then built — the draft mapped, its before run —
    // and saved in one Db.Transaction, as the entry of a factory runs (GeneratedOperations.Build).
    internal static async Task<TAggregate> Open<[DynamicallyAccessedMembers(DataTrimming.Entity)] TAggregate>(
        string operation,
        Func<CancellationToken, Task<TAggregate>> build,
        Func<TAggregate, Task>? before,
        object? draft = null)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(build);
        var cancellationToken = Ambient.Or(default);

        // One of X.Create(rows): everything a single row is asked, and the save is the set's.
        var turn = RowTurn.Current is RowTurn<TAggregate> row && row.Takes() ? row : null;
        if (turn is null && UnsavedFlow.Value)
        {
            // Only the opener the flag was set for: whatever it builds inside is saved as it would be.
            UnsavedFlow.Value = false;
            return await Built(build, before, cancellationToken).ConfigureAwait(false);
        }

        if (draft is not null)
        {
            var failures = await RequestRules.Check(draft, cancellationToken).ConfigureAwait(false);
            if (failures.Count > 0)
            {
                throw GeneratedOperations.Refused(failures);
            }
        }

        var name = string.IsNullOrEmpty(operation) ? "Create" : operation;
        var rule = OperationRules.TryGet(typeof(TAggregate), name, out var named) || OperationRules.TryGet(typeof(TAggregate), "Create", out named)
            ? named
            : null;
        if (turn is not null)
        {
            WriteAuthorization.DemandNow(typeof(TAggregate), rule, name);
            return await turn.Hold(() => GeneratedOperations.Built(name, rule, () => Built(build, before, cancellationToken), cancellationToken))
                .ConfigureAwait(false);
        }

        return await GeneratedOperations.Build(
            name,
            rule,
            Slot<TAggregate>.ManyAggregates?.Invoke(name),
            () => Built(build, before, cancellationToken),
            given: null,
            cancellationToken).ConfigureAwait(false);
    }

    // The draft made into a new aggregate by the generated mapping.
    internal static Task<TAggregate> Map<TAggregate>(object draft, CancellationToken cancellationToken)
        where TAggregate : class, IAggregate
    {
        ArgumentNullException.ThrowIfNull(draft);
        return Slot<TAggregate>.Create is { } create
            ? create(draft, cancellationToken)
            : throw Undrafted<TAggregate>(draft);
    }

    // The draft written onto the aggregate by the generated mapping of its runtime type.
    internal static void Apply(object aggregate, object draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        for (var type = aggregate.GetType(); type is not null; type = type.BaseType)
        {
            if (Updates.TryGetValue(type, out var update))
            {
                update(aggregate, draft);
                return;
            }
        }

        throw new InvalidOperationException(
            $"{aggregate.GetType().Name} has no generated mapping for a draft of type '{draft.GetType().Name}': declare the "
            + "aggregate partial, and open its update with 'public void Update(UpdateRequest r) => base.Update(r);'.");
    }

    private static async Task<TAggregate> Built<TAggregate>(
        Func<CancellationToken, Task<TAggregate>> build, Func<TAggregate, Task>? before, CancellationToken cancellationToken)
    {
        var aggregate = await build(cancellationToken).ConfigureAwait(false);
        if (before is not null)
        {
            await before(aggregate).ConfigureAwait(false);
        }

        return aggregate;
    }

    private static class Slot<TAggregate>
    {
#pragma warning disable S2743 // one per aggregate type is the point: the mapping declared is that aggregate's own, read with no lookup
        internal static Func<object, CancellationToken, Task<TAggregate>>? Create { get; set; }

        internal static Func<string, string?>? ManyAggregates { get; set; }
#pragma warning restore S2743
    }
}
