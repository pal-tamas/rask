using System.Collections.Concurrent;
using System.Net.WebSockets;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Diagnostics;
using Rask.Core.Live;
using Rask.Core.Querying;
using Rask.Server.Tests.Infrastructure;

#pragma warning disable RASK019 // test-infra app predates framework-managed <head>

namespace Rask.Server.Tests.Live;

/// <summary>
///     A save made elsewhere draws an open page once: what the page reads is read again first, and the page is drawn when the
///     rows are there — in the page's turn, for a reader who is still there and still signed in.
/// </summary>
public sealed class ReadBeforeDrawingTests
{
    [Fact]
    public async Task A_save_draws_an_open_page_once_when_its_rows_have_landed()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        const int saves = 5;

        for (var save = 1; save <= saves; save++)
        {
            var answer = shelf.HoldNextAnswer();
            shelf.Save(save);
            await page.HasRead(save);
            answer.SetResult();
            await page.Until($"rows {save}.");
            await page.IsQuiet();
        }

        await page.HasDrawn("rows 1.", "rows 2.", "rows 3.", "rows 4.", "rows 5.");
        Assert.Equal(saves, shelf.Reads - page.ReadsBefore);
    }

    [Fact]
    public async Task A_page_that_shows_a_read_on_its_way_is_drawn_as_the_read_begins_and_again_when_it_lands()
    {
        using var host = CreateHost();
        host.Services.GetRequiredService<Shelf>().ShowsFetching = true;
        using var page = await OpenAsync(host);
        var answer = page.Shelf.HoldNextAnswer();

        page.Shelf.Save(1);
        var reading = await page.Until("reading.");
        answer.SetResult();
        var landed = await page.Until("rows 1.");

        Assert.Contains("rows 0.", reading, StringComparison.Ordinal);
        Assert.DoesNotContain("reading.", landed, StringComparison.Ordinal);
    }

    // The save's notice comes on the saver's thread while the page's own code is halfway through: it does not wait for it,
    // and the read it leaves behind does.
    [Fact]
    public async Task What_a_save_has_a_page_read_is_read_in_the_pages_turn()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;

        SaveHalfwayThroughAChange(page.Session, shelf);
        await page.Until("rows 1.");

        Assert.Equal("left 1 right 1", shelf.AskedWith);
    }

    // Whatever lies between two saves, the reader ends on the newer rows, never sees the older after them, and is shown nothing
    // again that is on screen already: each test below holds the page at one place and saves there.
    [Fact]
    public async Task A_save_made_while_the_read_for_another_is_on_its_way_is_read_after_it()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var (first, second) = (shelf.HoldNextAnswer(), shelf.HoldNextAnswer());

        shelf.Save(1);
        await page.HasRead(1);
        shelf.Save(2);
        first.SetResult();
        await page.Until("rows 1.");
        await page.HasRead(2);
        second.SetResult();
        await page.Until("rows 2.");

        await page.HasDrawn("rows 1.", "rows 2.");
    }

    [Fact]
    public async Task A_read_answered_in_the_draw_that_began_it_is_shown_by_that_draw()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var first = shelf.HoldNextAnswer();
        shelf.Save(1);
        await page.HasRead(1);
        shelf.Save(2);
        shelf.BeforeItDrawsTheRows = () => SpinWait.SpinUntil(() => page.Shown.Holds(2), LiveFrames.HangCeiling);

        first.SetResult();
        var shown = await page.Until("rows 2.");

        await page.IsQuiet();
        Assert.DoesNotContain("rows 1.", shown, StringComparison.Ordinal);
        Assert.All(shelf.Drawings, static drawn => Assert.Equal("rows 2.", drawn));
        Assert.InRange(shelf.Drawings.Count, 1, 2);
    }

    // The page's lock is held while a read is started, as it is for a handler, and no handler is running.
    [Fact]
    public async Task A_save_made_as_the_read_for_another_begins_draws_nothing_of_its_own()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var (first, second) = (shelf.HoldNextAnswer(), shelf.HoldNextAnswer());
        shelf.AsItReads = () => OnAThreadOfItsOwn(() => shelf.Save(2));

        shelf.Save(1);
        await page.HasRead(1);
        await page.Ws.SettledAsync();
        first.SetResult();
        await page.Until("rows 1.");
        second.SetResult();
        await page.Until("rows 2.");

        await page.HasDrawn("rows 1.", "rows 2.");
    }

    [Fact]
    public async Task A_save_made_between_a_reads_end_and_its_draw_is_read_by_that_draw()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var (first, second) = (shelf.HoldNextAnswer(), shelf.HoldNextAnswer());
        shelf.Save(1);
        await page.HasRead(1);

        await page.Session.Lock.WaitAsync(TestContext.Current.CancellationToken);
        first.SetResult();
        await WaitFor.True(() => page.Shown.OwesItsRender, "the first save's rows have landed and wait to be drawn");
        shelf.Save(2);
        page.Session.Lock.Release();
        await page.Until("rows 1.");
        await page.HasRead(2);
        second.SetResult();
        await page.Until("rows 2.");

        await page.HasDrawn("rows 1.", "rows 2.");
    }

    // Drawn first, as the page's pace counts it: never the older rows after the newer.
    [Fact]
    public async Task A_save_made_while_the_page_draws_another_is_shown_after_it()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        shelf.OnceItDrewTheRows = () => OnAThreadOfItsOwn(() => shelf.Save(2));

        shelf.Save(1);
        await page.Until("rows 2.");

        await page.IsQuiet();
        Assert.Equal(["rows 1.", "rows 2."], shelf.Drawings.Distinct());
        Assert.Equal(shelf.Drawings.Order(StringComparer.Ordinal), shelf.Drawings);
    }

    [Fact]
    public async Task A_page_whose_rows_are_saved_at_every_draw_is_slowed()
    {
        var heard = new ConcurrentQueue<RaskDiagnosticEvent>();
        using var capture = RaskDiagnostics.Capture(heard.Enqueue);
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        shelf.OnceItDrewTheRows = SaveAgain;

        shelf.Save(1);

        await WaitFor.True(() => heard.Any(static e => e.Message.Contains("saved faster than the page can show it", StringComparison.Ordinal)), "the page is slowed");
        Assert.InRange(shelf.Drawings.Count, 1, 2 * RenderPace.Streak);
        shelf.OnceItDrewTheRows = null;

        void SaveAgain()
        {
            shelf.OnceItDrewTheRows = SaveAgain;
            OnAThreadOfItsOwn(() => shelf.Save(shelf.Drawings.Count + 2));
        }
    }

    // Another query's save, told while the first one's read is being started: it is a read of its own, not one the first leaves behind.
    [Fact]
    public async Task What_another_save_outdates_as_a_read_begins_is_read_too()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        shelf.AsItReads = () => OnAThreadOfItsOwn(() => shelf.SaveNotes(1));

        shelf.Save(1);

        await page.Until("rows 1. notes 1.");
    }

    [Fact]
    public async Task A_read_that_cannot_begin_is_asked_for_again_by_a_draw()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        shelf.CannotAsk = 1;

        shelf.Save(1);

        await page.Until("rows 1.");
    }

    [Fact]
    public async Task A_read_that_fails_is_shown_beside_the_rows_and_the_next_save_reads_again()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var first = shelf.HoldNextAnswer();

        shelf.Save(1);
        first.SetException(new KeyNotFoundException());
        await page.Until("rows 0. failed.");
        await page.IsQuiet();
        shelf.Save(2);
        await page.Until("rows 2.");

        await page.HasDrawn("rows 0. failed.", "rows 2.");
    }

    [Fact]
    public async Task A_save_made_while_a_read_is_failing_is_read_after_it()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var (first, second) = (shelf.HoldNextAnswer(), shelf.HoldNextAnswer());

        shelf.Save(1);
        await page.HasRead(1);
        shelf.Save(2);
        first.SetException(new KeyNotFoundException());
        await page.Until("rows 0. failed.");
        second.SetResult();
        await page.Until("rows 2.");

        await page.HasDrawn("rows 0. failed.", "rows 2.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_page_that_goes_while_its_read_is_on_its_way_shows_the_newest_rows_when_it_is_back(bool backBeforeTheAnswer)
    {
        using var host = CreateHost();
        var page = await OpenAsync(host);
        var (shelf, session) = (page.Shelf, page.Session);
        var first = shelf.HoldNextAnswer();
        shelf.Save(1);
        await page.HasRead(1);
        await LeaveAsync(page);
        shelf.Save(2);

        if (!backBeforeTheAnswer)
        {
            first.SetResult();
            await WaitFor.True(() => page.Shown.Holds(1), "the first save's rows have landed");
        }

        using var ws = await ComeBackAsync(host, session);
        first.TrySetResult();

        await ShowsAsync(ws, "rows 2.");
    }

    // The save's read waits for the page's lock as the connection goes: it is left to the one that comes next.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_read_still_waiting_its_turn_as_the_page_goes_is_made_when_it_is_back(bool backBeforeItsTurn)
    {
        using var host = CreateHost();
        var page = await OpenAsync(host);
        var (shelf, session) = (page.Shelf, page.Session);
        await session.Lock.WaitAsync(TestContext.Current.CancellationToken);
        shelf.Save(1);
        await LeaveAsync(page);
        if (!backBeforeItsTurn)
        {
            session.Lock.Release();
        }

        using var ws = await ComeBackAsync(host, session);
        if (backBeforeItsTurn)
        {
            session.Lock.Release();
        }

        await ShowsAsync(ws, "rows 1.");
    }

    [Fact]
    public async Task What_a_page_no_longer_shows_is_read_for_no_save_after_the_first_and_again_once_it_is_shown()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        page.Shown.Shows(closed: true);
        await page.Until("closed.");
        var reads = shelf.Reads;

        for (var save = 1; save <= 4; save++)
        {
            shelf.Save(save);
            await page.Ws.SettledAsync();
        }

        var whileClosed = shelf.Reads - reads;
        page.Shown.Shows(closed: false);
        await page.Until("rows 4.");
        Assert.InRange(whileClosed, 0, 1);
    }

    [Fact]
    public async Task A_page_nobody_is_connected_to_reads_for_no_save_and_shows_them_all_when_it_is_connected_again()
    {
        using var host = CreateHost();
        var page = await OpenAsync(host);
        var (shelf, session) = (page.Shelf, page.Session);
        var reads = shelf.Reads;
        await LeaveAsync(page);

        shelf.Save(1);
        shelf.Save(2);
        var whileAway = shelf.Reads - reads;
        using var ws = await ComeBackAsync(host, session);
        await ShowsAsync(ws, "rows 2.");

        Assert.Equal(0, whileAway);
    }

    private static void SaveHalfwayThroughAChange(LiveSession session, Shelf shelf)
    {
        using var mine = PageTurn.Take(((IRenderHandle)session).Turn, by: null, "a test");
        shelf.Left = 1;
        OnAThreadOfItsOwn(() => shelf.Save(1));
        shelf.Right = 1;
    }

    private static void OnAThreadOfItsOwn(ThreadStart save)
    {
        var saver = new Thread(save);
        saver.Start();
        saver.Join();
    }

    private static async Task LeaveAsync(OpenPage page)
    {
        await page.Ws.CloseAndAwaitServerCleanupAsync();
        page.Dispose();
        await WaitFor.True(() => !page.Session.HasOpenTransport, "the connection is gone");
    }

    private static async Task<WebSocket> ComeBackAsync(RaskTestHost host, LiveSession session)
    {
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = session.Id }, ct: TestContext.Current.CancellationToken);
        await WaitFor.True(() => session.HasOpenTransport, "the page is connected again");
        return ws;
    }

    private static Task<string> ShowsAsync(WebSocket ws, string text) =>
        ws.ReceiveUntilAsync(frame => frame.Contains(text, StringComparison.Ordinal), $"a frame that shows '{text}'");

    private static RaskTestHost CreateHost() =>
        RaskTestHost.Create<ShelfApp>(static services => services.AddSingleton<Shelf>(), diffMode: LiveDiffMode.DisabledFull);

    private static async Task<OpenPage> OpenAsync(RaskTestHost host)
    {
        var sessionId = MarkupAssert.SessionId(await host.Http.GetStringAsync("/", TestContext.Current.CancellationToken));
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, ct: TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        await ws.SettledAsync();
        return new OpenPage(ws, host.Store.Peek(sessionId)!, host.Services.GetRequiredService<Shelf>());
    }

    private sealed class OpenPage : IDisposable
    {
        public OpenPage(WebSocket ws, LiveSession session, Shelf shelf)
        {
            (Ws, Session, Shelf, ReadsBefore) = (ws, session, shelf, shelf.Reads);
            shelf.Drawings.Clear();
        }

        public WebSocket Ws { get; }

        public LiveSession Session { get; }

        public Shelf Shelf { get; }

        public ShelfPage Shown => Shelf.Page!;

        /// <summary>How often the page had read the rows once it was open.</summary>
        public int ReadsBefore { get; }

        public Task<string> Until(string text) => ShowsAsync(Ws, text);

        public Task HasRead(int times) => WaitFor.True(() => Shelf.Reads == ReadsBefore + times, $"the rows have been read {times} time(s)");

        /// <summary>
        ///     Once every draw asked for has been made and is over: a frame is here before the draw that sent it has let go of the
        ///     page, and a save made then is one made during a draw.
        /// </summary>
        public async Task IsQuiet()
        {
            await WaitFor.True(() => !Shown.OwesItsRender, "every draw asked for is made");
            await Ws.SettledAsync();
        }

        /// <summary>What the page has drawn since it was open, one text a draw.</summary>
        public async Task HasDrawn(params string[] drawings)
        {
            await IsQuiet();
            Assert.Equal(drawings, Shelf.Drawings);
        }

        public void Dispose() => Ws.Dispose();
    }
}

/// <summary>What the page reads.</summary>
public sealed class ShelfRow;

/// <summary>And what it reads beside that.</summary>
public sealed class ShelfNote;

/// <summary>What is on the shelf, what the page read and drew of it, and when a read is answered.</summary>
public sealed class Shelf
{
    private readonly ConcurrentQueue<TaskCompletionSource> _answers = [];
    private int _value;
    private int _notes;
    private int _reads;

    public int Reads => Volatile.Read(ref _reads);

    /// <summary>What the page showed of the rows, one text a draw.</summary>
    public List<string> Drawings { get; } = [];

    /// <summary>The page, once it is drawn.</summary>
    public ShelfPage? Page { get; set; }

    public volatile bool ShowsFetching;

    /// <summary>How many times from here on the question itself fails.</summary>
    public int CannotAsk { get; set; }

    public int Left { get; set; }

    public int Right { get; set; }

    /// <summary>What the last read found the page's state to be as it began.</summary>
    public string? AskedWith { get; private set; }

    /// <summary>Run once, by the next read as it begins.</summary>
    public Action? AsItReads { get; set; }

    /// <summary>Run once, by the next draw between its question and the rows it draws.</summary>
    public Action? BeforeItDrawsTheRows { get; set; }

    /// <summary>Run once, by the next draw when it has the rows it draws.</summary>
    public Action? OnceItDrewTheRows { get; set; }

    /// <summary>The next read not held yet is answered, or fails, when the source returned does.</summary>
    public TaskCompletionSource HoldNextAnswer()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _answers.Enqueue(answer);
        return answer;
    }

    /// <summary>A save, told as Rask.Data tells it.</summary>
    public void Save(int value)
    {
        Volatile.Write(ref _value, value);
        QueryChanges.Saved([typeof(ShelfRow)], QueryChanges.Next(), Clock.Now);
    }

    public void SaveNotes(int value)
    {
        Volatile.Write(ref _notes, value);
        QueryChanges.Saved([typeof(ShelfNote)], QueryChanges.Next(), Clock.Now);
    }

    public object?[] Asked()
    {
        if (CannotAsk > 0)
        {
            CannotAsk--;
            throw new InvalidOperationException("The question fails.");
        }

        return [];
    }

    public async Task<int> Read()
    {
        AskedWith = $"left {Left} right {Right}";
        var value = Volatile.Read(ref _value);
        _answers.TryDequeue(out var answer);
        Interlocked.Increment(ref _reads);
        Once(AsItReads, () => AsItReads = null);
        await Task.Yield();
        await (answer?.Task ?? Task.CompletedTask);
        return value;
    }

    public async Task<int> ReadNotes()
    {
        var value = Volatile.Read(ref _notes);
        await Task.Yield();
        return value;
    }

    public static void Once(Action? run, Action forget)
    {
        forget();
        run?.Invoke();
    }
}

/// <summary>The app: its root is drawn at every walk, so what is counted is the page below it.</summary>
public sealed partial class ShelfApp : Component
{
    protected override Component? HeadAssets => Title["shelf"];

    protected override Component? Render() => ShelfPage;
}

public sealed partial class ShelfPage(Shelf shelf) : Component
{
    private bool _closed;

    private Query<int> Rows => Query(new QuerySite([typeof(ShelfRow)], _ => shelf.Asked()), _ => shelf.Read());

    private Query<int> Notes => Query(new QuerySite([typeof(ShelfNote)], null), _ => shelf.ReadNotes());

    public void Shows(bool closed)
    {
        _closed = closed;
        StateHasChanged();
    }

    public bool Holds(int value) => Equals(((ILiveQuery)Rows).Held, value);

    protected override Component? Render()
    {
        shelf.Page = this;
        if (_closed)
        {
            return P["closed."];
        }

        var rows = Rows;
        _ = rows.State;
        Shelf.Once(shelf.BeforeItDrawsTheRows, () => shelf.BeforeItDrawsTheRows = null);
        var failed = rows.State is Loaded<int> { Error: not null } ? " failed." : null;
        var drawn = $"rows {rows.Data}.{failed}";
        Shelf.Once(shelf.OnceItDrewTheRows, () => shelf.OnceItDrewTheRows = null);
        shelf.Drawings.Add(drawn);
        return Div[P[$"{drawn} notes {Notes.Data}."], shelf.ShowsFetching && rows.IsFetching ? P["reading."] : null];
    }
}
