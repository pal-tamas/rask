using System.Collections.Concurrent;

namespace Rask.Server;

/// <summary>
///     The work an owner started without awaiting it — a removal after a grace, a send it does not wait for — and still
///     owes an end: its dispose awaits <see cref="Ended" />, so none of it runs once the dispose has returned.
/// </summary>
internal sealed class OwnedWork
{
    private readonly ConcurrentDictionary<Task, byte> _running = new();

    /// <summary>How many pieces are still running.</summary>
    public int Count => _running.Count;

    /// <summary>Owns <paramref name="work" /> until it ends.</summary>
    public void Track(Task work)
    {
        _running[work] = 0;
        _ = work.ContinueWith(
            static (ended, state) => ((ConcurrentDictionary<Task, byte>)state!).TryRemove(ended, out _),
            _running,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    /// <summary>Every piece ended, whatever it ended with — those started while waiting too.</summary>
    public async Task Ended()
    {
        while (!_running.IsEmpty)
        {
            await Task.WhenAll(_running.Keys).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }
}
