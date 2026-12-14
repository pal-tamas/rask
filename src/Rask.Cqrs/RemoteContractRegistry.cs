using System.ComponentModel;

namespace Rask.Cqrs;

/// <summary>
///     Every <c>[OffThread]</c> call that has a generated codec, keyed both by its carrier's CLR type and by its wire
///     name, and where such a call goes. Populated at module load by the code the source generator emits, then read by
///     the worker to run a call it was sent. This type is public only so generated code can call into it; you do not
///     use it directly.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class RemoteContractRegistry
{
    private static readonly Lock Gate = new();

    // One entry per contributing assembly, keyed by that assembly's generated registry type, so a
    // hot-reload re-run swaps that assembly's contribution instead of merging into it — the same
    // shape (and the same reason) as CqrsRegistry's event groups.
    private static readonly List<(object Key, RemoteContract[] Items)> Groups = [];

    // Rebuilt under the gate and installed in a single store, so a dispatch in flight observes either
    // the complete old pair of tables or the complete new one.
    private static volatile Dictionary<Type, RemoteContract> _byType =
        new Dictionary<Type, RemoteContract>();

    private static volatile Dictionary<string, RemoteContract> _byName =
        new Dictionary<string, RemoteContract>(StringComparer.Ordinal);

    private static volatile RemoteContract[] _all = [];

    /// <summary>Every registered contract, in no meaningful order.</summary>
    internal static IReadOnlyList<RemoteContract> All => _all;

    /// <summary>
    ///     Whether an <c>[OffThread]</c> call goes to a worker: on a page in a browser, once Rask.Wasm has set the
    ///     transport. False everywhere else — a server, a prerender pass, a test — where the interceptor at the call site
    ///     runs the method on the thread pool.
    /// </summary>
    public static bool HasWorker => OffThread is not null;

    /// <summary>
    ///     Where a call to an <c>[OffThread]</c> method goes on a page in a browser: the transport to the page's Web
    ///     Worker, which Rask.Wasm sets as the app starts. Null everywhere else.
    /// </summary>
    internal static IRemoteDispatch? OffThread { get; set; }

    /// <summary>Sends an <c>[OffThread]</c> call that answers to the worker. Generated: the interceptor calls it.</summary>
    /// <typeparam name="TResult">What the method answers.</typeparam>
    /// <param name="contract">The call's contract.</param>
    /// <param name="message">The carried arguments.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the method answered in the worker.</returns>
    /// <exception cref="InvalidOperationException">No worker is attached (<see cref="HasWorker" /> is false).</exception>
    public static Task<TResult> SendToWorker<TResult>(RemoteContract contract, object message, CancellationToken cancellationToken) =>
        Worker().Send<TResult>(contract, message, cancellationToken);

    /// <summary>Sends an <c>[OffThread]</c> call that answers nothing to the worker. Generated: the interceptor calls it.</summary>
    /// <param name="contract">The call's contract.</param>
    /// <param name="message">The carried arguments.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that completes when the method has, in the worker.</returns>
    /// <exception cref="InvalidOperationException">No worker is attached (<see cref="HasWorker" /> is false).</exception>
    public static Task SendToWorker(RemoteContract contract, object message, CancellationToken cancellationToken) =>
        Worker().Send(contract, message, cancellationToken);

    private static IRemoteDispatch Worker() =>
        OffThread ?? throw new InvalidOperationException("No [OffThread] worker is attached here; the call runs where it is made.");

    /// <summary>
    ///     Installs <paramref name="contracts" /> as the complete set owned by
    ///     <paramref name="groupKey" />, replacing anything that key contributed before.
    /// </summary>
    /// <param name="groupKey">The contributing assembly's generated registry type.</param>
    /// <param name="contracts">That assembly's complete contract set.</param>
    public static void Replace(object groupKey, IEnumerable<RemoteContract> contracts)
    {
        ArgumentNullException.ThrowIfNull(groupKey);
        ArgumentNullException.ThrowIfNull(contracts);

        var items = contracts as RemoteContract[] ?? [.. contracts];
        lock (Gate)
        {
            for (var i = 0; i < Groups.Count; i++)
            {
                if (!ReferenceEquals(Groups[i].Key, groupKey))
                {
                    continue;
                }

                if (Groups[i].Items.AsSpan().SequenceEqual(items))
                {
                    return;
                }

                // Rebuild rejects a set that collides with another assembly's, and it must not leave the
                // rejected group behind: every later Replace rebuilds from the whole list, so a poisoned
                // entry would keep throwing for registrations that have nothing wrong with them.
                var previous = Groups[i];
                Groups[i] = (groupKey, items);
                try
                {
                    Rebuild();
                }
                catch
                {
                    Groups[i] = previous;
                    throw;
                }

                return;
            }

            Groups.Add((groupKey, items));
            try
            {
                Rebuild();
            }
            catch
            {
                Groups.RemoveAt(Groups.Count - 1);
                throw;
            }
        }
    }

    /// <summary>Finds the contract for a carrier type.</summary>
    /// <param name="messageType">The carrier's CLR type.</param>
    /// <param name="contract">The contract, when one is registered.</param>
    /// <returns>True when a contract was found.</returns>
    internal static bool TryGet(Type messageType, out RemoteContract? contract) =>
        _byType.TryGetValue(messageType, out contract);

    /// <summary>Finds the contract for a wire name — the name a frame from the page carries.</summary>
    /// <param name="name">The wire name, exactly as received. Matched ordinally.</param>
    /// <param name="contract">The contract, when one is registered.</param>
    /// <returns>True when a contract was found, before anything of the frame's body is decoded.</returns>
    internal static bool TryGet(string name, out RemoteContract? contract)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out contract);
    }

    // Caller holds the gate. A duplicate wire name across two assemblies is a real ambiguity — the
    // worker could not tell which method a frame meant — so it throws here rather than letting
    // last-writer-wins decide it silently at module load.
    private static void Rebuild()
    {
        var byType = new Dictionary<Type, RemoteContract>();
        var byName = new Dictionary<string, RemoteContract>(StringComparer.Ordinal);

        foreach (var (_, items) in Groups)
        {
            foreach (var contract in items)
            {
                byType[contract.MessageType] = contract;

                if (byName.TryGetValue(contract.Name, out var existing) &&
                    existing.MessageType != contract.MessageType)
                {
                    throw new InvalidOperationException(
                        $"Two messages claim the wire name '{contract.Name}': '{existing.MessageType}' and "
                        + $"'{contract.MessageType}'. A wire name addresses exactly one message, so give one "
                        + "of them an explicit name.");
                }

                byName[contract.Name] = contract;
            }
        }

        _byType = byType;
        _byName = byName;
        _all = [.. byType.Values];
    }
}
