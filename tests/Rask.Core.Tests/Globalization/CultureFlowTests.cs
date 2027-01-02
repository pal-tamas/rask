using System.Globalization;
using Rask.Core.Globalization;
using Rask.Core.Live;
using Rask.Values;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories

namespace Rask.Core.Tests.Globalization;

using static Rask.Markup;

// The culture reaches a render because the walk ASKS the session for it, never because it flowed there.
// These tests pin that down, including the case that rules out every propagation-based design.
[Collection(CultureCollection.Name)]
public partial class CultureFlowTests : IDisposable
{
    private static readonly CultureInfo Hungarian = CultureInfo.GetCultureInfo("hu-HU");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    private readonly IDisposable _cultures = RaskCulture.UseInFlow(true);

    public void Dispose()
    {
        _cultures.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    [RestoreCulture]
    public void A_render_reads_the_sessions_culture_not_the_threads()
    {
        // The thread says German; the session says Hungarian. The session wins, because the walk reads
        // the handle rather than the ambient value.
        CultureInfo.CurrentCulture = German;

        var probe = new CultureProbe();
        probe.RenderHandle = new FixedCultureHandle(Hungarian);

        using var ctx = LiveRenderContext.Begin(probe);
        probe.ToHtml();

        Assert.Equal(Hungarian, probe.Seen);
    }

    [Fact]
    [RestoreCulture]
    public void A_render_pins_the_ambient_culture_for_code_that_cannot_be_routed_through_Rask()
    {
        // BsDataGrid's sort is the real case: comparing two strings reaches Comparer<T>.Default and so a
        // linguistic comparison under the CURRENT culture, with no seam to intercept. The pin is what
        // makes that follow the session.
        CultureInfo.CurrentCulture = German;

        var probe = new AmbientProbe();
        probe.RenderHandle = new FixedCultureHandle(Hungarian);

        using (var ctx = LiveRenderContext.Begin(probe))
        {
            probe.ToHtml();
        }

        Assert.Equal(Hungarian, probe.SeenAmbient);

        // And the walk gives the thread back what it borrowed.
        Assert.Equal(German, CultureInfo.CurrentCulture);
    }

    [Fact]
    [RestoreCulture]
    public void The_culture_survives_a_suppressed_execution_context_flow()
    {
        // THE test for this design. LifecycleSyncContext deliberately calls ExecutionContext.SuppressFlow()
        // so a continuation cannot inherit InHandlerScope. Since .NET Core, CultureInfo.CurrentCulture
        // lives in an AsyncLocal riding that same ExecutionContext — so a culture that had to FLOW to the
        // continuation's render would be lost exactly there, and so would an AsyncLocal of our own.
        //
        // Reproduce that hostile environment literally, then render inside it.
        CultureInfo.CurrentCulture = German;

        var probe = new CultureProbe();
        probe.RenderHandle = new FixedCultureHandle(Hungarian);

        CultureInfo? seenInsideSuppressedFlow = null;
        CultureInfo? ambientInsideSuppressedFlow = null;
        var done = new ManualResetEventSlim();

        using (ExecutionContext.SuppressFlow())
        {
            _ = Task.Run(() =>
            {
                try
                {
                    // Negative control, sampled BEFORE the render pins anything. If this came back as
                    // German the suppression would not be doing what the test claims, and the assertion
                    // below would be passing for the wrong reason — a culture that flowed rather than
                    // one that was fetched.
                    ambientInsideSuppressedFlow = CultureInfo.CurrentCulture;

                    using var ctx = LiveRenderContext.Begin(probe);
                    probe.ToHtml();
                    seenInsideSuppressedFlow = probe.Seen;
                }
                finally
                {
                    done.Set();
                }
            }, TestContext.Current.CancellationToken);
        }

        Assert.True(done.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "the suppressed-flow render never completed");

        Assert.False(
            German.Equals(ambientInsideSuppressedFlow),
            "ExecutionContext flow was not actually suppressed, so this test proves nothing");

        // Fetched from the session, across a boundary nothing can flow over.
        Assert.Equal(Hungarian, seenInsideSuppressedFlow);
    }

    [Fact]
    [RestoreCulture]
    public void Reading_the_culture_marks_the_component_as_depending_on_ambient_state()
    {
        // Without this mark the clean-subtree render cache would keep serving a subtree rendered in the
        // previous language after a switch. It lives inside RaskCulture.Current precisely so a component
        // author cannot forget it.
        var reader = new CultureProbe();
        reader.RenderHandle = new FixedCultureHandle(Hungarian);
        using (var ctx = LiveRenderContext.Begin(reader))
        {
            reader.ToHtml();
        }

        Assert.True(reader.ReadsAmbientStateInternal);

        var ignorer = new PlainProbe();
        ignorer.RenderHandle = new FixedCultureHandle(Hungarian);
        using (var ctx = LiveRenderContext.Begin(ignorer))
        {
            ignorer.ToHtml();
        }

        Assert.False(ignorer.ReadsAmbientStateInternal);
    }

    [Fact]
    [RestoreCulture]
    public void One_walk_renders_in_one_culture_even_if_the_session_changes_mid_flight()
    {
        // The context snapshots the culture in its constructor. A handler switching language while a
        // walk is in progress must not produce a half-translated page.
        var handle = new MutableCultureHandle(Hungarian);
        var probe = new TwiceReadingProbe(() => handle.Culture = German);
        probe.RenderHandle = handle;

        using var ctx = LiveRenderContext.Begin(probe);
        probe.ToHtml();

        Assert.Equal(Hungarian, probe.First);
        Assert.Equal(Hungarian, probe.Second);
    }

    [Fact]
    [RestoreCulture]
    public void A_components_culture_is_a_Culture_and_names_a_culture_as_everywhere_else()
    {
        // One concept, one name: inside a component `Culture.Hu` is Hungarian, as in Program.cs, and `Culture` is the
        // session's — carrying the very CultureInfo the page formats with.
        var probe = new NamedCultureProbe();
        probe.RenderHandle = new FixedCultureHandle(Hungarian);

        using (var ctx = LiveRenderContext.Begin(probe))
        {
            probe.ToHtml();
        }

        Assert.Equal(Culture.HuHU, probe.Seen);
        Assert.Same(Hungarian, probe.Seen?.Info);
        Assert.True(probe.SpeaksHungarian);
        Assert.True(probe.ReadsAmbientStateInternal);
    }

    [Fact]
    [RestoreCulture]
    public void The_invariant_culture_reads_as_English_and_still_formats_as_itself()
    {
        var probe = new NamedCultureProbe();
        probe.RenderHandle = new FixedCultureHandle(CultureInfo.InvariantCulture);

        using (var ctx = LiveRenderContext.Begin(probe))
        {
            probe.ToHtml();
        }

        Assert.Equal(Culture.En, probe.Seen);
        Assert.Same(CultureInfo.InvariantCulture, probe.Seen?.Info);
    }

    // A session of an app that names its languages: what a walk reads even where the flow that enabled them is not.
    private sealed class FixedCultureHandle(CultureInfo culture) : IRenderHandle
    {
        public Task RequestRender() => Task.CompletedTask;

        CultureInfo IRenderHandle.Culture => culture;
        CultureInfo IRenderHandle.UICulture => culture;
        bool IRenderHandle.HasCulture => true;
    }

    private sealed class MutableCultureHandle(CultureInfo culture) : IRenderHandle
    {
        public CultureInfo Culture { get; set; } = culture;

        public Task RequestRender() => Task.CompletedTask;

        CultureInfo IRenderHandle.Culture => Culture;
        CultureInfo IRenderHandle.UICulture => Culture;
    }

    private sealed class CultureProbe : Component
    {
        public CultureInfo? Seen { get; private set; }

        protected override Component Render()
        {
            Seen = Culture.Info;
            return Div["x"];
        }
    }

    private sealed class NamedCultureProbe : Component
    {
        public Culture? Seen { get; private set; }

        public bool SpeaksHungarian { get; private set; }

        protected override Component Render()
        {
            Seen = Culture;
            SpeaksHungarian = Culture.Language == Culture.Hu.Language;
            return Div["x"];
        }
    }

    private sealed class AmbientProbe : Component
    {
        public CultureInfo? SeenAmbient { get; private set; }

        protected override Component Render()
        {
            // Deliberately NOT through Rask — this is the code the pin exists for.
            SeenAmbient = CultureInfo.CurrentCulture;
            return Div["x"];
        }
    }

    private sealed class PlainProbe : Component
    {
        protected override Component Render() => Div["x"];
    }

    private sealed class TwiceReadingProbe(Action between) : Component
    {
        public CultureInfo? First { get; private set; }
        public CultureInfo? Second { get; private set; }

        protected override Component Render()
        {
            First = Culture.Info;
            between();
            Second = Culture.Info;
            return Div["x"];
        }
    }
}
