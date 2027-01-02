using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Live;

/// <summary>A page whose session is gone is rebuilt for the reader it was drawn for and for nobody else: what the app kept in it, a draft, is theirs.</summary>
[Collection("DiagnosticsSink")]
public sealed class ResumeByAnotherReaderTests
{
    private const string Draft = "a draft of theirs";

    /// <summary>Who the browser is at the moment; the two people of a test share it, as they would one machine.</summary>
    private sealed class Browser
    {
        public string Who { get; set; } = "nobody";
    }

    private sealed class DraftApp(IPersistentState state, RouteState route, IUserProvider user) : Component
    {
        protected override Component? Render()
        {
            state.TryGet<string>("draft", out var draft);
            return [Markup.Div[$"draft: {draft}"], Markup.Div[$"at: {route.Path}"], Markup.Div[$"reader: {user.Current.FindFirst(ClaimTypes.Email)?.Value ?? "nobody"}"]];
        }
    }

    public static TheoryData<string, string, bool, LiveTransportKind> Readers()
    {
        var all = new TheoryData<string, string, bool, LiveTransportKind>();
        foreach (var transport in new[] { LiveTransportKind.WebSocket, LiveTransportKind.Http })
        {
            all.Add("ada", "ada", true, transport);
            all.Add("nobody", "nobody", true, transport);
            all.Add("ada", "nobody", false, transport); // signed out on this browser, and the old page comes back
            all.Add("nobody", "ada", false, transport);
            all.Add("ada", "grace", false, transport); // and somebody else signed in on it
            all.Add("no-id-1", "no-id-1", true, transport);
            all.Add("no-id-1", "no-id-1 with a new token", true, transport);
            all.Add("no-id-1 as admin", "no-id-1", false, transport); // the role was taken away meanwhile
            all.Add("no-id-1", "no-id-2", false, transport);
            all.Add("no-id-1", "nobody", false, transport);
            all.Add("nobody", "no-id-1", false, transport);
            all.Add("ada", "no-id-1", false, transport);
            all.Add("no-id-1", "ada", false, transport);
        }

        return all;
    }

    [Theory]
    [MemberData(nameof(Readers))]
    public async Task A_lost_page_comes_back_to_its_own_reader_only(string drawnFor, string comesBack, bool isTheirs, LiveTransportKind transport)
    {
        using var host = RaskTestHost.Create<DraftApp>(
            static services => services.AddSingleton<Browser>(),
            static app => app.Use(static (context, next) =>
            {
                context.User = Reader(context.RequestServices.GetRequiredService<Browser>().Who);
                return next();
            }));
        var browser = host.Server.Services.GetRequiredService<Browser>();
        browser.Who = drawnFor;
        var shell = await host.Http.GetStringAsync("/letters/7?to=mother", TestContext.Current.CancellationToken);
        var sessionId = Attribute(shell, "data-rask-root");
        string record;
        using (var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None))
        {
            // As a browser connects: with the record its first page carries.
            await ws.SendJsonAsync(new { type = "hello", session = sessionId, resume = Attribute(shell, "data-rask-resume") }, ct: TestContext.Current.CancellationToken);
            await WaitFor.True(() => host.Store.ConnectedCount == 1);
            if (host.Store.Peek(sessionId) is not { HasOpenTransport: true })
            {
                // Not handed the session they opened, but a page built anew from that record: what a reader without an id got.
                sessionId = Attribute(Field(await ws.ReceiveUntilAsync(static f => Field(f, "html") is not null, "a page built anew"), "html")!, "data-rask-root");
            }

            var session = host.Store.Get(sessionId)!;
            session.Services.GetRequiredService<IPersistentState>().Persist("draft", Draft);
            await session.View.Redraw();
            record = Field(await ws.ReceiveUntilAsync(static f => Field(f, "resume") is not null, "a record"), "resume")!;
        }

        await host.Store.RemoveAsync(sessionId);
        browser.Who = comesBack;
        var log = new ConcurrentQueue<string>();
        using var capture = RaskDiagnostics.Capture(said => log.Enqueue(said.Message + said.Exception));
        await using var again = await LiveTestConnection.OpenAsync(host, transport, sessionId, record);
        var said = await again.ReceiveUntilAsync(static f => Field(f, "html") is not null || string.Equals(Field(f, "status"), "unknown", StringComparison.Ordinal), "the page, or that it is unknown");

        var page = Field(said, "html") ?? "";
        Assert.Equal((isTheirs, isTheirs), (page.Contains(Draft, StringComparison.Ordinal), page.Contains("/letters/7", StringComparison.Ordinal)));
        Assert.DoesNotContain(log, static line => line.Contains(Draft, StringComparison.Ordinal) || line.Contains("/letters/7", StringComparison.Ordinal));
    }

    // Two people whose sign-ins say the same, a role and nothing more, can't be told apart: what the first one's page holds in memory is given to neither.
    [Theory]
    [MemberData(nameof(LiveTestConnection.Transports), MemberType = typeof(LiveTestConnection))]
    public async Task A_live_page_of_a_reader_without_an_id_is_handed_to_nobody(LiveTransportKind transport)
    {
        using var host = RaskTestHost.Create<DraftApp>(configureMiddleware: static app => app.Use(static (context, next) =>
        {
            context.User = Reader("no-id-1");
            return next();
        }));
        var sessionId = Attribute(await host.Http.GetStringAsync("/letters/7", TestContext.Current.CancellationToken), "data-rask-root");

        await using var asks = await LiveTestConnection.OpenAsync(host, transport, sessionId);

        var said = await asks.ReceiveUntilAsync(static f => Field(f, "status") is not null, "that there is no such page");
        Assert.Equal("unknown", Field(said, "status"));
        Assert.Equal(0, host.Store.ConnectedCount);
        Assert.NotNull(host.Store.Peek(sessionId));
    }

    // no-id-1 and no-id-2 are two people whose sign-in says an e-mail address, a role it may be, and neither an id nor a name. A new token says another time.
    private static ClaimsPrincipal Reader(string who) => who switch
    {
        "nobody" => new(new ClaimsIdentity()),
        _ when who.StartsWith("no-id", StringComparison.Ordinal) => new(new ClaimsIdentity(
            [
                new Claim("exp", who.EndsWith("new token", StringComparison.Ordinal) ? "9999999999" : "9999999998"),
                new Claim(ClaimTypes.Email, who[..7]),
                .. who.EndsWith("admin", StringComparison.Ordinal) ? [new Claim(ClaimTypes.Role, "admin")] : Array.Empty<Claim>(),
            ],
            "test")),
        _ => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, who), new Claim(ClaimTypes.Email, who)], "test")),
    };

    private static string Attribute(string html, string name)
    {
        var start = html.IndexOf(name + "=\"", StringComparison.Ordinal) + name.Length + 2;
        return html[start..html.IndexOf('"', start)];
    }

    private static string? Field(string frame, string name)
    {
        using var doc = JsonDocument.Parse(frame);
        return doc.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
