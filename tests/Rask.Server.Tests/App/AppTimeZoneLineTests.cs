using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Rask.Server.Tests.App;

/// <summary>
///     <c>AddRask(timeZone: "Europe/Budapest")</c>: the clock on the app's wall, named once (#1290). Each test starts with
///     no zone named and puts the process-wide one back (<see cref="AppZoneScope" />).
/// </summary>
[Collection(AppZoneCollection.Name)]
public sealed class AppTimeZoneLineTests : AppZoneScope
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

    [Fact]
    public void An_AddRask_naming_nothing_reads_the_zone_and_how_moments_are_stored_from_the_host_s_configuration()
    {
        var services = new ServiceCollection().AddSingleton(Configuration("Europe/Budapest", "Local"));

        try
        {
            services.AddRask();

            Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest").Id, Clock.Zone.Id);
            Assert.Equal(StoredTimes.Local, AmbientClock.ConfiguredStoredTimes);
        }
        finally
        {
            AmbientClock.ConfiguredStoredTimes = StoredTimes.Utc;
            AmbientClock.ConfiguredZone = null;
        }
    }

    [Fact]
    public void The_zone_named_in_the_line_overrides_the_configuration_s()
    {
        var services = new ServiceCollection().AddSingleton(Configuration("Europe/London", null));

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
    public void A_configured_zone_the_machine_does_not_know_fails_naming_the_key()
    {
        var services = new ServiceCollection().AddSingleton(Configuration("Europe/Atlantis", null));

        var refusal = Assert.Throws<ArgumentException>(() => services.AddRask());

        Assert.StartsWith("Rask:TimeZone \"Europe/Atlantis\" names no time zone", refusal.Message, StringComparison.Ordinal);
        Assert.Null(AmbientClock.ConfiguredZone);
    }

    private static IConfiguration Configuration(string? zone, string? stored) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:TimeZone"] = zone, ["Rask:StoredTimes"] = stored })
            .Build();
}
