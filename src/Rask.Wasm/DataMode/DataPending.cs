namespace Rask.Wasm.DataMode;

/// <summary>
///     The data calls that wait for their answer, by id, in the order they were made: every call that left and was not
///     answered — or that has not left yet — goes (again) on the next connection, oldest first.
/// </summary>
/// <remarks>
///     Nothing is let go to keep the count down: a write the page made is never dropped, and the server answers a write it
///     has already run from what it remembers (its key), so sending it again cannot run it twice.
/// </remarks>
internal sealed class DataPending
{
    private readonly OrderedDictionary<long, string> _held = [];

    /// <summary>How many calls wait.</summary>
    public int Count => _held.Count;

    /// <summary>Call <paramref name="id" />, as <paramref name="frame" />, is waiting for its answer.</summary>
    public void Add(long id, string frame) => _held[id] = frame;

    /// <summary>Call <paramref name="id" /> was answered or cancelled; false when it was not held.</summary>
    public bool Settle(long id) => _held.Remove(id);

    /// <summary>Whether call <paramref name="id" /> still waits.</summary>
    public bool Holds(long id) => _held.ContainsKey(id);

    /// <summary>What a new connection sends, oldest first.</summary>
    public IReadOnlyList<string> Again() => [.. _held.Values];
}
