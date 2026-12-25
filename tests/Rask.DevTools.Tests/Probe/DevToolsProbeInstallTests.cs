using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Diagnostics.DevTools;
using Rask.DevTools.Endpoints;
using Rask.DevTools.Probe;
using Rask.Server.Tests.Infrastructure;

namespace Rask.DevTools.Tests.Probe;

/// <summary>
///     Where the probe goes: only a host whose devtools switched on carries one, into the flow of each request it serves
///     and of no other host's, and it takes it back when it stops, so nothing reports into a host that is gone.
/// </summary>
public sealed class DevToolsProbeInstallTests
{
    [Fact]
    public async Task A_development_host_installs_its_probe_and_removes_it_when_it_stops()
    {
        using var host = Host("Development", out _);

        var installed = host.Services.GetRequiredService<DevToolsServerEndpoints>().Installed;

        Assert.Same(host.Services.GetRequiredService<DevToolsProbe>(), installed);
        await host.StopAsync();
        Assert.Null(host.Services.GetRequiredService<DevToolsServerEndpoints>().Installed);
    }

    [Fact]
    public async Task A_production_host_installs_nothing_and_its_requests_carry_no_probe()
    {
        using var host = Host("Production", out var seen);

        using var answer = await host.Http.GetAsync(new Uri("/flow", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Null(host.Services.GetRequiredService<DevToolsServerEndpoints>().Installed);
        Assert.Null(Assert.Single(seen));
    }

    [Fact]
    public async Task Two_hosts_in_one_process_each_carry_their_own_probe_and_the_test_flow_none()
    {
        using var first = Host("Development", out var firstSeen);
        using var second = Host("Development", out var secondSeen);

        using var a = await first.Http.GetAsync(new Uri("/flow", UriKind.Relative), TestContext.Current.CancellationToken);
        using var b = await second.Http.GetAsync(new Uri("/flow", UriKind.Relative), TestContext.Current.CancellationToken);

        Assert.Same(first.Services.GetRequiredService<DevToolsProbe>(), Assert.Single(firstSeen));
        Assert.Same(second.Services.GetRequiredService<DevToolsProbe>(), Assert.Single(secondSeen));
        Assert.NotSame(Assert.Single(firstSeen), Assert.Single(secondSeen));
        Assert.Null(RaskDevToolsHook.Probe);
    }

    // The probe each request of the host carries, as a middleware after the devtools' own reads it at /flow.
    private static RaskTestHost Host(string environment, out List<IRaskDevToolsProbe?> seen)
    {
        var flows = new List<IRaskDevToolsProbe?>();
        seen = flows;
        return RaskTestHost.Create<DevToolsTestApp>(
            configureServices: s => RaskDevToolsLoader.Attach(s),
            configureMiddleware: app => app.Use(next => context =>
            {
                if (context.Request.Path != "/flow")
                {
                    return next(context);
                }

                lock (flows)
                {
                    flows.Add(RaskDevToolsHook.Probe);
                }

                context.Response.StatusCode = 204;
                return Task.CompletedTask;
            }),
            environment: environment);
    }
}
