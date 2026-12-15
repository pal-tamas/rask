using System.ComponentModel;

namespace Rask;

/// <summary>
///     The time, as the app sees it: <c>Clock.Now</c>. The same clock <c>3.Days.Ago</c>, the cache's expiry, an
///     entity's audit stamps and a job's schedule read — so a test that freezes it with <c>Clock.Fake(at: …)</c>
///     moves all of them together.
/// </summary>
public static class Clock
{
    /// <summary>
    ///     Now, in UTC (offset zero) — the test's frozen time when one is in scope. Time is always UTC in Rask: local
    ///     time is for display (<c>Format.Moment</c>) and ingest (<c>FromLocal</c>) only, in <see cref="Zone" />.
    /// </summary>
    public static DateTimeOffset Now => AmbientClock.Now;

    /// <summary>Today, as the calendar of <see cref="Zone" /> shows it — the day <see cref="Now" /> falls on there.</summary>
    public static DateOnly Today => DateOnly.FromDateTime(AmbientClock.OnTheWall(AmbientClock.Now));

    /// <summary>
    ///     The zone people read time in — what <c>Format.Moment</c>, the <c>Ui</c> pickers, <see cref="Today" /> and a
    ///     moment's <c>Day</c> show it in: the one the app named — <c>"Rask": { "TimeZone": "Europe/Budapest" }</c>,
    ///     <c>AddRask(timeZone: …)</c>, <c>c.TimeZone</c> on a <c>RaskApp</c>, <c>UseTimeZone</c> in a browser app — else the
    ///     one zone of the app's home region (<c>RaskCulture.HomeRegion</c>: <c>"Cultures": [ "hu" ]</c> is Europe/Budapest),
    ///     else, for an app that names no language, UTC. Never the machine's, nor the browser's.
    /// </summary>
    public static TimeZoneInfo Zone => AmbientClock.Zone;

    /// <summary>
    ///     This clock as a <see cref="System.TimeProvider" />, for code that takes one — which is what the batteries
    ///     register, so their timestamps follow <see cref="Now" />.
    /// </summary>
    [EditorBrowsable(EditorBrowsableState.Never)]
    public static TimeProvider TimeProvider { get; } = new ClockTimeProvider();

    // Reads the ambient clock for the wall-clock time only. Elapsed-time measurement and timers stay on the
    // system clock, which is what they measure.
    private sealed class ClockTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => AmbientClock.Now;

        public override TimeZoneInfo LocalTimeZone => AmbientClock.Zone;
    }
}
