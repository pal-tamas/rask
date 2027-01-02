using Rask.Core.Live;

#pragma warning disable RASK014 // the tests need the very instance they hand to the render context

namespace Rask.Core.Tests.Builder;

// A joined class reports a prop change only when the FINAL list differs from the one the last render ended
// with. The first `.Class("a")` of a pass always differs from last pass's "a b", so judging each write on its
// own would dirty the component on every render: its update hook would run and the render cache would miss.
internal sealed partial class JoinedLeaf : Component
{
    public string? Class { get; set; }

    internal int PropsChanges;
    internal int Renders;

    protected override Task OnUpdated()
    {
        PropsChanges++;
        return Task.CompletedTask;
    }

    protected override Component? Render()
    {
        Renders++;
        return Span.Class(Class)["x"];
    }
}

internal sealed partial class JoinedHost : Component
{
    internal string Second = "b";
    internal bool KeyInTheMiddle;
    internal JoinedLeaf? Leaf;

    protected override Component? Render() =>
        Div[Leaf = KeyInTheMiddle
            ? JoinedLeaf.Class("a").Key(1).Class(Second)
            : JoinedLeaf.Class("a").Class(Second)];
}

// Many siblings in one Render(), each with its own joined class: the drain settles all of their watches together,
// and a change on one of them must still be told to that one alone.
internal sealed partial class JoinedSiblingsHost : Component
{
    internal string[] Seconds = ["b", "b", "b"];
    internal JoinedLeaf[] Leaves = new JoinedLeaf[3];

    protected override Component? Render()
    {
        var leaves = new Component[Seconds.Length];
        for (var i = 0; i < leaves.Length; i++)
        {
            leaves[i] = Leaves[i] = JoinedLeaf.Class("a").Key(i).Class(Seconds[i]);
        }

        return Div[leaves];
    }
}

// A big table built in one Render(): every cell opens a class watch on its first render.
internal sealed partial class WatchedTableHost : Component
{
    internal int Rows;

    protected override Component? Render() =>
        Table[Tbody[Enumerable.Range(0, Rows).Select(i => Tr.Key(i)[Cells()])]];

    private static Component[] Cells()
    {
        var cells = new Component[10];
        for (var c = 0; c < cells.Length; c++)
        {
            cells[c] = Td.Class("p-2").Class("truncate")["x"];
        }

        return cells;
    }
}

public class ClassJoinChangeTests
{
    private static string RenderLive(Component host, IServiceProvider sp)
    {
        using var ctx = LiveRenderContext.Begin(host, sp);
        var resolved = ctx.GetOrCreate(_ => host);
        LiveRenderContext.NotifyParameters(resolved, propsChanged: true);
        return resolved.ToHtml();
    }

    [Fact]
    public void A_joined_class_that_ends_where_it_did_last_render_reports_no_change()
    {
        var sp = RenderHarness.EmptyServices();
        var host = new JoinedHost();

        for (var i = 0; i < 6; i++)
        {
            RenderLive(host, sp);
        }

        Assert.Equal(1, host.Leaf!.PropsChanges);
        Assert.Equal(1, host.Leaf.Renders);
    }

    [Fact]
    public void A_joined_class_whose_second_part_moves_reports_the_change_once()
    {
        var sp = RenderHarness.EmptyServices();
        var host = new JoinedHost();
        RenderLive(host, sp);
        host.Second = "c";

        var html = RenderLive(host, sp);
        RenderLive(host, sp);

        Assert.Contains("<span class=\"a c\">", html, StringComparison.Ordinal);
        Assert.Equal(2, host.Leaf!.PropsChanges);
        Assert.Equal(2, host.Leaf.Renders);
    }

    [Fact]
    public void A_joined_class_split_around_Key_reports_no_change_when_it_ends_the_same()
    {
        var sp = RenderHarness.EmptyServices();
        var host = new JoinedHost { KeyInTheMiddle = true };

        for (var i = 0; i < 6; i++)
        {
            RenderLive(host, sp);
        }

        Assert.Equal(1, host.Leaf!.PropsChanges);
        Assert.Equal(1, host.Leaf.Renders);
    }

    [Fact]
    public void Of_many_joined_siblings_only_the_one_whose_class_moved_reports_a_change()
    {
        var sp = RenderHarness.EmptyServices();
        var host = new JoinedSiblingsHost();
        RenderLive(host, sp);
        host.Seconds = ["b", "c", "b"];

        var html = RenderLive(host, sp);

        Assert.Contains("<span class=\"a c\" data-rask-key=\"1\">", html, StringComparison.Ordinal);
        Assert.Equal([1, 2, 1], host.Leaves.Select(l => l.PropsChanges));
        Assert.Equal([1, 2, 1], host.Leaves.Select(l => l.Renders));
    }

    // Each cell's watch was settled by a scan of every watch the render opened, so a first render of n cells looked
    // at n x n entries: 2,500 cells about three million, 20,000 about two hundred million. Linear is a few per cell.
    [Theory]
    [InlineData(250)]
    [InlineData(2_000)]
    public void A_first_render_of_a_big_table_looks_at_each_class_watch_a_few_times_not_once_per_cell(int rows)
    {
        var sp = RenderHarness.EmptyServices();
        var host = new WatchedTableHost { Rows = rows };
        using var visits = BuilderRuntime.CountClassWatchVisits();

        RenderLive(host, sp);

        var cells = rows * 10;
        Assert.InRange(visits.Visits, cells, 4L * cells);
    }

    // Counted on the thread a render ran on, the measure read zero for a render that ran on another and took in what a
    // render of another test left on this one. The count is the flow's, wherever its renders run.
    [Fact]
    public async Task A_render_on_another_thread_counts_for_the_flow_that_asked_and_not_for_another()
    {
        var sp = RenderHarness.EmptyServices();
        using var visits = BuilderRuntime.CountClassWatchVisits();

        await Task.Run(() => RenderLive(new WatchedTableHost { Rows = 50 }, sp), TestContext.Current.CancellationToken);
        var ours = visits.Visits;
        Task<string> unflowed;
        using (ExecutionContext.SuppressFlow())
        {
            unflowed = Task.Run(() => RenderLive(new WatchedTableHost { Rows = 50 }, sp), TestContext.Current.CancellationToken);
        }
        await unflowed;

        Assert.InRange(ours, 500, 4L * 500);
        Assert.Equal(ours, visits.Visits);
    }
}
