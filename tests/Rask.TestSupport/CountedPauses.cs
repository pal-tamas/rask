using System.Collections.Concurrent;

namespace Rask.TestSupport;

/// <summary>
/// A clock that notes how many renders had been made as each pause of one length begins, so a page that is slowed is
/// told by what it made between two pauses, and not by how long that took on the machine at hand.
/// </summary>
/// <remarks>The pauses take their real time; the clock's own timestamp stands still, so no row ends for a slow machine.</remarks>
/// <param name="pause">The length of the timers to count at.</param>
/// <param name="made">How many renders have been made.</param>
public sealed class CountedPauses(TimeSpan pause, Func<int> made) : TimeProvider
{
    private readonly ConcurrentQueue<int> _madeAt = new();

    /// <summary>How many pauses have begun.</summary>
    public int Count => _madeAt.Count;

    /// <summary>
    /// What was made from each pause to the next, from the second on: renders let through before the page was slowed may
    /// still be on their way as the first begins.
    /// </summary>
    public int[] Between()
    {
        var at = _madeAt.ToArray();
        return [.. at.Skip(2).Zip(at.Skip(1), static (next, before) => next - before)];
    }

    public override long GetTimestamp() => 1;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        if (dueTime == pause)
        {
            _madeAt.Enqueue(made());
        }

        return base.CreateTimer(callback, state, dueTime, period);
    }
}
