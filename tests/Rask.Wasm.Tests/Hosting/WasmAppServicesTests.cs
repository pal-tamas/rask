using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Routing;

namespace Rask.Wasm.Tests.Hosting;

/// <summary>
///     In the browser a class of the app's own that a page asks for in its constructor is registered by the build
///     (AppServiceRegistry) when the container is built — which the boot and the prerender pass both do through
///     <c>BuildServices</c> — after everything <c>Program.cs</c> said, so a registration of the app's own wins.
/// </summary>
[Collection("RaskPrerenderEnvironment")]
public class WasmAppServicesTests
{
    private const string RouteGroup = "WasmAppServices";

    [Fact]
    public void The_browser_s_container_has_the_app_s_own_classes_scoped()
    {
        var host = WasmHostBuilder.CreateDefault();

        using var provider = host.BuildServices();

        using var scope = provider.CreateScope();
        using var other = provider.CreateScope();
        var tally = scope.ServiceProvider.GetRequiredService<BrowserTally>();
        Assert.Same(tally, scope.ServiceProvider.GetRequiredService<BrowserTally>());
        Assert.NotSame(tally, other.ServiceProvider.GetRequiredService<BrowserTally>());
        Assert.Equal("auto", tally.Name);
    }

    [Fact]
    public void A_registration_written_in_Program_cs_wins_in_the_browser_and_is_the_only_one()
    {
        var host = WasmHostBuilder.CreateDefault();
        var own = new BrowserTally { Name = "own" };
        host.Services.AddSingleton(own);

        using var provider = host.BuildServices();

        Assert.Same(own, provider.GetRequiredService<BrowserTally>());
        Assert.Same(own, Assert.Single(provider.GetServices<BrowserTally>()));
        Assert.Single(host.Services, static d => d.ServiceType == typeof(BrowserTally));
    }

    [Fact]
    public async Task The_prerender_pass_builds_a_page_that_asks_for_the_app_s_own_class_with_no_battery_wired()
    {
        var dir = Path.Combine(Path.GetTempPath(), "rask-prerender-" + Guid.NewGuid().ToString("N")[..8]);
        using var routes = RouteTable.Isolate(withTheProcess: true);
        routes.Replace(RouteGroup, [new RouteRegistration(typeof(BrowserTallyPage), "/tally", null)]);
        // No battery at all — CQRS off included: the registration is Rask.Core's own.
        RaskWasmBatteryRegistry.Use(static (_, _) => { });
        Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, dir);

        try
        {
            await WasmHostBuilder.CreateDefault().Run<BrowserTallyPage>();

            var page = Path.Combine(dir, "tally", "index.html");
            Assert.True(File.Exists(page), "the page was not written — its constructor could not be satisfied");
            Assert.Contains("tally=auto", await File.ReadAllTextAsync(page, TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }
        finally
        {
            Environment.SetEnvironmentVariable(WasmPrerender.OutputVariable, null);
            RaskWasmBatteryRegistry.Reset();
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { /* best effort */ }
        }
    }
}

/// <summary>Asked for by <see cref="BrowserTallyPage" />, registered by nobody but the build.</summary>
public sealed class BrowserTally
{
    public string Name { get; init; } = "auto";
}

public sealed partial class BrowserTallyPage(BrowserTally tally) : Component
{
    protected override Component? Render() => Div[$"tally={tally.Name}"];
}
