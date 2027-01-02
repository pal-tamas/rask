using System.ComponentModel;

namespace Rask;

/// <summary>
///     The time, for the whole app. A moment is kept in UTC and shown on the wall clock of the app's place; a day has no time and no
///     place. A test sets the clock.
/// </summary>
/// <remarks>
///     <list type="table">
///         <listheader><term>Write</term><description>It is</description></listheader>
///         <item><term><c>Clock.Now</c></term><description>this moment, in UTC</description></item>
///         <item><term><c>Clock.Today</c></term><description>today's date where the app is</description></item>
///         <item><term><c>Clock.Zone</c></term><description>where that is: the first of <c>Rask:Cultures</c> says it, or <c>c.TimeZone</c> in <c>app.Configure</c></description></item>
///         <item><term><c>Moment</c></term><description>when something happened, on an aggregate</description></item>
///         <item><term><c>Day</c></term><description>a date on an aggregate: a birthday, a due date</description></item>
///         <item><term><c>3.Days.Ago</c>, <c>2.Hours.FromNow</c></term><description>counted from <c>Clock.Now</c></description></item>
///     </list>
///     <para>
///         <c>Format.Moment</c> and <c>Format.Day</c> write them for the reader. In a query, <c>v.Arrived.Day == Clock.Today</c> is the
///         day on the app's wall clock.
///     </para>
///     <para><b>A time from outside</b></para>
///     <para>
///         A device or a file writes its own wall clock. Turn it into a moment where it comes in, with <c>FromLocal(time, zone)</c>.
///     </para>
///     <para><b>In the database</b></para>
///     <para>
///         <c>Rask:StoredTimes</c> says whether a moment's column holds <c>Utc</c> or the wall clock, <c>Local</c>, as <c>rask new</c> sets it.
///         The code is the same.
///     </para>
///     <para><b>The common mistake</b></para>
///     <para>
///         <c>DateTime.Now</c>. It is the server's clock and not the app's, and no test can set it.
///     </para>
/// </remarks>
/// <example>
///     <code><![CDATA[
/// public sealed partial record Arrival(DateTime Value) : Moment(Value, NotAfterNow: true);
///
/// public sealed partial class Visit : Aggregate<VisitId>
/// {
///     public Arrival Arrived { get; private set; }
///     public Day? Leaves { get; private set; }
///
///     public static Task<Visit> Create(CreateRequest r) => Create<Visit>(r);
/// }
///     ]]></code>
///     <para>Anywhere in the app:</para>
///     <code><![CDATA[
/// var today = await Visit.Where(v => v.Arrived.Day == Clock.Today).OrderBy(v => v.Arrived);
/// var lines = today.Select(v => Format.Moment(v.Arrived));
///
/// var atTheGate = Arrival.FromLocal(new DateTime(2030, 5, 2, 8, 30, 0), Clock.Zone);
///     ]]></code>
/// </example>
/// <page address="time" title="Time" group="Data" order="20" steps="none" members="Clock" search="Time in .NET: UTC moments, days, a test clock" />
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
