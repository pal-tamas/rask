using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Querying;

#pragma warning disable RASK019 // test-infra apps predate framework-managed <head>

namespace Rask.Wasm.Tests.Session;

// The browser host's side of a page that follows a source outside it: a render asked for while a dispatch renders
// is made inside it up to the budget, and one asked for past the budget is a render of its own after the dispatch,
// never dropped. A page that asks from every render is slowed, and its session goes on answering.
//
// Every point is chosen by the test from inside the page's own Render, and every request has been made before
// that Render returns, so nothing here depends on how fast the machine is.
[Collection("WasmSession")]
public sealed class FollowedSourceRenderTests : ResettingTestBase, IDisposable
{
    private readonly List<string> _painted = [];

    public FollowedSourceRenderTests()
        : base(LiveDiffMode.DisabledFull) =>
        JSInterop.AppliedFrames = _painted;

    public void Dispose() => JSInterop.AppliedFrames = null;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public async Task A_request_inside_every_render_of_a_dispatch_leaves_the_last_value_painted_without_another_event(int lastWalk)
    {
        var app = new FollowingApp();
        var (session, click) = await Open(app);
        app.Arm(walk =>
        {
            if (walk <= lastWalk)
            {
                app.FollowFromOutside(walk + 1);
            }
        });

        await session.DispatchAsync(Click(click));
        await WaitFor.True(() => LastPaint().Contains($"value {lastWalk + 1}.", StringComparison.Ordinal), "the last value to be painted");

        Assert.Contains("clicks 1.", LastPaint(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_inside_a_render_is_one_more_render_however_many_threads_made_it()
    {
        var app = new FollowingApp();
        var (session, click) = await Open(app);
        app.Arm(walk =>
        {
            if (walk == 1)
            {
                app.FollowFromOutside(7, threads: 16);
            }
        });

        await session.DispatchAsync(Click(click));

        Assert.Equal(2, app.Walks);
        Assert.Contains("value 7.", LastPaint(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_that_asks_for_a_render_from_every_render_is_slowed_and_its_session_still_answers()
    {
        var app = new FollowingApp();
        var pauses = new CountedPauses(RenderPace.Pause, () => app.Walks);
        var (session, click) = await Open(app, pauses);
        app.Arm(_ => app.StateHasChanged());

        await session.DispatchAsync(Click(click));
        await WaitFor.True(() => pauses.Count >= Pauses, "a page that goes on asking to be paused again and again");
        var betweenPauses = pauses.Between();
        await session.DispatchAsync(Click(click));
        app.Arm(static _ => { });

        Assert.All(betweenPauses, static renders => Assert.InRange(renders, 0, RendersARequestMayMake));
        Assert.Contains("clicks 2.", LastPaint(), StringComparison.Ordinal);
    }

    // What each render asked for reads again: the page that loops through its children's hooks, not through its Render.
    [Fact]
    public async Task A_page_whose_children_read_again_for_every_render_is_slowed_and_its_session_still_answers()
    {
        var app = new EchoingApp();
        var pauses = new CountedPauses(RenderPace.Pause, () => app.Renders);
        var (session, _) = NewSession(_ => app, services => services.AddSingleton<TimeProvider>(pauses), DiffMode);
        await session.InitialRenderAsync();

        await WaitFor.True(() => pauses.Count >= Pauses, "a page that goes on asking to be paused again and again");
        var betweenPauses = pauses.Between();
        app.Stop();
        await WaitFor.True(() => LastPaint().Contains("stopped", StringComparison.Ordinal), "the page as it was left");

        Assert.All(betweenPauses, static renders => Assert.InRange(renders, 0, RendersARequestMayMake));
    }

    // The page reads first, and is drawn when the rows are there.
    [Fact]
    public async Task A_save_draws_the_page_once_when_its_rows_have_landed()
    {
        var app = new RestockedApp();
        var (session, _) = NewSession(_ => app, static _ => { }, DiffMode);
        await session.InitialRenderAsync();
        await WaitFor.True(() => LastPaint().Contains("rows 1.", StringComparison.Ordinal) || app.Drew("rows 1."), "the first rows");
        var renders = app.Renders;

        QueryChanges.Saved([typeof(Restocked)], QueryChanges.Next(), Clock.Now);
        await WaitFor.True(() => LastPaint().Contains("rows 2.", StringComparison.Ordinal), "the rows of the save");

        Assert.Equal(1, app.Renders - renders);
    }

    // A dispatch, and a render asked for, renders at most three times.
    private const int RendersARequestMayMake = 3;

    // Enough of them that a row the first pause ended, and that began again, would show.
    private const int Pauses = 6;

    private string LastPaint()
    {
        lock (_painted)
        {
            return _painted.Count == 0 ? string.Empty : _painted[^1];
        }
    }

    private async Task<(WasmLiveSession Session, string Click)> Open(FollowingApp app, TimeProvider? clock = null)
    {
        var (session, _) = NewSession(_ => app, services => services.AddSingleton(clock ?? TimeProvider.System), DiffMode);
        var first = Encoding.UTF8.GetString(await session.InitialRenderAsync());
        var click = Regex.Match(
            first, "data-rask-on-click=..([^\"\\\\]+)", RegexOptions.None, TimeSpan.FromSeconds(1)).Groups[1].Value;
        return (session, click);
    }

    private static byte[] Click(string id) => Utf8($$"""{"id":"{{id}}","type":"click"}""");
}

// A page that draws a value something outside it sets, and counts its clicks.
[SkipFactory]
internal sealed class FollowingApp : Component
{
    private Action<int>? _onWalk;
    private int _walks;
    private int _value;
    private int _clicks;

    /// <summary>How many times the page has rendered since <see cref="Arm" />.</summary>
    public int Walks => Volatile.Read(ref _walks);

    /// <summary>Counts renders from one, and runs <paramref name="onWalk" /> as each ends.</summary>
    public void Arm(Action<int> onWalk)
    {
        Volatile.Write(ref _walks, 0);
        Volatile.Write(ref _onWalk, onWalk);
    }

    /// <summary>
    ///     Sets the value and asks for a render from <paramref name="threads" /> threads at once, none of them
    ///     the caller's, and returns when all of them have.
    /// </summary>
    public void FollowFromOutside(int value, int threads = 4)
    {
        Volatile.Write(ref _value, value);
        var asking = Enumerable.Range(0, threads).Select(_ => new Thread(StateHasChanged)).ToArray();
        foreach (var thread in asking)
        {
            thread.Start();
        }

        foreach (var thread in asking)
        {
            thread.Join();
        }
    }

    protected override string? HtmlLang => null;

    protected override Component? Render()
    {
        Component drawn = Main[
            P[$"value {Volatile.Read(ref _value)}."],
            P[$"clicks {_clicks}."],
            Button.OnClick(() => _clicks++)["count"]
        ];

        // After the page has read what it draws: whatever changes now is the next render's to show.
        Volatile.Read(ref _onWalk)?.Invoke(Interlocked.Increment(ref _walks));
        return drawn;
    }
}

/// <summary>A page that hands its two children something new to read by in every render, until it is told to stop.</summary>
internal sealed partial class EchoingApp : Component
{
    private volatile object? _always;
    private int _renders;

    /// <summary>How many times the page has rendered.</summary>
    public int Renders => Volatile.Read(ref _renders);

    /// <summary>Hands the children the same thing from now on, and draws that.</summary>
    public void Stop()
    {
        _always = new object();
        StateHasChanged();
    }

    protected override string? HtmlLang => null;

    protected override Component? Render()
    {
        Interlocked.Increment(ref _renders);
        return Main[
            P[_always is null ? "going" : "stopped"],
            Echoing.Key("driver").Asked(_always ?? new object()),
            Echoing.Key("vehicle").Asked(_always ?? new object())
        ];
    }
}

internal sealed class Restocked;

/// <summary>A page over a query whose answer comes between two renders.</summary>
internal sealed partial class RestockedApp : Component
{
    private int _reads;
    private int _renders;
    private volatile string? _drawn;

    private Query<int> Rows => Query(new QuerySite([typeof(Restocked)], null), async _ =>
    {
        var rows = Interlocked.Increment(ref _reads);
        await BetweenRenders();
        return rows;
    });

    /// <summary>How many times the page has rendered.</summary>
    public int Renders => Volatile.Read(ref _renders);

    /// <summary>Whether the last render drew <paramref name="text" />.</summary>
    public bool Drew(string text) => string.Equals(_drawn, text, StringComparison.Ordinal);

    protected override string? HtmlLang => null;

    protected override Component? Render()
    {
        Interlocked.Increment(ref _renders);
        _drawn = $"rows {Rows.Data}.";
        return Main[_drawn];
    }

    private async Task BetweenRenders()
    {
        var session = (LiveSessionBase)RenderHandle!;
        do
        {
            await Task.Delay(1);
        }
        while (session.InHandlerScope);
    }
}

/// <summary>Reads again whenever it is handed something new.</summary>
internal sealed partial class Echoing : Component
{
    public object? Asked { get; set; }

    // As an answer mostly does, it comes once the render that asked is over: between renders, inside none.
    protected override async Task OnUpdated()
    {
        var session = (LiveSessionBase)RenderHandle!;
        do
        {
            await Task.Delay(1);
        }
        while (session.InHandlerScope);
    }

    protected override Component? Render() => P["read"];
}
