using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Live;
using Rask.Core.Routing;
using Rask.Server;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated chain entries

namespace Rask.Core.Tests.Interop;

using static Rask.Core.Tests.Markup;

// Where an element ref's id comes from. A static prerender writes the same ids on every publish of a commit, so the
// published bytes are reproducible (rask.sh's ETags, the CI cache-skip); every live render — server or browser —
// still mints a random GUID, and the two shapes can never be the same id.
public sealed partial class ElementRefIdsTests
{
    [Fact]
    public void Outside_a_prerender_a_ref_takes_a_random_guid()
    {
        var first = ElementRef.New();

        var second = new ElementRef<HTMLDivElement>();

        Assert.Matches(RuntimeId(), first.Id);
        Assert.Matches(RuntimeId(), second.Id);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void A_prerender_numbers_its_refs_from_a_seed_of_the_page()
    {
        string[] ids;

        using (ElementRefIds.Prerender("/docs/"))
        {
            ids = [ElementRef.New().Id, new ElementRef<HTMLDivElement>().Id, ElementRef.New().Id];
        }

        var seed = ElementRefIds.Seed("/docs/").ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(new[] { $"p{seed}-1", $"p{seed}-2", $"p{seed}-3" }, ids);
    }

    [Fact]
    public void The_same_page_prerendered_twice_mints_the_same_ids()
    {
        var first = Mint("/docs/guides/forms/", 50);

        var second = Mint("/docs/guides/forms/", 50);

        Assert.Equal(first, second);
    }

    [Fact]
    public void Every_id_a_page_mints_is_its_own()
    {
        var ids = Mint("/docs/", 10_000);

        var distinct = ids.Distinct(StringComparer.Ordinal).Count();

        Assert.Equal(ids.Length, distinct);
    }

    [Fact]
    public void Two_pages_seed_differently()
    {
        var docs = Mint("/docs/", 1);

        var home = Mint("/", 1);

        Assert.NotEqual(docs[0], home[0]);
    }

    [Fact]
    public void A_prerender_id_never_has_the_shape_of_a_runtime_id()
    {
        var prerendered = Mint("/docs/", 1_000);

        var runtime = Enumerable.Range(0, 1_000).Select(_ => ElementRef.New().Id).ToArray();

        // The runtime's ids are 32 hex digits; a prerender's start with 'p' and carry a '-', so neither can be the other.
        Assert.All(prerendered, id => Assert.Matches(PrerenderId(), id));
        Assert.All(prerendered, id => Assert.DoesNotMatch(RuntimeId(), id));
        Assert.All(runtime, id => Assert.Matches(RuntimeId(), id));
        Assert.Empty(prerendered.Intersect(runtime, StringComparer.Ordinal));
    }

    [Fact]
    public void A_sequence_opened_inside_one_shares_its_counter()
    {
        string outer;
        string inner;

        using (ElementRefIds.Prerender("/a"))
        {
            outer = ElementRef.New().Id;
            using (ElementRefIds.Prerender("/b"))
            {
                inner = ElementRef.New().Id;
            }
        }

        var seed = ElementRefIds.Seed("/a").ToString("x8", System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(new[] { $"p{seed}-1", $"p{seed}-2" }, new[] { outer, inner });
    }

    [Fact]
    public void A_closed_prerender_leaves_the_runtime_random()
    {
        using (ElementRefIds.Prerender("/docs/"))
        {
            _ = ElementRef.New();
        }

        var after = ElementRef.New();

        Assert.Matches(RuntimeId(), after.Id);
    }

    [Fact]
    public async Task A_page_prerendered_twice_writes_the_same_bytes()
    {
        var services = Services("/docs/");

        var first = await RaskPrerender.RenderDocument(
            new TwoRefsPage(), services, TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);
        var second = await RaskPrerender.RenderDocument(
            new TwoRefsPage(), services, TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(first.Html, second.Html);
        Assert.Equal(2, PrerenderRef().Matches(first.Html).Count);
        Assert.DoesNotMatch(RuntimeRef(), first.Html);
    }

    [Fact]
    public async Task A_ref_made_after_an_awaited_mount_still_takes_the_pages_next_id()
    {
        var services = Services("/late/");

        var result = await RaskPrerender.RenderDocument(
            new LateRefPage(), services, TimeSpan.FromSeconds(5), cancellationToken: TestContext.Current.CancellationToken);

        // The continuation runs where LifecycleSyncContext suppressed the flow; the render's quiescence scope carries the
        // sequence across, so it is not a random id in the middle of a reproducible page.
        Assert.Contains("loaded", result.Html, StringComparison.Ordinal);
        Assert.Single(PrerenderRef().Matches(result.Html));
        Assert.DoesNotMatch(RuntimeRef(), result.Html);
    }

    [Fact]
    public void A_live_session_render_mints_random_ids()
    {
        var sp = RenderHarness.EmptyServices();
        var scope = sp.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var session = new LiveSession("test", new TwoRefsPage(), scope, LiveDiffMode.Auto);

        var html = session.View.RenderAsLiveRoot(scope.ServiceProvider);

        Assert.Equal(2, RuntimeRef().Matches(html).Count);
        Assert.DoesNotMatch(PrerenderRef(), html);
    }

    private static string[] Mint(string page, int count)
    {
        using (ElementRefIds.Prerender(page))
        {
            return [.. Enumerable.Range(0, count).Select(_ => ElementRef.New().Id)];
        }
    }

    private static IServiceProvider Services(string path)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new RouteState { Path = path });
        return services.BuildServiceProvider();
    }

    [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.None, 2000)]
    private static partial Regex RuntimeId();

    [GeneratedRegex("^p[0-9a-f]{8}-[0-9]+$", RegexOptions.None, 2000)]
    private static partial Regex PrerenderId();

    [GeneratedRegex("data-rask-ref=\"[0-9a-f]{32}\"", RegexOptions.None, 2000)]
    private static partial Regex RuntimeRef();

    [GeneratedRegex("data-rask-ref=\"p[0-9a-f]{8}-[0-9]+\"", RegexOptions.None, 2000)]
    private static partial Regex PrerenderRef();

    private sealed class Panel : Component
    {
        private readonly ElementRef _box = ElementRef.New();

        protected override Component? Render() => Div.Ref(_box)["panel"];
    }

    private sealed class TwoRefsPage : Component
    {
        protected override Component? Render() => Div[new Panel(), new Panel()];
    }

    private sealed class LateRefPage : Component
    {
        private ElementRef<HTMLDivElement>? _late;

        protected override async Task OnMount()
        {
            await Task.Delay(20);
            _late = new ElementRef<HTMLDivElement>();
        }

        protected override Component? Render() => _late is null ? Div["loading"] : Div.Ref(_late)["loaded"];
    }
}
