using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
#pragma warning disable RASK019 // test-infra app fills <head> inline

namespace Rask.Server.Tests.Endpoints;

/// <summary>
///     End-to-end: the server host auto-injects the runtime <c>&lt;script&gt;</c> at the end of
///     <c>&lt;body&gt;</c> on first paint, without the app placing it.
/// </summary>
// Runs in the non-parallel "ScopedAssets" collection: A_path_base_prefixes_the_injected_runtime_script_src
// asserts on the host's pathBase, which the runtime script reads from the process-wide
// LiveOptions.PathBase static at render time. Another host configured concurrently (e.g.
// PathBaseEndpointTests, also in this collection) would clobber that static mid-render and
// flip the assertion. DisableParallelization on the collection serialises them.
[Collection("ScopedAssets")]
public sealed class RuntimeScriptInjectionTests
{
    [Fact]
    public async Task The_first_paint_injects_the_runtime_script_before_the_body_closes()
    {
        using var host = RaskTestHost.Create<ShellApp>();

        var body = await (await host.Http.GetAsync("/", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Matches("<script src=\"/rask/rask\\.js\\?v=[0-9a-f]+\"></script><script type=\"application/json\" id=\"rask-texts\" data-rask-managed>[^<]*</script></body>", body);
    }

    [Fact]
    public async Task A_path_base_prefixes_the_injected_runtime_script_src()
    {
        using var host = RaskTestHost.Create<ShellApp>(pathBase: "/appA");

        var body = await (await host.Http.GetAsync("/appA/", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Matches("<script data-rask-base=\"/appA/\" src=\"/appA/rask/rask\\.js\\?v=[0-9a-f]+\"></script><script type=\"application/json\" id=\"rask-texts\" data-rask-managed>[^<]*</script></body>", body);
    }

    [Fact]
    public async Task A_path_base_reaches_the_runtime_without_the_app_writing_a_base_element()
    {
        // #1235: a hand-wired MapRask(pathBase:) host whose App declares no <base href>.
        using var host = RaskTestHost.Create<ShellApp>(pathBase: "/uj");

        var body = await (await host.Http.GetAsync("/uj/orders", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Contains("data-rask-base=\"/uj/\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("<base", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_path_base_leaves_the_runtime_tag_without_one()
    {
        using var host = RaskTestHost.Create<ShellApp>();

        var body = await (await host.Http.GetAsync("/", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain("data-rask-base", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_whose_only_hook_is_a_tablist_gets_the_hooks_bundle_between_the_runtime_and_its_texts()
    {
        using var host = RaskTestHost.Create<TablistApp>();

        var body = await (await host.Http.GetAsync("/", TestContext.Current.CancellationToken)).Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        Assert.Matches("<script src=\"/rask/rask\\.js\\?v=([0-9a-f]+)\"></script><script src=\"/rask/rask-hooks\\.js\\?v=\\1\" data-rask-hooks=\"\" data-rask-managed></script><script type=\"application/json\" id=\"rask-texts\" data-rask-managed>[^<]*</script></body>", body);
    }

    // Nothing in the tree places the runtime script — the framework injects it.
    private sealed class ShellApp(RouteState routeState) : Component
    {
        protected override string? HtmlLang => null;

        protected override Component? Render() => Markup.H1[$"path={routeState.Path}"];
    }

    // Nothing on the page asks for a hook but the role.
    private sealed class TablistApp : Component
    {
        protected override string? HtmlLang => null;

        protected override Component? Render() => Markup.Div.Role("tablist")["tabs"];
    }
}
