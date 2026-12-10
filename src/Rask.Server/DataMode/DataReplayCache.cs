namespace Rask.Server.DataMode;

/// <summary>
///     What each write answered, by its key, so a write the page sends again — its connection dropped before the
///     answer arrived — answers the same and does not run twice.
/// </summary>
/// <remarks>
///     <para>
///         In memory only, least recently used first out, each entry for <see cref="Lifetime" /> at most (owner, Q11):
///         a resend comes within seconds of the drop. A server that restarts between the write and its resend may
///         run it again; that is accepted.
///     </para>
///     <para>
///         Keyed by the user and the key the page drew, so a key is nobody else's to answer with. Holds the task, not
///         only its result: a write still running when the page sends it again is joined, not started again.
///     </para>
/// </remarks>
internal sealed class DataReplayCache(int capacity = DataReplayCache.DefaultCapacity, TimeSpan? lifetime = null)
{
    internal const int DefaultCapacity = 4096;

    private readonly Dictionary<string, LinkedListNode<Entry>> _byKey = new(StringComparer.Ordinal);
    private readonly LinkedList<Entry> _byUse = [];
    private readonly Lock _gate = new();

    /// <summary>How long an answer is kept.</summary>
    public TimeSpan Lifetime { get; } = lifetime ?? TimeSpan.FromMinutes(10);

    /// <summary>How many answers are held now.</summary>
    public int Count
    {
        get
        {
            lock (_gate)
            {
                return _byKey.Count;
            }
        }
    }

    /// <summary>
    ///     The answer <paramref name="key" /> already has or is still working out — or, when <paramref name="owned" />
    ///     is not null, a new entry the caller now owns: it sets the answer, or <see cref="Forget" />s the entry.
    /// </summary>
    public Task<DataReply?> Claim(string? user, string key, out TaskCompletionSource<DataReply?>? owned)
    {
        var id = IdOf(user, key);
        var now = Environment.TickCount64;
        lock (_gate)
        {
            if (_byKey.TryGetValue(id, out var known) && now - known.Value.Stamp < (long)Lifetime.TotalMilliseconds)
            {
                _byUse.Remove(known);
                _byUse.AddFirst(known);
                owned = null;
                return known.Value.Answer.Task;
            }

            if (known is not null)
            {
                Drop(known);
            }

            while (_byKey.Count >= capacity && _byUse.Last is { } oldest)
            {
                Drop(oldest);
            }

            owned = new TaskCompletionSource<DataReply?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _byKey[id] = _byUse.AddFirst(new Entry(id, now, owned));
            return owned.Task;
        }
    }

    /// <summary>Lets go of an owned entry whose write never ran (cancelled): sent again, it runs.</summary>
    public void Forget(string? user, string key, TaskCompletionSource<DataReply?> owned)
    {
        lock (_gate)
        {
            if (_byKey.TryGetValue(IdOf(user, key), out var node) && ReferenceEquals(node.Value.Answer, owned))
            {
                Drop(node);
            }
        }

        owned.TrySetResult(null);
    }

    private static string IdOf(string? user, string key) => (user ?? string.Empty) + "\n" + key;

    private void Drop(LinkedListNode<Entry> node)
    {
        _byUse.Remove(node);
        _byKey.Remove(node.Value.Id);
    }

    private sealed record Entry(string Id, long Stamp, TaskCompletionSource<DataReply?> Answer);
}
