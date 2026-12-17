using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.App;

/// <summary>
///     A class of the app's own that a page or a component asks for in its constructor is registered by the build
///     (AppServiceRegistry), so the host resolves it with nothing in <c>Program.cs</c> — on the first <c>GET</c> and over
///     the socket — scoped to the live session, and a registration the app writes itself wins.
/// </summary>
/// <remarks>
///     <see cref="RaskTestHost" /> is a hand-wired host with no <c>AddRaskEvents</c>, so these run with the CQRS battery
///     off too: the registration rides on Rask.Core alone.
/// </remarks>
public sealed class AppServicesTests
{
    [Fact]
    public async Task A_page_gets_its_own_class_and_what_that_asks_for_with_nothing_registered()
    {
        using var host = RaskTestHost.Create<AutoServicesApp>();

        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("page=auto:", html, StringComparison.Ordinal);
        Assert.Matches("clock=[0-9a-f]{32}", html);
    }

    [Fact]
    public async Task A_page_and_its_component_share_one_instance_and_another_session_gets_its_own()
    {
        using var host = RaskTestHost.Create<AutoServicesApp>();

        var first = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        var second = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Equal(Id(first, "page=auto:"), Id(first, "badge="));
        Assert.NotEqual(Id(first, "page=auto:"), Id(second, "page=auto:"));
    }

    [Fact]
    public async Task The_socket_renders_with_the_instance_the_first_GET_was_built_with()
    {
        using var host = RaskTestHost.Create<AutoServicesApp>();
        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        using var ws = await AttachAsync(host, html);

        await ws.SendJsonAsync(new { id = Handler(html, "again") }, ct: TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(static f => f.Contains("seen=1:", StringComparison.Ordinal), "the click re-renders");

        Assert.Contains("seen=1:" + Id(html, "page=auto:"), frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_registration_written_after_the_builder_s_AddRask_wins_and_is_the_only_one()
    {
        var own = new AutoTally(new AutoClock()) { Name = "own" };
        using var host = RaskTestHost.Create<AutoServicesApp>(services => services.AddSingleton(own));

        var first = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        var second = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("page=own:" + own.Id.ToString("N"), first, StringComparison.Ordinal);
        Assert.Contains("page=own:" + own.Id.ToString("N"), second, StringComparison.Ordinal);
        Assert.Same(own, Assert.Single(host.Services.GetServices<AutoTally>()));
    }

    [Fact]
    public async Task A_Development_host_validates_the_app_s_own_classes_and_serves_the_page()
    {
        using var host = RaskTestHost.Create<AutoServicesApp>(environment: "Development");

        var html = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("page=auto:", html, StringComparison.Ordinal);
    }

    // The service collection's AddRask, which RASK372 moves to the builder: it registers at the call, so a class the app
    // registers after it wins a single resolve but sits beside a second registration.
    [Fact]
    public async Task The_service_collection_s_AddRask_registers_at_the_call()
    {
        var own = new AutoTally(new AutoClock()) { Name = "own" };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
#pragma warning disable RASK372 // the old form, pinned on purpose
        builder.Services.AddRask();
#pragma warning restore RASK372
        builder.Services.AddSingleton(own);
        await using var app = builder.Build();

        var all = app.Services.GetServices<AutoTally>().ToList();

        Assert.Same(own, app.Services.GetRequiredService<AutoTally>());
        Assert.Equal(2, all.Count);
    }

    [Fact]
    public async Task A_registration_written_before_AddRask_wins_and_is_the_only_one()
    {
        var own = new AutoTally(new AutoClock()) { Name = "own" };
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton(own);
        builder.AddRask();
        await using var app = builder.Build();
        app.UseRouting();
        app.UseWebSockets();
        app.MapRask<AutoServicesApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);

        var html = await app.GetTestClient().GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Contains("page=own:" + own.Id.ToString("N"), html, StringComparison.Ordinal);
        Assert.Same(own, Assert.Single(app.Services.GetServices<AutoTally>()));
    }

    [Fact]
    public void Each_class_is_registered_once_and_scoped()
    {
        var services = new ServiceCollection();

        services.AddRask();

        var tally = Assert.Single(services, static d => d.ServiceType == typeof(AutoTally));
        Assert.Equal(ServiceLifetime.Scoped, tally.Lifetime);
        Assert.Equal(typeof(AutoTally), tally.ImplementationType);
        Assert.Single(services, static d => d.ServiceType == typeof(AutoClock) && d.Lifetime == ServiceLifetime.Scoped);
    }

    private static string Id(string html, string prefix) =>
        Regex.Match(html, Regex.Escape(prefix) + "([0-9a-f]{32})").Groups[1].Value is { Length: 32 } id
            ? id
            : throw new InvalidOperationException($"No '{prefix}' in:\n{html}");

    private static string Handler(string html, string button) =>
        Regex.Match(html, "<button[^>]*data-rask-on-click=\"(h\\d+)\"[^>]*>" + button).Groups[1].Value;

    private static async Task<WebSocket> AttachAsync(RaskTestHost host, string html)
    {
        var sessionId = MarkupAssert.SessionId(html);
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        await ws.SettledAsync();
        return ws;
    }
}

/// <summary>The same through <see cref="RaskApp" />, whose <c>Program.cs</c> registers before the batteries are wired.</summary>
[Collection(RaskAppCollection.Name)]
public sealed class RaskAppServicesTests
{
    [Fact]
    public async Task A_RaskApp_page_gets_its_own_class_with_nothing_in_Program_cs()
    {
        var app = RaskApp.Create([], static b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0")).Build<AutoServicesApp>();

        var html = await PageAsync(app);

        Assert.Contains("page=auto:", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task What_Program_cs_registers_itself_wins()
    {
        var own = new AutoTally(new AutoClock()) { Name = "own" };
        var rask = RaskApp.Create([], static b => b.WebHost.UseSetting("urls", "http://127.0.0.1:0"));
        rask.Services.AddSingleton(own);
        var built = rask.Build<AutoServicesApp>();

        var all = built.Services.GetServices<AutoTally>().ToList();
        var html = await PageAsync(built);

        Assert.Same(own, Assert.Single(all));
        Assert.Contains("page=own:" + own.Id.ToString("N"), html, StringComparison.Ordinal);
    }

    private static async Task<string> PageAsync(WebApplication app)
    {
        await app.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
            using var client = new HttpClient { BaseAddress = new Uri(address) };
            return await client.GetStringAsync("/", TestContext.Current.CancellationToken);
        }
        finally
        {
            await app.StopAsync(TestContext.Current.CancellationToken);
            await app.DisposeAsync();
        }
    }
}

/// <summary>Asked for by <see cref="AutoServicesApp" /> and registered by nobody but the build.</summary>
public sealed class AutoTally(AutoClock clock)
{
    public string Name { get; init; } = "auto";

    public Guid Id { get; } = Guid.NewGuid();

    public AutoClock Clock => clock;
}

/// <summary>Asked for only by <see cref="AutoTally" />: registered because an auto-registered class asks for it.</summary>
public sealed class AutoClock
{
    public Guid Id { get; } = Guid.NewGuid();
}

public sealed partial class AutoServicesApp(AutoTally tally) : Component
{
    private int _seen;

    protected override Component? Render() =>
        Div[
            Span[$"page={tally.Name}:{tally.Id:N}"],
            Span[$"clock={tally.Clock.Id:N}"],
            AutoTallyBadge,
            Button.OnClick(() => _seen++)["again"],
            Span[$"seen={_seen}:{tally.Id:N}"]
        ];
}

public sealed partial class AutoTallyBadge(AutoTally tally) : Component
{
    protected override Component? Render() => Span[$"badge={tally.Id:N}"];
}
