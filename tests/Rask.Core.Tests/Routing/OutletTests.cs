using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Routing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Routing;

using static Rask.Core.Tests.Markup;

public partial class OutletTests
{
    private static (StubComponent view, RouteState state, IServiceProvider sp) BuildView(IReadOnlyList<Route> routes)
    {
        var state = new RouteState();
        var services = new ServiceCollection();
        services.AddSingleton(state);
        var sp = services.BuildServiceProvider();
        var view = new StubComponent(() => Router.Routes(routes));
        return (view, state, sp);
    }

    [Fact]
    public void An_outlet_past_the_end_of_the_chain_renders_an_empty_fragment()
    {
        // Leaf page itself calls Outlet(); cursor is past end of chain → empty Fragment.
        var (view, state, sp) = BuildView(new[] { Route.To<LeafWithOutlet>("/leaf") });
        state.Path = "/leaf";

        var html = view.RenderAsLiveRoot(sp);

        Assert.Equal("<div>leaf:</div>", html);
    }

    [Fact]
    public void A_three_level_chain_renders_nested_through_its_outlets()
    {
        var routes = new[]
        {
            Route.To<Layout>("/app",
                new[]
                {
                    Route.To<Section>("section",
                        new[] { Route.To<Leaf>("leaf/{tag}") })
                })
        };
        var (view, state, sp) = BuildView(routes);
        state.Path = "/app/section/leaf/x";

        var html = view.RenderAsLiveRoot(sp);

        Assert.Equal("<div>layout:<section>section:<span>leaf:x</span></section></div>", html);
    }

    [Fact]
    public void A_second_outlet_in_the_same_render_advances_the_cursor()
    {
        // Layout renders two consecutive Outlet() calls. First pulls Leaf, second
        // finds cursor past end → empty Fragment. Proves Cursor++ semantics.
        var routes = new[]
        {
            Route.To<DoubleOutletLayout>("/d",
                new[] { Route.To<LeafText>("leaf") })
        };
        var (view, state, sp) = BuildView(routes);
        state.Path = "/d/leaf";

        var html = view.RenderAsLiveRoot(sp);

        Assert.Equal("<div>first:<span>leaf</span>second:</div>", html);
    }

    [Fact]
    public void An_outlet_whose_parent_rerenders_while_the_router_is_clean_still_has_route_context()
    {
        // #682. Router publishes ctx.Route, and that is per-FRAME state: it lives only for the walk
        // that assigned it. So a frame in which Router does NOT execute has no route context at all,
        // and any Outlet that DOES execute in that frame reaches RouteChainRenderer with a null route
        // and throws — the app becomes a "Something went wrong" boundary, and the symptom (a missing
        // sidebar) names nothing.
        //
        // Getting there needs one frame where the layout re-renders and Router does not, with the
        // Outlet re-created rather than served from cache. The sibling count before the Outlet is what
        // re-creates it: child identity is the ordinal among entry-built children (#685), so growing
        // the count by one shifts the Outlet into a slot that misses its lookup.
        //
        // Before the fix this threw InvalidOperationException on the second render. It could not fire
        // before the chain surface — the generated factory re-applied every property every render, so
        // nothing was ever really render-cached and Router always re-executed.
        var routes = new[] { Route.To<ShiftingLayout>("/s", new[] { Route.To<LeafText>("leaf") }) };
        var (view, state, sp) = BuildView(routes);
        state.Path = "/s/leaf";

        ShiftingLayout.Captured = null;
        ShiftingLayout.Extra = 0;
        var first = view.RenderAsLiveRoot(sp);

        Assert.Equal("<div><span>leaf</span></div>", first);

        // Only the layout is dirty. Router's props and state are both clean, so the render cache
        // skips its Render() — and with it the ctx.Route assignment the whole subtree depends on.
        ShiftingLayout.Extra = 1;
        ShiftingLayout.Captured!.StateHasChanged();

        var second = view.RenderAsLiveRoot(sp);

        Assert.Equal("<div><i></i><span>leaf</span></div>", second);
    }

    [SkipFactory]
    public sealed class Layout : Component
    {
        protected override Component? Render() => Div["layout:", Outlet];
    }

    // Renders `Extra` entry-built siblings ahead of its Outlet, so a test can change how many
    // children precede it between frames. Captures itself because the route chain constructs its
    // pages through ActivatorUtilities — a test cannot hand one in.
    [SkipFactory]
    public sealed class ShiftingLayout : Component
    {
        public static int Extra;
        public static ShiftingLayout? Captured;

        public ShiftingLayout() => Captured = this;

        protected override Component? Render()
        {
            var kids = new List<Component>(Extra + 1);
            for (var i = 0; i < Extra; i++)
            {
                // No .Key(…) on purpose: this test asserts exact HTML, and a key would add a
                // data-rask-key attribute to it. RASK022 is right about real lists.
#pragma warning disable RASK022
                kids.Add(I);
#pragma warning restore RASK022
            }

            kids.Add(Outlet);
            return Div[kids];
        }
    }

    [SkipFactory]
    // A nested component named after a tag. The generator no longer injects an entry for it (that would
    // be CS0102 against this very declaration), and the inherited <section> entry it hides needs no
    // `new` — RASKSUP001 suppresses that CS0108.
    public sealed class Section : Component
    {
        protected override Component? Render() =>
            global::RaskEntriesRask_Core.Section["section:", Outlet];
    }

    [SkipFactory]
    public sealed class Leaf : Component
    {
        [RouteParam] public string? Tag { get; set; }
        protected override Component? Render() => Span[$"leaf:{Tag}"];
    }

    [SkipFactory]
    public sealed class LeafWithOutlet : Component
    {
        protected override Component? Render() => Div["leaf:", Outlet];
    }

    [SkipFactory]
    public sealed class DoubleOutletLayout : Component
    {
        protected override Component? Render() => Div["first:", Outlet, "second:", Outlet];
    }

    [SkipFactory]
    public sealed class LeafText : Component
    {
        protected override Component? Render() => Span["leaf"];
    }
}
