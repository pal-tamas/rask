using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Rask.Core;
using Rask.Core.Globalization;
using Rask.Server.Tests.Infrastructure;
using Rask.Values;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Server.Tests.App;

/// <summary>
///     One declaration drives the app's data defaults: <c>"Rask": { "Cultures": [ "hu", "en" ] }</c> makes the app's home
///     region HU (<see cref="RaskCulture.HomeRegion" />), and with no <c>"TimeZone"</c> named its wall clock Budapest's —
///     never the machine's. A region of several zones asks for one as the host starts.
/// </summary>
[Collection(AppZoneCollection.Name)]
public sealed class AppHomeZoneTests : AppZoneScope
{
    private static readonly string Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest").Id;

    private static readonly string London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London").Id;

    [Fact]
    public void An_app_that_names_hu_first_and_no_zone_runs_on_Budapest_s_wall_clock()
    {
        var services = new ServiceCollection().AddSingleton(Configuration(("Rask:Cultures:0", "hu"), ("Rask:Cultures:1", "en")));

        services.AddRask();

        Assert.Equal(Budapest, Clock.Zone.Id);
    }

    [Fact]
    public void A_bare_language_s_likely_region_keeps_its_primary_zone()
    {
        var services = new ServiceCollection();

        services.AddRask(culture: Culture.De);

        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin").Id, Clock.Zone.Id);
    }

    [Fact]
    public void A_raskapp_naming_hu_runs_on_Budapest_s_wall_clock()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Cultures.Add(Culture.Hu));

        _ = app.Build<MinimalApp>();

        Assert.Equal(Budapest, Clock.Zone.Id);
    }

    [Fact]
    public void English_first_with_no_zone_named_fails_the_start_asking_for_TimeZone()
    {
        var services = new ServiceCollection().AddSingleton(Configuration(("Rask:Cultures:0", "en"), ("Rask:Cultures:1", "hu")));

        var refused = Assert.Throws<InvalidOperationException>(() => services.AddRask());

        Assert.StartsWith("The app's home region is US (Rask:Cultures starts with \"en\"), which keeps ", refused.Message, StringComparison.Ordinal);
        Assert.Contains("America/New_York", refused.Message, StringComparison.Ordinal);
        Assert.Contains("\"TimeZone\"", refused.Message, StringComparison.Ordinal);
        Assert.Null(AmbientClock.AppZone);
    }

    [Fact]
    public void A_raskapp_naming_a_region_of_several_zones_fails_its_build()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Cultures.Add(Culture.PtBR));

        var refused = Assert.Throws<InvalidOperationException>(() => app.Build<MinimalApp>());

        Assert.Contains("home region is BR", refused.Message, StringComparison.Ordinal);
        Assert.Contains("America/Sao_Paulo", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_zone_named_in_the_line_wins_over_the_home_region_s()
    {
        var services = new ServiceCollection();

        services.AddRask(culture: Culture.Hu, timeZone: "Europe/London");

        Assert.Equal(London, Clock.Zone.Id);
        Assert.Null(AmbientClock.HomeZone);
    }

    [Fact]
    public void A_zone_named_in_appsettings_wins_over_the_home_region_s_and_lets_english_start()
    {
        var services = new ServiceCollection().AddSingleton(Configuration(("Rask:Cultures:0", "en"), ("Rask:TimeZone", "America/Chicago")));

        services.AddRask();

        Assert.Equal(TimeZoneInfo.FindSystemTimeZoneById("America/Chicago").Id, Clock.Zone.Id);
    }

    [Fact]
    public void A_raskapp_s_own_zone_wins_over_the_home_region_s()
    {
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c =>
        {
            c.Cultures.Add(Culture.En);
            c.TimeZone = "Europe/London";
        });

        _ = app.Build<MinimalApp>();

        Assert.Equal(London, Clock.Zone.Id);
    }

    [Fact]
    public void Keeping_moments_as_the_wall_clock_needs_no_zone_where_the_home_region_keeps_one()
    {
        var services = new ServiceCollection().AddSingleton(Configuration(("Rask:Cultures:0", "hu"), ("Rask:StoredTimes", "Local")));

        services.AddRask();

        Assert.Equal(StoredTimes.Local, AmbientClock.ConfiguredStoredTimes);
        Assert.Equal(Budapest, AmbientClock.NamedZone?.Id);
    }

    [Fact]
    public void An_app_that_names_no_language_runs_on_UTC_never_the_machine_s_zone()
    {
        var services = new ServiceCollection();

        services.AddRask();

        Assert.Null(AmbientClock.AppZone);
        Assert.Equal(TimeZoneInfo.Utc.Id, Clock.Zone.Id);
    }

    [Fact]
    public void A_tag_CLDR_has_no_culture_of_in_appsettings_stops_the_start_naming_its_index_and_value()
    {
        var services = new ServiceCollection().AddSingleton(Configuration(("Rask:Cultures:0", "en"), ("Rask:Cultures:1", "xx")));

        var refused = Assert.Throws<InvalidOperationException>(() => services.AddRask(timeZone: "Europe/Budapest"));

        Assert.StartsWith("Rask:Cultures:1 is \"xx\", which is no culture Unicode CLDR has data for", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_home_region_stays_the_app_s_inside_a_request_rendered_in_another_language()
    {
        using var host = RaskTestHost.Create<HomePage>(configureCulture: c =>
        {
            c.SupportedCultures.Add(Culture.Hu);
            c.SupportedCultures.Add(Culture.En);
        }, timeZone: null);
        host.Http.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));

        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        Country home;
        using (Ambient.Enter(host.Services))
        {
            home = RaskCulture.HomeRegion;
        }

        Assert.Contains("lang=\"en\"", html, StringComparison.Ordinal);
        Assert.Contains("<p>en|HU|Europe/Budapest</p>", html, StringComparison.Ordinal);
        Assert.Equal(Country.HU, home);
    }

    [Fact]
    public void The_app_s_configureCulture_runs_once_and_its_result_is_both_the_options_and_the_home_region()
    {
        var calls = 0;
        var services = new ServiceCollection().AddSingleton(Configuration(("Rask:Cultures:0", "en")));

        services.AddRask(configureCulture: c =>
        {
            calls++;
            c.SupportedCultures.Add(Culture.Hu);
            c.DefaultCulture = Culture.Hu;
        });
        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<RaskCultureOptions>();
        _ = provider.GetRequiredService<IOptions<RaskCultureOptions>>().Value;

        Assert.Equal(1, calls);
        Assert.Equal("en,hu", string.Join(",", options.SupportedCultures));
        Assert.Equal(Budapest, Clock.Zone.Id);
    }

    [Fact]
    public async Task A_started_host_runs_the_app_s_configureCulture_once()
    {
        var calls = 0;
        using var host = RaskTestHost.Create<HomePage>(configureCulture: c =>
        {
            calls++;
            c.SupportedCultures.Add(Culture.Hu);
        }, timeZone: null);

        _ = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(1, calls);
    }

    [Fact]
    public void A_configuration_only_a_factory_gives_is_read_as_the_culture_options_are_first_asked_for()
    {
        var services = new ServiceCollection().AddSingleton<IConfiguration>(_ => Configuration(("Rask:Cultures:0", "hu")));
        services.AddRask();
        var before = AmbientClock.HomeZone;

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<RaskCultureOptions>();

        Assert.Null(before);
        Assert.Equal("hu", string.Join(",", options.SupportedCultures));
        Assert.Equal(Budapest, Clock.Zone.Id);
    }

    private static IConfiguration Configuration(params (string Key, string Value)[] settings) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(settings.Select(static s => new KeyValuePair<string, string?>(s.Key, s.Value)))
            .Build();

    private sealed class HomePage : Component
    {
        protected override Component Render() =>
            Div[P[$"{RaskCulture.CurrentUI.Name}|{RaskCulture.HomeRegion.Code}|{Clock.Zone.Id}"]];
    }
}
