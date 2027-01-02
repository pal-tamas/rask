namespace Rask.Testing;

/// <summary><c>Clock.Fake(at: …)</c> — declared here so it exists only where Rask.Testing is referenced.</summary>
public static class ClockFakes
{
    extension(Clock)
    {
        /// <summary>
        ///     Freezes the app's clock at <paramref name="at" /> for this test until the returned clock is disposed:
        ///     <c>using var clock = Clock.Fake(at: monday9am);</c>. <c>Clock.Now</c>, <c>3.Days.Ago</c>, cache expiry and
        ///     audit stamps all read it; move it on with <c>clock.Advance(2.Hours)</c>.
        /// </summary>
        /// <remarks>
        ///     Scoped to the test's own flow, so tests running in parallel never see each other's time. With a
        ///     <paramref name="zone" />, <c>Clock.Zone</c> is that one too — where <c>Format.Moment</c>, the <c>Ui</c> pickers,
        ///     <c>Clock.Today</c> and a moment's <c>Day</c> show the (always UTC) time: <c>Clock.Fake(at, zone: budapest)</c>.
        /// </remarks>
        public static ClockFake Fake(DateTimeOffset at, TimeZoneInfo? zone = null) => new(at, zone);
    }
}
