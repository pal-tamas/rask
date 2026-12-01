using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server.Tests.App;

/// <summary>
///     <c>AddRask(timeZone: "Europe/Budapest")</c>: the clock on the app's wall, named once (#1290). Each test puts the
///     process-wide zone back, and nothing else in this assembly reads it.
/// </summary>
public sealed class AppTimeZoneLineTests
{
    [Fact]
    public void The_zone_named_in_the_line_is_the_wall_clock_s()
    {
        var services = new ServiceCollection();

        try
        {
            services.AddRask(timeZone: "Europe/Budapest");

            Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest").Id, Clock.Zone.Id);
        }
        finally
        {
            AmbientClock.ConfiguredZone = null;
        }
    }

    [Fact]
    public void A_zone_the_machine_does_not_know_fails_the_line_that_named_it()
    {
        var services = new ServiceCollection();

        var refusal = Assert.Throws<ArgumentException>(() => services.AddRask(timeZone: "Europe/Atlantis"));

        Assert.StartsWith("AddRask(timeZone: \"Europe/Atlantis\") names no time zone", refusal.Message, StringComparison.Ordinal);
        Assert.Null(AmbientClock.ConfiguredZone);
    }

    [Fact]
    public void Keeping_moments_as_the_wall_clock_is_chosen_beside_the_zone()
    {
        var services = new ServiceCollection();

        try
        {
            services.AddRask(timeZone: "Europe/Budapest", storedTimes: StoredTimes.Local);

            Assert.Equal(StoredTimes.Local, AmbientClock.ConfiguredStoredTimes);
        }
        finally
        {
            AmbientClock.ConfiguredStoredTimes = StoredTimes.Utc;
            AmbientClock.ConfiguredZone = null;
        }
    }

    [Fact]
    public void Keeping_moments_as_the_wall_clock_of_no_named_zone_fails_the_line()
    {
        var services = new ServiceCollection();

        var refusal = Assert.Throws<ArgumentException>(() => services.AddRask(storedTimes: StoredTimes.Local));

        Assert.StartsWith("AddRask(storedTimes: StoredTimes.Local) keeps moments as the wall clock", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("timeZone: \"Europe/Budapest\"", refusal.Message, StringComparison.Ordinal);
    }
}
