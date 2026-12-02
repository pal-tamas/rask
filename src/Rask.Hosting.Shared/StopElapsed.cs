namespace Rask.Hosting.Shared;

/// <summary>
///     How long something a stopping host waits for has run, as its log line says it — <c>3m12s</c>, <c>4s</c>,
///     <c>1h5m</c>. <c>rask deploy</c> reads those lines off the container's log (Rask.Cli's <c>StopProgress</c>), so the
///     jobs and the <c>[Uninterruptible]</c> calls say it alike.
/// </summary>
internal static class StopElapsed
{
    /// <summary>The span in its two largest units.</summary>
    public static string Compact(TimeSpan elapsed)
    {
        if (elapsed.TotalHours >= 1)
        {
            return $"{(int)elapsed.TotalHours}h{elapsed.Minutes}m";
        }

        return elapsed.TotalMinutes >= 1 ? $"{elapsed.Minutes}m{elapsed.Seconds}s" : $"{elapsed.Seconds}s";
    }
}
