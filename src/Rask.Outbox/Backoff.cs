using System.Security.Cryptography;

namespace Rask.Outbox;

/// <summary>
///     How long a failed outbox row waits for its next attempt: <c>delay × 2^(attempt − 1)</c>, capped, then moved by up
///     to a fifth either way, so rows that failed together — a partner down for a minute — do not all come back at once.
/// </summary>
internal static class Backoff
{
    // The jitter, in thousandths: up to a fifth of the wait either way.
    private const int Jitter = 200;

    /// <summary>The wait after the <paramref name="attempt" />th attempt failed.</summary>
    /// <param name="attempt">Which attempt failed, from 1.</param>
    /// <param name="delay">The wait after the first failure.</param>
    /// <param name="max">The longest wait.</param>
    internal static TimeSpan After(int attempt, TimeSpan delay, TimeSpan max) =>
        After(attempt, delay, max, RandomNumberGenerator.GetInt32(-Jitter, Jitter + 1));

    /// <summary>The wait after the <paramref name="attempt" />th attempt failed, moved by <paramref name="jitter" /> thousandths.</summary>
    internal static TimeSpan After(int attempt, TimeSpan delay, TimeSpan max, int jitter)
    {
        if (delay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        // Doubling stops at the cap; 2^30 is past any cap a TimeSpan holds from a positive delay of a tick or more.
        var doublings = Math.Clamp(attempt - 1, 0, 30);
        var ticks = Math.Min((double)delay.Ticks * (1L << doublings), max.Ticks);
        var moved = ticks * (1000 + Math.Clamp(jitter, -Jitter, Jitter)) / 1000;
        return TimeSpan.FromTicks((long)Math.Min(moved, max.Ticks));
    }
}
