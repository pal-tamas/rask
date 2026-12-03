namespace Rask.Testing.Tests;

// Test.StoredTimes in a process whose app names no zone: this project references no Rask app and has no appsettings,
// so the zone a scope shows comes from the test alone — passed to it, or a clock the test already opened.
public sealed class TestStoredTimesTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");
    private static readonly TimeZoneInfo Tokyo = TimeZoneInfo.FindSystemTimeZoneById("Asia/Tokyo");
    private static readonly DateTimeOffset Monday9am = new(2026, 9, 21, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Keeping_the_wall_clock_with_no_zone_when_the_app_names_none_is_refused()
    {
        var keep = () => Test.StoredTimes(StoredTimes.Local);

        var refused = Assert.Throws<ArgumentException>(keep);

        Assert.Equal("zone", refused.ParamName);
    }

    [Fact]
    public void Keeping_the_wall_clock_of_a_zone_shows_that_zone_until_the_scope_is_disposed()
    {
        var before = Clock.Zone;

        var inside = ZoneInside(() => Test.StoredTimes(StoredTimes.Local, Budapest));

        Assert.Equal(Budapest.Id, inside.Id);
        Assert.Equal(before.Id, Clock.Zone.Id);
    }

    [Fact]
    public void Keeping_the_wall_clock_with_no_zone_takes_the_zone_a_test_clock_already_shows()
    {
        using var clock = Clock.Fake(at: Monday9am, zone: Budapest);

        var inside = ZoneInside(() => Test.StoredTimes(StoredTimes.Local));

        Assert.Equal(Budapest.Id, inside.Id);
        Assert.Equal(Budapest.Id, Clock.Zone.Id);
    }

    [Fact]
    public void Keeping_UTC_instants_needs_no_zone_and_leaves_the_zone_shown_alone()
    {
        var before = Clock.Zone;

        var inside = ZoneInside(() => Test.StoredTimes(StoredTimes.Utc));

        Assert.Equal(before.Id, inside.Id);
        Assert.Equal(before.Id, Clock.Zone.Id);
    }

    [Fact]
    public void Disposing_a_nested_scope_restores_the_zone_of_the_scope_around_it()
    {
        using var outer = Test.StoredTimes(StoredTimes.Local, Budapest);

        var inside = ZoneInside(() => Test.StoredTimes(StoredTimes.Utc, Tokyo));

        Assert.Equal(Tokyo.Id, inside.Id);
        Assert.Equal(Budapest.Id, Clock.Zone.Id);
    }

    // The zone the clock shows while the scope open() opens is open; the scope is disposed before it returns.
    private static TimeZoneInfo ZoneInside(Func<IDisposable> open)
    {
        using var scope = open();
        return Clock.Zone;
    }
}
