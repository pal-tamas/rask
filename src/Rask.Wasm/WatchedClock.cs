namespace Rask.Wasm;

/// <summary>The clock a page is prerendered by, counting who asks: a page that says what time it is, or says a time in the
/// reader's zone, says another in the browser.</summary>
internal sealed class WatchedClock(TimeProvider clock) : TimeProvider
{
    private int _asked;

    internal int Asked => Volatile.Read(ref _asked);

    public override TimeZoneInfo LocalTimeZone
    {
        get
        {
            Interlocked.Increment(ref _asked);
            return clock.LocalTimeZone;
        }
    }

    public override long TimestampFrequency => clock.TimestampFrequency;

    public override DateTimeOffset GetUtcNow()
    {
        Interlocked.Increment(ref _asked);
        return clock.GetUtcNow();
    }

    public override long GetTimestamp() => clock.GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => clock.CreateTimer(callback, state, dueTime, period);
}
