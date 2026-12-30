using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Rask.Core;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Server.Tests.Infrastructure;
using Rask.Values;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Server.Tests.Live;

/// <summary>
///     Two apps in one process, each in its own language: whatever a page, a handler or an endpoint of one writes, the
///     other's start changes nothing of it. An app that names no language is an English one.
/// </summary>
public sealed class HostLanguageTests
{
    private const string English = "en-US|en|Enter a number.";
    private const string Hungarian = "hu-HU|hu|Számot adjon meg.";

    // What code that names no culture writes in, and a sentence of the framework's.
    private static string Spoken() =>
        $"{CultureInfo.CurrentCulture.Name}|{CultureInfo.CurrentUICulture.Name}|{RaskStrings.Get(RaskString.ValidationNumber, "Enter a number.")}";

    [Fact]
    public async Task An_open_page_stays_in_its_apps_language_when_a_host_of_another_starts_beside_it()
    {
        using var host = RaskTestHost.Create<SpeakingPage>(diffMode: LiveDiffMode.DisabledFull);
        var page = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, TestContext.Current.CancellationToken);
        await ws.SendJsonAsync(new { type = "hello", session = MarkupAssert.SessionId(page) }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, MarkupAssert.SessionId(page));

        using var beside = RaskTestHost.Create<SpeakingPage>(culture: Culture.Hu);
        await ws.SendJsonAsync(new { id = MarkupAssert.FirstHandlerId(page) }, ct: TestContext.Current.CancellationToken);
        using var frame = JsonDocument.Parse(await ws.ReceiveTextAsync());

        Assert.Contains($"drawn {English}, pressed </p>", page, StringComparison.Ordinal);
        Assert.Contains($"drawn {English}, pressed {English}</p>", frame.RootElement.GetProperty("html").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_and_an_endpoint_opened_after_another_hosts_start_are_in_their_own_apps_language()
    {
        using var english = RaskTestHost.Create<SpeakingPage>(configureMiddleware: Endpoint);
        using var hungarian = RaskTestHost.Create<SpeakingPage>(configureMiddleware: Endpoint, culture: Culture.Hu);
        using var alsoEnglish = RaskTestHost.Create<SpeakingPage>(configureMiddleware: Endpoint);

        var pages = new List<string>();
        var answers = new List<string>();
        foreach (var host in new[] { english, hungarian, alsoEnglish })
        {
            pages.Add(System.Net.WebUtility.HtmlDecode(await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken)));
            answers.Add(await host.Http.GetStringAsync("/spoken", TestContext.Current.CancellationToken));
        }

        Assert.Contains($"drawn {English}", pages[0], StringComparison.Ordinal);
        Assert.Contains($"drawn {Hungarian}", pages[1], StringComparison.Ordinal);
        Assert.Contains($"drawn {English}", pages[2], StringComparison.Ordinal);
        Assert.Equal([English, Hungarian, English], answers);
    }

    private static void Endpoint(IApplicationBuilder app) =>
        app.Map("/spoken", static branch => branch.Run(static context => context.Response.WriteAsync(Spoken())));

    private sealed class SpeakingPage : Component
    {
        private string _pressed = "";

        protected override Component Render() =>
            Div[P[$"drawn {Spoken()}, pressed {_pressed}"], Button.OnClick(() => _pressed = Spoken())["Press"]];
    }
}
