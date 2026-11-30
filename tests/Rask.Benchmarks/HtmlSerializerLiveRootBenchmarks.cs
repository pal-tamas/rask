using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Components;
using Rask.Core.Live;

namespace Rask.Benchmarks;

using static Rask.Benchmarks.Markup;

// Full-page live-root render. Isolates the per-render cost of the framework-managed <head>/<body>
// path in HtmlSerializer that a plain ToHtml() (no live context) never hits:
//   * GetService<IRaskHeadContribution>() and GetService<IRaskRuntimeScript>() resolved on EVERY
//     render (2b caches these on the live context instead), and
//   * the per-element LiveRenderContext.CurrentSync ThreadStatic read + _shellTags HashSet lookup.
// A small and a large page so the fixed two-lookup DI cost is visible at small sizes and amortised
// across many elements at large sizes.
[MemoryDiagnoser]
public partial class HtmlSerializerLiveRootBenchmarks
{
    private Component _small = null!;
    private Component _large = null!;
    private Component _xlarge = null!;
    private IServiceProvider _services = null!;
    private readonly RenderedHtmlBuffers _buffers = new();

    [GlobalSetup]
    public void Setup()
    {
        _services = new ServiceCollection()
            .AddSingleton<IRaskHeadContribution, BenchHeadContribution>()
            .AddSingleton<IRaskRuntimeScript, BenchRuntimeScript>()
            .BuildServiceProvider();

        _small = BuildPage(20);
        _large = BuildPage(500);
        _xlarge = BuildPage(1500);
    }

    [Benchmark]
    public string RenderPageSmall() => _small.RenderAsLiveRoot(_services);

    [Benchmark]
    public string RenderPageLarge() => _large.RenderAsLiveRoot(_services);

    // A large page re-render: RenderAsLiveRoot re-serializes the whole tree and splices the
    // head-asset block on every call (the diff hot path pre-subtree-short-circuit). At 1500
    // rows the page string dominates allocation, so the head-splice change — page materialized
    // to a string once (in-place splice) instead of twice (serialize + copy) — is visible as a
    // large Allocated drop that scales with page size.
    [Benchmark]
    public string RenderPageXLarge() => _xlarge.RenderAsLiveRoot(_services);

    // The same page the way a live session renders it: into the session's reused char buffer (#1141).
    [Benchmark]
    public int RenderPageXLargeInto()
    {
        _xlarge.RenderAsLiveRootInto(_services, publishOnly: false, _buffers);
        return _buffers.Current.Length;
    }

    private static Component BuildPage(int rowCount)
    {
        var rows = new List<Component>(rowCount);
        for (var i = 0; i < rowCount; i++)
        {
            rows.Add(Div.Class("line").Id($"r{i}").Key(i)[
                Span.Class("label")[$"Item {i}"]
            ]);
        }

        return
        [
            Doctype,
            Html[
                // Head content is framework-managed (RASK019); the serializer's <head> branch emits
                // the head-asset sentinel and resolves IRaskHeadContribution regardless of children.
                Head,
                Body[
                    Div.Class("wrap").Id("root")[rows]
                ]
            ]
        ];
    }

    // Byte-stable head markup, built once (the real Server contribution is stable too, so the diff
    // codec never emits ops for it).
    private sealed class BenchHeadContribution : IRaskHeadContribution
    {
        private readonly Component _markup = Meta.Name("theme-color").Content("#0d1117");
        public Component? Render() => _markup;
    }

    private sealed class BenchRuntimeScript : IRaskRuntimeScript
    {
        private readonly Component _script = Script.Src("/_rask/rask.js").Type("module");
        public Component Render() => _script;
    }
}
