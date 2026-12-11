using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Primitives;
using Rask.Core.Live;
using Rask.Core.Routing;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Routing;

using static Rask.Core.Tests.Markup;

[Collection("RouteRegistry")]
public partial class RouterTests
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

    private static string Render(StubComponent view, IServiceProvider sp) => view.RenderAsLiveRoot(sp);

    [Fact]
    public void A_matched_top_level_route_renders_its_page()
    {
        var (view, state, sp) = BuildView(new[] { Route.To<HomePage>("/") });
        state.Path = "/";

        var html = Render(view, sp);

        Assert.Equal("<span>home</span>", html);
    }

    [Fact]
    public void An_unmatched_path_renders_an_empty_fragment()
    {
        var (view, state, sp) = BuildView(new[] { Route.To<HomePage>("/") });
        state.Path = "/missing";

        var html = Render(view, sp);

        Assert.Equal(string.Empty, html);
    }

    [Fact]
    public void A_route_value_binds_onto_the_page_property()
    {
        var (view, state, sp) = BuildView(new[] { Route.To<UserPage>("/users/{id}") });
        state.Path = "/users/42";

        var html = Render(view, sp);

        Assert.Equal("<span>user:42</span>", html);
    }

    [Fact]
    public void The_query_string_binds_onto_the_page_property()
    {
        var (view, state, sp) = BuildView(new[] { Route.To<LabelPage>("/c") });
        state.Path = "/c";
        state.Query = new QueryCollection(new Dictionary<string, StringValues> { ["label"] = "tag" });

        var html = Render(view, sp);

        Assert.Equal("<span>tag:1</span>", html);
    }

    [Fact]
    public void The_same_page_type_with_different_params_keeps_its_instance_state()
    {
        var (view, state, sp) = BuildView(new[] { Route.To<CounterPage>("/c/{label}") });

        state.Path = "/c/one";
        var first = Render(view, sp);

        state.Path = "/c/two";
        var second = Render(view, sp);

        Assert.Equal("<span>one:1</span>", first);
        Assert.Equal("<span>two:2</span>", second);
    }

    [Fact]
    public void A_path_change_without_a_param_change_refires_OnUpdated()
    {
        // Two routes pointing at the same page type with no [RouteParam] differences
        // (e.g., `/todos` ↔ `/todos/new`). PageBinder.Bind alone would report propsChanged
        // = false on the second navigation, so the render cache would hand back the prior
        // result and Updated would never refire. RouteChainRenderer's per-instance
        // path snapshot is what forces both the cache invalidation and the lifecycle hook.
        var routes = new[] { Route.To<MultiUrlPage>("/m/a"), Route.To<MultiUrlPage>("/m/b") };
        var (view, state, sp) = BuildView(routes);

        state.Path = "/m/a";
        var first = Render(view, sp);

        Assert.Equal("<span>props:1 renders:1 path:/m/a</span>", first);

        state.Path = "/m/b";
        var second = Render(view, sp);

        Assert.Equal("<span>props:2 renders:2 path:/m/b</span>", second);

        // Re-rendering at the same URL (no path change, no prop change) must NOT refire
        // Updated — the cache should return the prior result and PropsChanges
        // stays at 2. The render here is "different" only because we're invoking it from
        // the harness; the dispatcher hasn't marked the page dirty.
        var third = Render(view, sp);

        Assert.Equal("<span>props:2 renders:2 path:/m/b</span>", third);
    }

    [Fact]
    public void Swapping_the_page_type_discards_the_previous_instance()
    {
        var routes = new[] { Route.To<CounterPage>("/c/{label}"), Route.To<HomePage>("/h") };
        var (view, state, sp) = BuildView(routes);

        state.Path = "/c/x";
        var first = Render(view, sp);

        Assert.Equal("<span>x:1</span>", first);

        // Swap to a different page type — the previous CounterPage instance is no longer
        // referenced anywhere and is disposed at end of render.
        state.Path = "/h";
        var swapped = Render(view, sp);

        Assert.Equal("<span>home</span>", swapped);

        // Revisit /c/x — a fresh CounterPage is created (old one was disposed). Bumps starts
        // at 0 again and the render bumps it to 1.
        state.Path = "/c/x";
        var revisited = Render(view, sp);

        Assert.Equal("<span>x:1</span>", revisited);
    }

    [Fact]
    public void A_forbidden_page_is_the_forbidden_sentence_inside_its_layout()
    {
        var routes = new[] { Route.To<DashboardPage>("/dashboard", new[] { Route.To<DashOverview>("overview") }) };
        var (view, state, sp) = BuildView(routes);
        state.Path = "/dashboard/overview";
        state.Forbidden = typeof(DashOverview);

        var html = Render(view, sp);

        Assert.Equal(
            "<div><span>dash:</span><p class=\"rask-forbidden\" role=\"alert\">You do not have permission to view this page.</p></div>",
            html);
    }

    [Fact]
    public void A_page_shown_again_once_it_is_no_longer_forbidden()
    {
        var routes = new[] { Route.To<DashboardPage>("/dashboard", new[] { Route.To<DashOverview>("overview") }) };
        var (view, state, sp) = BuildView(routes);
        state.Path = "/dashboard/overview";
        state.Forbidden = typeof(DashOverview);
        Render(view, sp);

        state.Forbidden = null;
        var html = Render(view, sp);

        Assert.Equal("<div><span>dash:</span><span>overview</span></div>", html);
    }

    [Fact]
    public void A_subroute_renders_into_the_outlet()
    {
        var routes = new[]
        {
            Route.To<DashboardPage>("/dashboard",
                new[] { Route.To<DashOverview>("overview"), Route.To<DashSettings>("settings/{tab}") })
        };
        var (view, state, sp) = BuildView(routes);

        state.Path = "/dashboard/overview";
        var overview = Render(view, sp);

        Assert.Equal("<div><span>dash:</span><span>overview</span></div>", overview);

        state.Path = "/dashboard/settings/billing";
        var settings = Render(view, sp);

        Assert.Equal("<div><span>dash:</span><span>settings:billing</span></div>", settings);
    }

    [Fact]
    public void An_outlet_outside_a_router_throws()
    {
        var sp = RenderHarness.EmptyServices();
        var view = new StubComponent(() => Outlet);

        Assert.Throws<InvalidOperationException>(() => view.RenderAsLiveRoot(sp));
    }

    [Fact]
    public void A_router_without_routes_resolves_them_from_the_registry()
    {
        RouteRegistry.Reset();
        try
        {
            RouteRegistry.Add(new[]
            {
                new RouteRegistration(typeof(HomePage), "/", null),
                new RouteRegistration(typeof(UserPage), "/users/{id}", null)
            });

            var state = new RouteState();
            var services = new ServiceCollection();
            services.AddSingleton(state);
            var sp = services.BuildServiceProvider();
            var view = new StubComponent(() => Router);

            state.Path = "/";

            Assert.Equal("<span>home</span>", view.RenderAsLiveRoot(sp));

            state.Path = "/users/7";

            Assert.Equal("<span>user:7</span>", view.RenderAsLiveRoot(sp));
        }
        finally
        {
            RouteRegistry.Reset();
        }
    }

    [Fact]
    public void The_router_fires_OnMount_on_the_routed_page()
    {
        var gate = new AsyncInitGate();
        var state = new RouteState();
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddSingleton(gate);
        var sp = services.BuildServiceProvider();
        var view = new StubComponent(() => Router.Routes(new[] { Route.To<SyncInitPage>("/sync") }));
        state.Path = "/sync";

        var html = view.RenderAsLiveRoot(sp);

        Assert.Equal("<span>init:1</span>", html);
    }

    [Fact]
    public async Task An_async_OnMount_on_a_routed_page_requests_a_rerender_after_it_completes()
    {
        var gate = new AsyncInitGate();
        var state = new RouteState();
        var services = new ServiceCollection();
        services.AddSingleton(state);
        services.AddSingleton(gate);
        var sp = services.BuildServiceProvider();
        var handle = new RecordingRenderHandle();
        var view = new StubComponent(() => Router.Routes(new[] { Route.To<AsyncInitPage>("/async") })) { RenderHandle = handle };
        state.Path = "/async";

        var initial = view.RenderAsLiveRoot(sp);

        Assert.Equal("<span>loading</span>", initial);
        await gate.Started.Task;
        Assert.Equal(0, handle.RequestRenderCount);

        gate.Complete.SetResult();
        for (var i = 0; i < 50 && handle.RequestRenderCount == 0; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.True(handle.RequestRenderCount >= 1, "expected post-await re-render on routed page");
    }

    public sealed class AsyncInitGate
    {
        public TaskCompletionSource Started { get; } = new();
        public TaskCompletionSource Complete { get; } = new();
    }

    [SkipFactory]
    public sealed class SyncInitPage : Component
    {
        public int InitCount;
        protected override Task OnMount()
        {
            InitCount++;
            return Task.CompletedTask;
        }
        protected override Component? Render() => Span[$"init:{InitCount}"];
    }

    [SkipFactory]
    public sealed class AsyncInitPage : Component
    {
        private readonly AsyncInitGate _gate;
        public bool Loaded;
        public AsyncInitPage(AsyncInitGate gate) => _gate = gate;

        protected override async Task OnMount()
        {
            _gate.Started.TrySetResult();
            await _gate.Complete.Task;
            Loaded = true;
        }

        protected override Component? Render() => Span[Loaded ? "ready" : "loading"];
    }

    private sealed class RecordingRenderHandle : IRenderHandle
    {
        public int RequestRenderCount;

        public Task RequestRender()
        {
            Interlocked.Increment(ref RequestRenderCount);
            return Task.CompletedTask;
        }
    }

    [SkipFactory]
    public sealed partial class HomePage : Component
    {
        protected override Component? Render() => Span["home"];
    }

    [SkipFactory]
    public sealed class UserPage : Component
    {
        public int Id { get; set; }
        protected override Component? Render() => Span[$"user:{Id}"];
    }

    [SkipFactory]
    public sealed class LabelPage : Component
    {
        [QueryParam] public new string? Label { get; set; }

        protected override Component? Render() => Span[$"{Label ?? "x"}:1"];
    }

    [SkipFactory]
    public sealed class CounterPage : Component
    {
        public int Bumps { get; set; }
        public new string? Label { get; set; }

        protected override Component? Render()
        {
            Bumps++;
            return Span[$"{Label ?? "x"}:{Bumps}"];
        }
    }

    [SkipFactory]
    public sealed class MultiUrlPage(RouteState state) : Component
    {
        public int PropsChanges { get; private set; }
        public int Renders { get; private set; }

        protected override Task OnUpdated()
        {
            PropsChanges++;
            return Task.CompletedTask;
        }

        protected override Component? Render()
        {
            Renders++;
            return Span[$"props:{PropsChanges} renders:{Renders} path:{state.Path}"];
        }
    }

    [SkipFactory]
    public sealed class DashboardPage : Component
    {
        protected override Component? Render() => Div[Span["dash:"], Outlet];
    }

    [SkipFactory]
    public sealed class DashOverview : Component
    {
        protected override Component? Render() => Span["overview"];
    }

    [SkipFactory]
    public sealed class DashSettings : Component
    {
        public string? Tab { get; set; }
        protected override Component? Render() => Span[$"settings:{Tab}"];
    }
}
