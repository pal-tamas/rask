using Rask.Core.Live;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Contexts;

using static Rask.Core.Tests.Markup;

public partial class ContextTests
{
    [Fact]
    public void A_descendant_sees_the_provided_value()
    {
        var sp = RenderHarness.EmptyServices();
        var consumer = new ThemeConsumer();
        var root = new StubComponent(() =>
            Context.Provide<Theme>(new Theme("light"))[consumer]);

        var html = root.RenderAsLiveRoot(sp);

        Assert.Equal("light", consumer.LastSeen);
        Assert.Contains("light", html);
    }

    [Fact]
    public void The_nearest_of_nested_providers_wins()
    {
        var sp = RenderHarness.EmptyServices();
        var outer = new ThemeConsumer();
        var inner = new ThemeConsumer();
        var root = new StubComponent(() =>
            Context.Provide<Theme>(new Theme("outer"))[
                outer,
                Context.Provide(new Theme("inner"))[inner]
            ]);

        root.RenderAsLiveRoot(sp);

        Assert.Equal("outer", outer.LastSeen);
        Assert.Equal("inner", inner.LastSeen);
    }

    [Fact]
    public void With_no_provider_Required_throws_Get_returns_default_and_Has_is_false()
    {
        var sp = RenderHarness.EmptyServices();
        var probe = new ContextProbe();
        var root = new StubComponent(() => [probe]);

        root.RenderAsLiveRoot(sp);

        Assert.False(probe.Has);
        Assert.Null(probe.GotOptional);
        Assert.True(probe.RequiredThrew);
    }

    [Fact]
    public void A_provided_null_resolves_as_null_distinct_from_a_missing_provider()
    {
        var sp = RenderHarness.EmptyServices();
        var probe = new ContextProbe();
        // A provider explicitly supplying a null reference: Has is true, the value is null, and
        // Required returns null rather than throwing — the "no provider" path.
        var root = new StubComponent(() =>
            Context.Provide<Theme?>(null)[probe]);

        root.RenderAsLiveRoot(sp);

        Assert.True(probe.Has);
        Assert.Null(probe.GotOptional);
        Assert.False(probe.RequiredThrew);
    }

    [Fact]
    public void A_value_type_propagates_to_its_consumer()
    {
        var sp = RenderHarness.EmptyServices();
        var probe = new IntProbe();
        var root = new StubComponent(() => Context.Provide(42)[probe]);

        root.RenderAsLiveRoot(sp);

        Assert.Equal(42, probe.Got);
    }

    [Fact]
    public void A_value_provided_as_a_concrete_type_is_consumed_by_its_interface()
    {
        var sp = RenderHarness.EmptyServices();
        var probe = new GreeterProbe();
        var root = new StubComponent(() =>
            Context.Provide(new EnGreeter())[probe]);

        root.RenderAsLiveRoot(sp);

        // requested IGreeter is assignable from the provider's declared EnGreeter.
        Assert.Equal("hi", probe.Greeting);
    }

    [Fact]
    public void Named_providers_of_the_same_type_resolve_independently()
    {
        var sp = RenderHarness.EmptyServices();
        var probe = new NamedProbe();
        var root = new StubComponent(() =>
            Context.Provide<string>("primary", "a")[
                Context.Provide<string>("secondary", "b")[probe]
            ]);

        root.RenderAsLiveRoot(sp);

        Assert.Equal("primary", probe.A);
        Assert.Equal("secondary", probe.B);
        Assert.Null(probe.Unnamed); // no nameless provider in scope
    }

    [Fact]
    public void A_provider_does_not_leak_to_a_sibling_outside_its_subtree()
    {
        var sp = RenderHarness.EmptyServices();
        var inner = new ContextProbe();
        var sibling = new ContextProbe();
        var root = new StubComponent(() =>
        [
            Context.Provide(new Theme("scoped"))[inner],
            sibling
        ]);

        root.RenderAsLiveRoot(sp);

        Assert.True(inner.Has); // inside the provider subtree
        Assert.False(sibling.Has); // stack popped before the sibling renders
    }

    [Fact]
    public void A_keyed_provider_forwards_its_key_to_the_first_child_element()
    {
        var sp = RenderHarness.EmptyServices();
        var root = new StubComponent(() =>
            Context.Provide(1, Key: "k1")[Div["body"]]);

        var html = root.RenderAsLiveRoot(sp);

        Assert.Contains("data-rask-key=\"k1\"", html);
    }

    [Fact]
    public void A_changed_value_rerenders_the_consumer_but_keeps_a_non_consumer_sibling_cached()
    {
        var sp = RenderHarness.EmptyServices();
        var consumer = new ThemeConsumer();
        var plain = new PlainChild();
        var host = new MutableThemeHost(new Theme("light"), consumer, plain);

        var html1 = host.RenderAsLiveRoot(sp);

        Assert.Contains("light", html1);
        Assert.Equal(1, consumer.RenderCount);
        Assert.Equal(1, plain.RenderCount);

        host.Theme = new Theme("dark");
        var html2 = host.RenderAsLiveRoot(sp);

        // The consumer read a context value, so it bypasses the render cache and re-runs to
        // observe the new value. The plain sibling has stable props and no context read, so it
        // stays cached.
        Assert.Contains("dark", html2);
        Assert.DoesNotContain("light", html2);
        Assert.Equal(2, consumer.RenderCount);
        Assert.Equal(1, plain.RenderCount);
    }

    [Fact]
    public void Gating_on_Has_marks_a_consumer_that_rerenders_with_its_provider()
    {
        // Context.Has<T>() must mark the caller a consumer just like Get<T>(), so a component that
        // gates purely on Has bypasses the render cache and re-runs when the provider re-renders —
        // otherwise it would stay cached and show stale UI when the value appears/changes.
        var sp = RenderHarness.EmptyServices();
        var consumer = new HasOnlyConsumer();
        var plain = new PlainChild();
        var host = new MutableThemeHost(new Theme("light"), consumer, plain);

        host.RenderAsLiveRoot(sp);

        Assert.Equal(1, consumer.RenderCount);
        Assert.Equal(1, plain.RenderCount);

        host.Theme = new Theme("dark");
        host.RenderAsLiveRoot(sp);

        Assert.Equal(2, consumer.RenderCount); // re-ran (consumer marked via Has)
        Assert.Equal(1, plain.RenderCount); // non-consumer sibling stays cached
    }

    [Fact]
    public void A_component_that_stops_reading_a_context_goes_back_to_the_render_cache()
    {
        var sp = RenderHarness.EmptyServices();
        var reader = new SometimesConsumer();
        var host = new MutableThemeHost(new Theme("light"), reader, new PlainChild());
        host.RenderAsLiveRoot(sp);
        reader.Reads = false;
        reader.MarkDirtyForFrame();
        host.RenderAsLiveRoot(sp);
        var before = reader.RenderCount;

        host.Theme = new Theme("dark");
        host.RenderAsLiveRoot(sp);

        Assert.Equal(before, reader.RenderCount);
        Assert.False(reader.ReadsAmbientStateInternal);
    }

    [Fact]
    public void Outside_a_render_Get_returns_default_and_Required_throws()
    {
        // No LiveRenderContext is active: the consumer-mark must no-op rather than NRE.
        Assert.Null(Context.Get<Theme>());
        Assert.False(Context.Has<Theme>());
        Assert.Throws<InvalidOperationException>(() => Context.Required<Theme>());
    }

    // ---- helpers ----

    private sealed record Theme(string Name);

    private interface IGreeter
    {
        string Hello();
    }

    private sealed class EnGreeter : IGreeter
    {
        public string Hello() => "hi";
    }

    [Fact]
    public void A_provider_is_gone_once_the_render_walk_ends()
    {
        var sp = RenderHarness.EmptyServices();
        var root = new StubComponent(() => Context.Provide<Theme>(new Theme("light"))[new ThemeConsumer()]);

        root.RenderAsLiveRoot(sp);

        Assert.Null(Context.Get<Theme>());
    }

    [Fact]
    public async Task A_task_started_during_the_walk_does_not_see_the_provider()
    {
        var sp = RenderHarness.EmptyServices();
        var reader = new BackgroundThemeReader();
        var root = new StubComponent(() => Context.Provide<Theme>(new Theme("light"))[reader]);

        root.RenderAsLiveRoot(sp);
        var seen = await reader.Read!;

        Assert.Null(seen);
    }

    // Context answers inside Render only: a value a background task needs is read in Render and passed in.
    private sealed class BackgroundThemeReader : Component
    {
        public Task<Theme?>? Read;

        protected override Component? Render()
        {
            Read = Task.Run(() => Context.Get<Theme>());
            return Span["x"];
        }
    }

    private sealed class ThemeConsumer : Component
    {
        public string? LastSeen;
        public int RenderCount;

        protected override Component? Render()
        {
            RenderCount++;
            var theme = Context.Required<Theme>();
            LastSeen = theme.Name;
            return Span[theme.Name];
        }
    }

    private sealed class SometimesConsumer : Component
    {
        public bool Reads = true;
        public int RenderCount;

        protected override Component? Render()
        {
            RenderCount++;
            return Span[Reads ? Context.Required<Theme>().Name : "not reading"];
        }
    }

    private sealed class PlainChild : Component
    {
        public int RenderCount;

        protected override Component? Render()
        {
            RenderCount++;
            return Span["plain"];
        }
    }

    private sealed class HasOnlyConsumer : Component
    {
        public int RenderCount;

        protected override Component? Render()
        {
            RenderCount++;
            return Span[Context.Has<Theme>() ? "has" : "none"];
        }
    }

    private sealed class ContextProbe : Component
    {
        public Theme? GotOptional;
        public bool Has;
        public bool RequiredThrew;

        protected override Component? Render()
        {
            Has = Context.Has<Theme>();
            GotOptional = Context.Get<Theme>();
            try
            {
                _ = Context.Required<Theme>();
            }
            catch (InvalidOperationException)
            {
                RequiredThrew = true;
            }

            return null;
        }
    }

    private sealed class IntProbe : Component
    {
        public int Got;

        protected override Component? Render()
        {
            Got = Context.Required<int>();
            return null;
        }
    }

    private sealed class GreeterProbe : Component
    {
        public string? Greeting;

        protected override Component? Render()
        {
            Greeting = Context.Required<IGreeter>().Hello();
            return null;
        }
    }

    private sealed class NamedProbe : Component
    {
        public string? A;
        public string? B;
        public string? Unnamed;

        protected override Component? Render()
        {
            A = Context.Get<string>("a");
            B = Context.Get<string>("b");
            Unnamed = Context.Get<string>();
            return null;
        }
    }

    private sealed class MutableThemeHost : Component
    {
        private readonly Component _consumer;
        private readonly Component _plain;
        public Theme Theme;

        public MutableThemeHost(Theme initial, Component consumer, Component plain)
        {
            Theme = initial;
            _consumer = consumer;
            _plain = plain;
        }

        protected override Component? Render()
        {
            var ctx = LiveRenderContext.Current!;
            var con = ctx.GetOrCreate(_ => _consumer);
            LiveRenderContext.NotifyParameters(con, false);
            var pl = ctx.GetOrCreate(_ => _plain);
            LiveRenderContext.NotifyParameters(pl, false);
            return Context.Provide(Theme)[con, pl];
        }
    }
}
