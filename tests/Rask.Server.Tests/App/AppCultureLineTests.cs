using System.Globalization;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Forms;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;
using Rask.Server.Tests.WebSockets;
using Rask.Values;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Server.Tests.App;

/// <summary>
///     <c>AddRask(culture: Culture.Hu)</c>: the one line a single-language app writes (#1289), and the same answer a
///     <see cref="RaskApp" /> gives for <c>c.Cultures.Add(Culture.Hu)</c>.
/// </summary>
[Collection(RaskAppCollection.Name)]
public sealed class AppCultureLineTests
{
    [Fact]
    public async Task The_culture_named_in_the_line_is_the_request_culture_whatever_the_browser_asks_for()
    {
        using var host = RaskTestHost.Create<LanguagePage>(culture: Culture.Hu);
        host.Http.DefaultRequestHeaders.AcceptLanguage.Add(new StringWithQualityHeaderValue("en"));

        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("lang=\"hu\"", html, StringComparison.Ordinal);
        // Values are written as the language's country writes them, the text in the language itself (#1305).
        Assert.Contains("<p>hu-HU|hu</p>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_host_s_culture_is_the_process_s_default_and_the_next_host_leaves_it()
    {
        var before = (AppLanguage.Started, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);
        AppLanguage.Started = null;
        try
        {
            using var host = RaskTestHost.Create<LanguagePage>(culture: Culture.Hu);
            using var beside = RaskTestHost.Create<LanguagePage>(culture: Culture.De);

            string[] names = ["Zsolt", "Csaba", "Cukor", "Ödön", "Olga"];
            var ordered = names.Order(TextOrder.App).ToArray();
            var onAThreadOfItsOwn = "";
            var thread = new Thread(() => onAThreadOfItsOwn = $"{CultureInfo.CurrentCulture.Name}|{CultureInfo.CurrentUICulture.Name}");
            thread.UnsafeStart();
            thread.Join();

            Assert.Equal("hu-HU|hu", onAThreadOfItsOwn);
            Assert.Equal("hu", RaskCulture.App.Name);
            Assert.Equal("hu-HU", CultureInfo.DefaultThreadCurrentCulture?.Name);
            Assert.Equal("hu", CultureInfo.DefaultThreadCurrentUICulture?.Name);
            Assert.Equal(["Cukor", "Csaba", "Olga", "Ödön", "Zsolt"], ordered);
        }
        finally
        {
            RaskCulture.UseApp(null);
            (AppLanguage.Started, CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = before;
        }
    }

    [Fact]
    public async Task A_forms_validation_message_comes_out_of_the_hungarian_catalog_under_the_line()
    {
        // The app ships the kit, whose catalog carries the Hungarian: loading it is what referencing Rask.Old does.
        RuntimeHelpers.RunModuleConstructor(typeof(UiButton).Module.ModuleHandle);
        using var host = RaskTestHost.Create<EditYardApp>(diffMode: LiveDiffMode.DisabledFull, culture: Culture.Hu);
        var (page, ws) = await UnreadValueSubmitTests.OpenAsync(host);
        await using var connection = ws;

        await ws.SendJsonAsync(new
        {
            type = "batch",
            events = new[] { UnreadValueSubmitTests.Change(page, "weight", "6500.5"), UnreadValueSubmitTests.Submit(page, seq: 1) },
        });
        var html = await UnreadValueSubmitTests.ReadUntilAckAsync(ws);

        // As it is written into the page: the HTML encoder escapes the accented letters.
        Assert.Contains(System.Text.Encodings.Web.HtmlEncoder.Default.Encode("Egész számot adjon meg."), html, StringComparison.Ordinal);
        Assert.DoesNotContain("Enter a whole number.", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_AddRask_naming_nothing_takes_the_app_s_language_from_the_host_s_configuration()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:Cultures:0"] = "hu", ["Rask:Cultures:1"] = "en" })
            .Build();

        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddRask().BuildServiceProvider();

        Assert.Equal("hu", AppLanguage.Of(services));
    }

    [Fact]
    public void The_language_named_in_the_line_overrides_the_configuration_s()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:Cultures:0"] = "en" })
            .Build();

        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).AddRask(culture: Culture.Hu).BuildServiceProvider();

        Assert.Equal("hu", AppLanguage.Of(services));
    }

    [Fact]
    public void The_line_and_a_raskapp_naming_the_same_culture_end_with_the_same_options()
    {
        using var hand = new ServiceCollection().AddRask(culture: Culture.Hu).BuildServiceProvider();
        var app = RaskApp.Create([], b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        app.Configure(c => c.Cultures.Add(Culture.Hu));

        var byHand = hand.GetRequiredService<RaskCultureOptions>();
        var byApp = app.Build<MinimalApp>().Services.GetRequiredService<RaskCultureOptions>();

        Assert.Equal([Culture.Hu], byHand.SupportedCultures);
        Assert.Equal(Culture.Hu, byHand.DefaultCulture);
        Assert.Equal(byHand.SupportedCultures, byApp.SupportedCultures);
        Assert.Equal(byHand.DefaultCulture, byApp.DefaultCulture);
    }

    [Fact]
    public void A_language_added_alongside_the_line_joins_it_and_the_line_stays_the_default()
    {
        using var services = new ServiceCollection()
            .AddRask(configureCulture: c => c.SupportedCultures.Add(Culture.En), culture: Culture.Hu)
            .BuildServiceProvider();

        var options = services.GetRequiredService<RaskCultureOptions>();

        Assert.Equal([Culture.Hu, Culture.En], options.SupportedCultures);
        Assert.Equal(Culture.Hu, options.DefaultCulture);
    }

    [Fact]
    public void Two_hosts_naming_two_cultures_each_keep_their_own_language_and_home_region()
    {
        using var hungarian = new ServiceCollection().AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest").BuildServiceProvider();
        using var german = new ServiceCollection().AddRask(culture: Culture.De, timeZone: "Europe/Berlin").BuildServiceProvider();

        (string, Country, string) inHungarian, inGerman;
        using (Ambient.Enter(hungarian))
        {
            inHungarian = (RaskCulture.App.Name, RaskCulture.HomeRegion, TaxNumberForms.HomeRegion());
        }

        using (Ambient.Enter(german))
        {
            inGerman = (RaskCulture.App.Name, RaskCulture.HomeRegion, TaxNumberForms.HomeRegion());
        }

        Assert.Equal(("hu", Country.HU, "HU"), inHungarian);
        Assert.Equal(("de", Country.DE, "DE"), inGerman);
    }

    [Fact]
    public void A_culture_only_the_configuration_names_and_no_code_carries_stops_the_start_naming_where_to_name_it()
    {
        // Georgian: nothing in this assembly names Culture.Ka, and its project embeds no CLDR language of its own.
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Rask:Cultures:0"] = "hu", ["Rask:Cultures:1"] = "ka" })
            .Build();
        var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration);

        var refused = Assert.Throws<InvalidOperationException>(() => services.AddRask(timeZone: "Europe/Budapest"));

        Assert.Equal(
            "The app supports \"ka\", but carries no CLDR data for it — its country and currency names, lists and relative "
            + "times would be bare codes. Name it in code (Culture.Ka), in Rask:Cultures, or in <RaskCldrLanguages>.",
            refused.Message);
    }

    [Fact]
    public void A_culture_named_in_code_carries_its_country_and_currency_names()
    {
        using var services = new ServiceCollection().AddRask(culture: Culture.Hu, timeZone: "Europe/Budapest").BuildServiceProvider();

        var names = (Country.AT.DisplayName(Culture.Hu.Info), Currency.EUR.Symbol(Culture.Hu.Info));

        Assert.Equal(("Ausztria", "€"), names);
    }

    private sealed class LanguagePage : Component
    {
        protected override Component Render() => Div[P[$"{Culture.Tag}|{UICulture.Tag}"]];
    }
}
