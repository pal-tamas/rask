using Rask.Core.Globalization;
using Rask.Values;

namespace Rask.Wasm.Tests.Globalization;

// A browser app's wall clock is the server's rule, never the browser's zone: UseTimeZone, else "TimeZone" as the build
// baked it, else the one zone of the app's home region (the first of its languages: "hu" is Budapest). A region of several
// zones with none named fails as the host is built (its build fails first, where the settings file names the languages).
[Collection("RaskPrerenderEnvironment")]
public sealed class AppZoneTests : IDisposable
{
    private readonly TimeZoneInfo? _configured = AmbientClock.ConfiguredZone;
    private readonly TimeZoneInfo? _home = AmbientClock.HomeZone;

    public AppZoneTests()
    {
        AmbientClock.ConfiguredZone = null;
        AmbientClock.HomeZone = null;
        RaskCulture.ResetForTests();
    }

    public void Dispose()
    {
        AmbientClock.ConfiguredZone = _configured;
        AmbientClock.HomeZone = _home;
        RaskCulture.ResetForTests();
    }

    [Fact]
    public void An_app_that_names_hu_runs_on_Budapest_s_wall_clock_not_the_browser_s()
    {
        var host = WasmHostBuilder.CreateDefault().UseCulture(c => c.SupportedCultures.Add("hu"));

        using var services = host.BuildServices();

        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest").Id, Clock.Zone.Id);
        Assert.Equal(Country.HU, RaskCulture.HomeRegion);
    }

    [Fact]
    public void English_first_with_no_zone_named_fails_as_the_host_is_built()
    {
        var host = WasmHostBuilder.CreateDefault().UseCulture(c =>
        {
            c.SupportedCultures.Add("en");
            c.SupportedCultures.Add("hu");
        });

        var refused = Assert.Throws<InvalidOperationException>(() => host.BuildServices());

        Assert.StartsWith("The app's home region is US", refused.Message, StringComparison.Ordinal);
        Assert.Contains("\"TimeZone\"", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_zone_named_with_UseTimeZone_wins_over_the_home_region_s()
    {
        var host = WasmHostBuilder.CreateDefault()
            .UseCulture(c => c.SupportedCultures.Add("en"))
            .UseTimeZone("Europe/London");

        using var services = host.BuildServices();

        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/London").Id, Clock.Zone.Id);
        Assert.Null(AmbientClock.HomeZone);
    }

    [Fact]
    public void An_app_that_names_no_language_runs_on_UTC_not_the_browser_s_zone()
    {
        var host = WasmHostBuilder.CreateDefault();

        using var services = host.BuildServices();

        Assert.Null(AmbientClock.AppZone);
        Assert.Equal(TimeZoneInfo.Utc.Id, Clock.Zone.Id);
    }
}
