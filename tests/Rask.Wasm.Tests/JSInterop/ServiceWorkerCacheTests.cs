using System.Text.Json;

namespace Rask.Wasm.Tests.JsInteropRuntime;

// What rask-sw.js answers a same-origin GET with. A file named by its content hash can be served from
// the cache without asking the network — a repeat visit otherwise downloads the whole .NET runtime
// again — and everything else has to stay network-first, because cache-first on a URL whose bytes can
// change is a stale app for ever.
//
// Driven in-process on Jint against the built Browser/rask-sw.js (see
// ServiceWorkerCacheFixture.ts): which requests reach the network is behaviour, not text.
public sealed class ServiceWorkerCacheTests
{
    // One run for the whole class: the fixture reports every case at once.
    private static readonly Lazy<JsonElement> Fixture = new(RunFixture);

    [Theory]
    [InlineData("frameworkCached")]
    [InlineData("frameworkUnderPathBase")]
    public void A_cached_fingerprinted_framework_file_is_served_without_touching_the_network(string request)
    {
        var results = Results();

        var result = results.GetProperty(request);

        Assert.Equal("cached", result.GetProperty("served").GetString());
        Assert.Equal(0, result.GetProperty("fetches").GetInt32());
    }

    [Fact]
    public void An_uncached_fingerprinted_framework_file_is_fetched_once_and_stored()
    {
        var results = Results();

        var result = results.GetProperty("frameworkUncached");

        Assert.Equal("network", result.GetProperty("served").GetString());
        Assert.Equal(1, result.GetProperty("fetches").GetInt32());
        Assert.Equal("network", result.GetProperty("stored").GetString());
    }

    [Theory]
    [InlineData("scopedAssetCached")]
    [InlineData("scopedAssetUnderPathBase")]
    public void A_cached_scoped_asset_bundle_is_served_without_touching_the_network(string request)
    {
        var results = Results();

        var result = results.GetProperty(request);

        Assert.Equal("cached", result.GetProperty("served").GetString());
        Assert.Equal(0, result.GetProperty("fetches").GetInt32());
    }

    [Theory]
    [InlineData("indexHtml")]
    [InlineData("mainJs")]
    [InlineData("raskWasmJs")]
    [InlineData("serviceWorker")]
    [InlineData("dotnetJsUnfingerprinted")]
    [InlineData("assemblyUnfingerprinted")]
    [InlineData("assemblyLowercaseTenLetters")]
    [InlineData("fingerprintOutsideFramework")]
    [InlineData("scopedAssetWrongHashLength")]
    [InlineData("scopedAssetSourceMap")]
    public void A_file_whose_name_does_not_carry_its_hash_still_goes_to_the_network_when_cached(string request)
    {
        var results = Results();

        var result = results.GetProperty(request);

        Assert.Equal("network", result.GetProperty("served").GetString());
        Assert.Equal(1, result.GetProperty("fetches").GetInt32());
    }

    [Fact]
    public void A_network_failure_on_an_unfingerprinted_file_still_falls_back_to_the_cache()
    {
        var results = Results();

        var result = results.GetProperty("offlineCached");

        Assert.Equal("cached", result.GetProperty("served").GetString());
        Assert.Equal(1, result.GetProperty("fetches").GetInt32());
    }

    [Fact]
    public void An_offline_navigation_still_falls_back_to_the_cached_shell()
    {
        var results = Results();

        var result = results.GetProperty("offlineNavigation");

        Assert.Equal("shell", result.GetProperty("served").GetString());
    }

    // index.html is a rendered page there, the home page: an address never seen before showed it.
    [Fact]
    public void Offline_on_a_prerendered_site_an_unknown_address_gets_the_empty_shell_and_not_the_home_page()
    {
        var results = Results();

        var result = results.GetProperty("offlineNavigationOnPrerenderedSite");

        Assert.Equal("neutral", result.GetProperty("served").GetString());
    }

    [Theory]
    [InlineData("prerenderedPage", "network", 2)]
    [InlineData("plainPage", null, 1)]
    public void A_prerendered_page_brings_the_empty_shell_into_the_cache_and_any_other_asks_for_nothing_more(string request, string? shell, int fetches)
    {
        var results = Results();

        var result = results.GetProperty(request);

        Assert.Equal(shell, result.GetProperty("shell").GetString());
        Assert.Equal(fetches, result.GetProperty("fetches").GetInt32());
    }

    [Fact]
    public void A_network_failure_with_nothing_cached_still_fails_the_request()
    {
        var results = Results();

        var result = results.GetProperty("offlineUncached");

        Assert.Equal("failed", result.GetProperty("served").GetString());
    }

    // Each component's hooks are a script loaded where it is first drawn, which may be a page opened offline.
    [Theory]
    [InlineData("hooksFirstSeen", "/apps/shop/rask-hooks/calendar.js")]
    [InlineData("hooksChanged", "/rask-hooks/calendar.js")]
    public void Hooks_that_are_new_to_the_cache_bring_every_components_script_with_them(string request, string calendar)
    {
        var results = Results();

        var beside = results.GetProperty(request).GetProperty("beside").EnumerateArray().Select(path => path.GetString()).ToList();

        Assert.Contains(calendar, beside);
        Assert.Equal(HookScripts(), beside.Select(path => Path.GetFileNameWithoutExtension(path)).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Hooks_the_cache_already_holds_fetch_nothing_beside_themselves()
    {
        var results = Results();

        var result = results.GetProperty("hooksUnchanged");

        Assert.Equal(1, result.GetProperty("fetches").GetInt32());
        Assert.Empty(result.GetProperty("beside").EnumerateArray());
    }

    // The browser may end a worker at any moment, and a body still streaming out through it is cut: the page's
    // request fails with net::ERR_ABORTED. The runtime's modules are imports nothing retries, so a cut one left a
    // prerendered page dead (CI run 49980611037). Every answer therefore leaves as a Blob the browser holds.
    [Theory]
    [InlineData("frameworkCached")]
    [InlineData("frameworkUncached")]
    [InlineData("frameworkUnderPathBase")]
    [InlineData("scopedAssetCached")]
    [InlineData("indexHtml")]
    [InlineData("mainJs")]
    [InlineData("offlineCached")]
    [InlineData("offlineNavigation")]
    public void Every_answer_leaves_the_worker_as_a_body_the_browser_holds(string request)
    {
        var results = Results();

        var result = results.GetProperty(request);

        Assert.True(result.GetProperty("held").GetBoolean(),
            $"{request} was answered with a body that streams through the worker, so the worker's end can cut it.");
    }

    private static IEnumerable<string?> HookScripts() =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot(), "src", "Rask.Core", "Resources", "rask-hooks"), "*.ts")
            .Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal);

    private static JsonElement Results() => Fixture.Value;

    private static JsonElement RunFixture()
    {
        var worker = Path.Combine(RepoRoot(), "src", "Rask.Wasm", "Browser", "rask-sw.js");
        Assert.True(File.Exists(worker), $"Worker missing: {worker} — build src/Rask.Wasm first.");

        return ScriptFixture.Run("ServiceWorkerCacheFixture", worker);
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Rask.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException($"Could not locate Rask.slnx above {AppContext.BaseDirectory}");
    }
}
