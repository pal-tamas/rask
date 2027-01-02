using Rask.Core;
using Rask.Core.Live;
using Rask.Core.Routing;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.Tests.Infrastructure;

/// <summary>
///     The app a stale page was reported from: a layout whose header holds a keyed component that follows a
///     singleton's event, above the Outlet, and a list page that follows it too, whose filter goes to its own
///     address with a new query and whose rows are read in <c>OnUpdated</c>.
/// </summary>
public sealed partial class BoardApp : Component
{
    protected override Component? HeadAssets => Markup.Title["board"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

/// <summary>
///     The singleton the pages follow. Its event is raised by the test from threads of its own, as a
///     background poller raises it: synchronously, from several threads at once, with no dispatcher.
/// </summary>
public sealed class PrinterBoard
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource> _ticks = new();
    private TaskCompletionSource? _held;
    private Action<int>? _onWalk;
    private Action<int>? _onNoticesWalk;
    private int _walks;
    private int _noticesWalks;
    private int _value;

    public event Action? Changed;

    /// <summary>What every follower draws.</summary>
    public int Value => Volatile.Read(ref _value);

    /// <summary>How many times the list page has rendered since <see cref="Arm" />.</summary>
    public int Walks => Volatile.Read(ref _walks);

    /// <summary>How many times the header's follower has rendered since <see cref="Arm" />.</summary>
    public int NoticesWalks => Volatile.Read(ref _noticesWalks);

    /// <summary>How many times the page that asks for a render from every render has rendered.</summary>
    public int RunawayRenders;

    /// <summary>How many times the page whose children read again for every render has rendered.</summary>
    public int EchoRenders;

    /// <summary>How many reads its children have made.</summary>
    public int EchoReads;

    /// <summary>Run by the filter's handler before it navigates.</summary>
    public Action? InHandler { get; set; }

    /// <summary>
    ///     Counts the list page's renders and the header follower's from one, and runs <paramref name="onWalk" />
    ///     inside each of the page's and <paramref name="onNoticesWalk" /> inside each of the follower's.
    /// </summary>
    public void Arm(Action<int> onWalk, Action<int>? onNoticesWalk = null)
    {
        Volatile.Write(ref _walks, 0);
        Volatile.Write(ref _noticesWalks, 0);
        Volatile.Write(ref _onNoticesWalk, onNoticesWalk);
        Volatile.Write(ref _onWalk, onWalk);
    }

    /// <summary>Called by the header's follower from its <c>Render</c>.</summary>
    public void NoticesWalked()
    {
        var walk = Interlocked.Increment(ref _noticesWalks);
        Volatile.Read(ref _onNoticesWalk)?.Invoke(walk);
    }

    /// <summary>Called by the list page as its <c>Render</c> ends: the walk is past the header, and the page has read its state.</summary>
    public void Walked()
    {
        var walk = Interlocked.Increment(ref _walks);
        Volatile.Read(ref _onWalk)?.Invoke(walk);
    }

    /// <summary>
    ///     Sets the value and raises the event from <paramref name="threads" /> threads at once, none of them
    ///     the caller's, and returns when all of them have.
    /// </summary>
    /// <param name="value">What the followers draw from here on.</param>
    /// <param name="threads">How many threads raise it.</param>
    /// <param name="raised">Run by each thread once its raise has returned.</param>
    public void Burst(int value, int threads = 4, Action? raised = null)
    {
        Volatile.Write(ref _value, value);
        OnThreadsOfTheirOwn(threads, () =>
        {
            Changed?.Invoke();
            raised?.Invoke();
        });
    }

    /// <summary>Holds every read from now until <see cref="ReleaseFromOutside" />.</summary>
    public void Hold() => _held = new TaskCompletionSource();

    /// <summary>
    ///     Lets the held read go from a thread of its own. Its continuations run on that thread, so the page
    ///     has its rows and has asked for its render by the time this returns.
    /// </summary>
    public void ReleaseFromOutside()
    {
        if (Interlocked.Exchange(ref _held, null) is { } held)
        {
            OnThreadsOfTheirOwn(1, held.SetResult);
        }
    }

    /// <summary>Holds the reads of push <paramref name="value" /> until the source returned is completed.</summary>
    public TaskCompletionSource HoldTick(int value) =>
        _ticks.GetOrAdd(value, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    public async Task Tick(int value)
    {
        await Task.Yield();
        if (_ticks.TryGetValue(value, out var held))
        {
            await held.Task;
        }
    }

    public async Task<string[]> Rows(string? from)
    {
        if (_held is { } held)
        {
            await held.Task.ConfigureAwait(false);
        }

        return [.. Enumerable.Range(1, 3).Select(n => $"row {n} from {from ?? "ever"}.")];
    }

    private static void OnThreadsOfTheirOwn(int count, Action work)
    {
        var threads = Enumerable.Range(0, count).Select(_ => new Thread(() => work())).ToArray();
        foreach (var thread in threads)
        {
            thread.Start();
        }

        foreach (var thread in threads)
        {
            thread.Join();
        }
    }
}

[Route("/board")]
public sealed partial class BoardLayout : Component
{
    protected override Component? Render() =>
    [
        Header[BoardNotices.Key("notices")],
        Main[Outlet],
    ];
}

/// <summary>The header's follower: there on every page of the layout, so it survives every navigation.</summary>
public sealed partial class BoardNotices(PrinterBoard board) : Component
{
    protected override Task OnMount()
    {
        board.Changed += StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        board.Changed -= StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Component? Render()
    {
        board.NoticesWalked();
        return P.Id("notices")[$"notices {board.Value}."];
    }
}

/// <summary>The list: its filter is in its address, and its rows are read when the address changes.</summary>
[Route("list")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardListPage(PrinterBoard board) : Component
{
    private string[]? _rows;

    [QueryParam]
    public string? From { get; set; }

    protected override Task OnMount()
    {
        board.Changed += StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        board.Changed -= StateHasChanged;
        return Task.CompletedTask;
    }

    protected override async Task OnUpdated()
    {
        var asked = From;
        var rows = await board.Rows(asked);
        if (asked == From)
        {
            _rows = rows;
        }
    }

    protected override Component? Render()
    {
        Component drawn =
        [
            Button.Id("filter").OnClick(Filter)["filter"],
            P.Id("page")[$"page {board.Value}."],
            Ul.Id("rows")[(_rows ?? []).Select(static row => (Component)Li.Key(row)[row]).ToArray()],
        ];

        // After the page has read what it draws: whatever the test changes now is the next render's to show.
        board.Walked();
        return drawn;
    }

    private void Filter()
    {
        board.InHandler?.Invoke();
        Go.With("from", "october");
    }
}

/// <summary>A page that asks for a render from every render.</summary>
[Route("runaway")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardRunawayPage(PrinterBoard board) : Component
{
    protected override Component? Render()
    {
        var renders = Interlocked.Increment(ref board.RunawayRenders);
        StateHasChanged();
        return P.Id("runaway")[$"runaway {renders}."];
    }
}

/// <summary>
///     A page that hands each of its two children something new in every render, and is drawn whenever one of them is: an
///     editor whose two selects are handed another filter by every render their own answers make.
/// </summary>
[Route("echo")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardEchoPage(PrinterBoard board) : Component
{
    protected override bool BypassRenderCache => true;

    protected override Component? Render()
    {
        var renders = Interlocked.Increment(ref board.EchoRenders);
        return [P.Id("echo")[$"echo {renders}."], BoardEcho.Key("driver").Asked(new object()), BoardEcho.Key("vehicle").Asked(new object())];
    }
}

/// <summary>Reads again whenever it is handed something new, and is drawn once its read is back.</summary>
public sealed partial class BoardEcho(PrinterBoard board) : Component
{
    /// <summary>What it reads by.</summary>
    public object? Asked { get; set; }

    protected override async Task OnUpdated()
    {
        Interlocked.Increment(ref board.EchoReads);

        // As a database's answer mostly does, it comes once the render that asked is over: between renders, inside none.
        await BetweenRenders.Of(RenderHandle!);

        // Asked for in so many words as well, as pages do: it is the hook's asking all the same, and nobody else's.
        StateHasChanged();
        await Task.Yield();
    }

    protected override Component? Render() => P["read"];
}

/// <summary>A live page: drawn by every push of a source it follows, each of which its child reads.</summary>
[Route("ticks")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardTicksPage(PrinterBoard board) : Component
{
    protected override Task OnMount()
    {
        board.Changed += StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        board.Changed -= StateHasChanged;
        return Task.CompletedTask;
    }

    protected override Component? Render() => BoardTick.Key("tick").Value(board.Value);
}

/// <summary>Reads each push it is handed, and shows it once read.</summary>
public sealed partial class BoardTick(PrinterBoard board) : Component
{
    private int _read;

    /// <summary>The push.</summary>
    public int? Value { get; set; }

    protected override async Task OnUpdated()
    {
        var value = Value ?? 0;
        await board.Tick(value);

        // The read for the push before may still be under way, and come back last: the older answer is not shown over the newer.
        if (value == (Value ?? 0))
        {
            _read = value;
        }
    }

    protected override Component? Render() => P.Id("tick")[$"read {_read}."];
}

/// <summary>A page that waits a moment after every render and then asks for the next, in so many words.</summary>
[Route("after-render")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardAfterRenderPage(PrinterBoard board) : Component
{
    protected override async Task OnRendered()
    {
        // Between renders, inside none: what it asks for is left behind by no scope.
        await BetweenRenders.Of(RenderHandle!);
        StateHasChanged();
    }

    protected override Component? Render() => P.Id("after")[$"after {Interlocked.Increment(ref board.EchoRenders)}."];
}

/// <summary>The same from twenty components, each answered in its own time: the asks of one render are spread over the next ones.</summary>
[Route("after-render-many")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardAfterRenderManyPage(PrinterBoard board) : Component
{
    protected override bool BypassRenderCache => true;

    protected override Component? Render()
    {
        Interlocked.Increment(ref board.EchoRenders);
        return Ul[Enumerable.Range(0, 20).Select(static n => (Component)BoardAfterRender.Key(n).Late(n)).ToArray()];
    }
}

/// <summary>Waits after every render, the longer the later it stands, and asks for the next.</summary>
public sealed partial class BoardAfterRender : Component
{
    /// <summary>How many milliseconds later than the first it is answered.</summary>
    public int? Late { get; set; }

    protected override async Task OnRendered()
    {
        await BetweenRenders.Of(RenderHandle!);
        await Task.Delay(Late ?? 0);
        StateHasChanged();
    }

    protected override Component? Render() => Li["waits"];
}

/// <summary>A page that asks for one more render after the first, and for no other.</summary>
[Route("after-render-once")]
[ParentRoute(typeof(BoardLayout))]
public sealed partial class BoardAfterRenderOncePage : Component
{
    private string? _asked;

    [QueryParam]
    public string? N { get; set; }

    protected override async Task OnRendered()
    {
        await BetweenRenders.Of(RenderHandle!);
        if (_asked != N)
        {
            _asked = N;
            StateHasChanged();
        }
    }

    protected override Component? Render() => P[$"once {N}"];
}

/// <summary>Waits until a session has nothing in hand: what a page awaits to be answered between its renders.</summary>
internal static class BetweenRenders
{
    /// <summary>Completes, on a thread of its own, once the page's session is neither rendering nor handling anything.</summary>
    public static async Task Of(IRenderHandle page)
    {
        do
        {
            await Task.Delay(1).ConfigureAwait(false);
        }
        while (((LiveSessionBase)page).InHandlerScope);
    }
}
