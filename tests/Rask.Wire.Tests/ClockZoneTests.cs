namespace Rask.Wire.Tests;

// One class, so its tests — two of which set the process-wide configured zone — never run beside each other.
public sealed class ClockZoneTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    [Fact]
    public void Now_stays_UTC_while_the_configured_zone_s_clocks_spring_an_hour_forward()
    {
        // Budapest moves from 02:00 CET to 03:00 CEST at 01:00 UTC on 29 March 2026.
        var clock = new ManualClock(new DateTimeOffset(2026, 3, 29, 0, 30, 0, TimeSpan.Zero));
        using var time = AmbientClock.Use(clock);
        AmbientClock.Configure("Europe/Budapest", "AddRask(timeZone: \"Europe/Budapest\")");

        try
        {
            var before = AmbientClock.OnTheWall(Clock.Now);
            clock.UtcNow = clock.UtcNow.AddHours(1);
            var after = AmbientClock.OnTheWall(Clock.Now);

            Assert.Equal(TimeSpan.Zero, Clock.Now.Offset);
            Assert.Equal(new DateTimeOffset(2026, 3, 29, 1, 30, 0, TimeSpan.Zero), Clock.Now);
            Assert.Equal(new DateTime(2026, 3, 29, 1, 30, 0), before);
            Assert.Equal(new DateTime(2026, 3, 29, 3, 30, 0), after);
            Assert.Equal(new DateOnly(2026, 3, 29), Clock.Today);
            Assert.Equal(Budapest.Id, Clock.Zone.Id);
        }
        finally
        {
            AmbientClock.ConfiguredZone = null;
        }
    }

    [Fact]
    public void Today_turns_at_the_zone_s_midnight_not_at_UTC_s()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 10, 24, 22, 30, 0, TimeSpan.Zero));
        using var time = AmbientClock.Use(clock);
        using var zone = AmbientClock.UseZone(Budapest);

        var sundayInBudapest = Clock.Today;
        clock.UtcNow = new DateTimeOffset(2026, 10, 25, 1, 30, 0, TimeSpan.Zero);
        var afterTheChange = AmbientClock.OnTheWall(Clock.Now);

        Assert.Equal(new DateOnly(2026, 10, 25), sundayInBudapest);
        Assert.Equal(new DateTime(2026, 10, 25, 2, 30, 0), afterTheChange);
    }

    [Fact]
    public void An_unspecified_DateTime_is_read_as_UTC_when_it_is_shown()
    {
        using var zone = AmbientClock.UseZone(Budapest);

        var shown = AmbientClock.OnTheWall(new DateTime(2026, 7, 1, 12, 0, 0, DateTimeKind.Unspecified));

        Assert.Equal(new DateTime(2026, 7, 1, 14, 0, 0), shown);
    }

    [Fact]
    public void Without_a_configured_zone_the_zone_is_the_time_provider_s_own_local_one()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.Zero)) { Zone = Budapest };
        using var time = AmbientClock.Use(clock);

        var shown = AmbientClock.OnTheWall(Clock.Now);

        Assert.Equal(new DateTime(2026, 7, 1, 14, 0, 0), shown);
        Assert.Equal(Budapest.Id, Clock.Zone.Id);
    }

    [Fact]
    public void With_no_zone_named_the_wall_clock_is_UTC_never_the_machine_s()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 7, 1, 12, 0, 0, TimeSpan.Zero));
        using var time = AmbientClock.Use(new MachineClock(clock));

        var zone = Clock.Zone;

        Assert.Same(TimeZoneInfo.Utc, zone);
        Assert.Null(AmbientClock.NamedZone);
    }

    [Fact]
    public void The_home_region_s_zone_stands_where_the_app_names_none_and_a_named_one_wins_over_it()
    {
        AmbientClock.UseHomeZone("Europe/Budapest", "The app's home region, HU,");

        try
        {
            var home = Clock.Zone.Id;
            AmbientClock.Configure("Europe/London", "AddRask(timeZone: \"Europe/London\")");
            var named = Clock.Zone.Id;

            Assert.Equal(Budapest.Id, home);
            Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/London").Id, named);
        }
        finally
        {
            AmbientClock.ConfiguredZone = null;
            AmbientClock.HomeZone = null;
        }
    }

    [Fact]
    public void A_home_zone_the_machine_does_not_know_is_refused_asking_for_tzdata()
    {
        var call = "The app's home region, HU,";

        var refusal = Assert.Throws<InvalidOperationException>(() => AmbientClock.UseHomeZone("Europe/Atlantis", call));

        Assert.StartsWith(call + " keeps the time zone \"Europe/Atlantis\", which this machine does not know", refusal.Message, StringComparison.Ordinal);
        Assert.Null(AmbientClock.HomeZone);
    }

    [Fact]
    public void A_zone_the_machine_does_not_know_is_refused_naming_the_call_that_named_it()
    {
        var call = "AddRask(timeZone: \"Europe/Atlantis\")";

        var refusal = Assert.Throws<ArgumentException>(() => AmbientClock.Configure("Europe/Atlantis", call));

        Assert.StartsWith(call + " names no time zone this machine knows.", refusal.Message, StringComparison.Ordinal);
        Assert.Null(AmbientClock.ConfiguredZone);
    }

    // The system clock as a test holds it: its own time, the machine's local zone — which the wall clock never takes.
    private sealed class MachineClock(TimeProvider time) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => time.GetUtcNow();

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Local;
    }
}
