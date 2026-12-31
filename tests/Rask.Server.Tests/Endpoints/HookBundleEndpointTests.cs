using System.Text.RegularExpressions;
using Rask.Core;
using Rask.Server.Http;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Endpoints;

/// <summary>
///     The behaviour hooks' bundle as a real host serves it: named in a hooked page's first response under the
///     runtime's own version, and kept by a browser exactly as the runtime is.
/// </summary>
/// <remarks>
///     <c>HookBundleTagTests</c> proves where the tag goes in a string; this proves the host writes it, and serves what
///     it names. Both were asked of a browser in <c>RuntimeHookLoadingTests</c>, which needs none for either.
/// </remarks>
public sealed class HookBundleEndpointTests
{
    [Fact]
    public async Task A_hooked_pages_first_response_names_the_bundle_after_the_runtime_under_the_runtimes_own_version()
    {
        using var host = RaskTestHost.Create<HookedBundleApp>();

        var page = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);

        Assert.Matches("<script src=\"/rask/rask\\.js\\?v=([0-9a-f]{16})\"></script><script src=\"/rask/rask-hooks\\.js\\?v=\\1\" data-rask-hooks=\"\" data-rask-managed></script><script src=\"/rask/rask-hooks/calendar\\.js\\?v=\\1\" data-rask-hooks=\"calendar\" data-rask-managed></script><script type=\"application/json\" id=\"rask-texts\" data-rask-managed>[^<]*</script></body>", page);
    }

    [Theory]
    [InlineData("/rask/rask-hooks.js")]
    [InlineData("/rask/rask-hooks/calendar.js")]
    public async Task A_hook_script_is_kept_for_a_year_under_its_version_and_asked_for_again_under_its_bare_name(string path)
    {
        using var host = RaskTestHost.Create<HookedBundleApp>();
        var page = await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken);
        var src = Regex.Match(page, $"<script src=\"({Regex.Escape(path)}\\?v=[0-9a-f]+)\"").Groups[1].Value;

        using var named = await host.Http.GetAsync(src, TestContext.Current.CancellationToken);
        using var bare = await host.Http.GetAsync(path, TestContext.Current.CancellationToken);

        named.EnsureSuccessStatusCode();
        Assert.Equal("public, max-age=31536000, immutable", named.Headers.CacheControl?.ToString());
        Assert.Equal("no-cache", bare.Headers.CacheControl?.ToString());
        Assert.Equal("text/javascript", named.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(named.Headers.GetValues("X-Content-Type-Options")));
    }

    [Fact]
    public async Task Every_hook_script_the_table_names_is_served()
    {
        using var host = RaskTestHost.Create<HookedBundleApp>();

        var served = new List<string>();
        foreach (var script in HookBundleTag.Scripts.Skip(1))
        {
            served.Add(await host.Http.GetStringAsync($"/rask/rask-hooks/{script.Name}.js", TestContext.Current.CancellationToken));
        }

        // A component's script answers to the seam; one that stands alone (rask-hooks/alone) leaves its part on the window.
        Assert.All(served, source => Assert.Matches("__raskHookSeam|window\\.__rask(Rtc|Dev)", source));
        Assert.Equal(served.Count, served.Distinct(StringComparer.Ordinal).Count());
    }
}

/// <summary>A page carrying a common hooked attribute and a component's own, so its first response asks for both scripts.</summary>
public sealed partial class HookedBundleApp : Component
{
    protected override Component? HeadAssets => Title["hooked"];

    protected override Component? Render() => Span.Data(("rask-tooltip", "tip"), ("rask-calendar", "{}"))["?"];
}
