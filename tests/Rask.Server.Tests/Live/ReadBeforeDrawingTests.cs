using System.Net.WebSockets;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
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
        var (renders, reads) = (shelf.Renders, shelf.Reads);
        const int saves = 5;

        for (var save = 1; save <= saves; save++)
        {
            var answer = shelf.HoldAnswers();
            shelf.Save(save);
            await WaitFor.True(() => shelf.Reads == reads + save, "the save's read has begun");
            answer.SetResult();
            await page.Until($"rows {save}.");
            await page.Ws.SettledAsync();
        }

        Assert.Equal((saves, saves), (shelf.Renders - renders, shelf.Reads - reads));
    }

    [Fact]
    public async Task A_page_that_shows_a_read_on_its_way_is_drawn_as_the_read_begins_and_again_when_it_lands()
    {
        using var host = CreateHost();
        host.Services.GetRequiredService<Shelf>().ShowsFetching = true;
        using var page = await OpenAsync(host);
        var answer = page.Shelf.HoldAnswers();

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

    [Fact]
    public async Task A_save_made_while_the_read_for_another_is_on_its_way_is_read_after_it()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        var (renders, reads) = (shelf.Renders, shelf.Reads);
        var answer = shelf.HoldAnswers();

        shelf.Save(1);
        await WaitFor.True(() => shelf.Reads == reads + 1, "the first save's read has begun");
        shelf.Save(2);
        answer.SetResult();
        await page.Until("rows 2.");
        await page.Ws.SettledAsync();

        Assert.Equal((2, 2), (shelf.Renders - renders, shelf.Reads - reads));
    }

    [Fact]
    public async Task What_a_page_no_longer_shows_is_read_for_no_save_after_the_first_and_again_once_it_is_shown()
    {
        using var host = CreateHost();
        using var page = await OpenAsync(host);
        var shelf = page.Shelf;
        shelf.Closed = true;
        await page.Session.RequestRender();
        await page.Until("closed.");
        var reads = shelf.Reads;

        for (var save = 1; save <= 4; save++)
        {
            shelf.Save(save);
            await page.Ws.SettledAsync();
        }

        var whileClosed = shelf.Reads - reads;
        shelf.Closed = false;
        await page.Session.RequestRender();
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
        await page.Ws.CloseAndAwaitServerCleanupAsync();
        page.Dispose();
        await WaitFor.True(() => !session.HasOpenTransport, "the connection is gone");

        shelf.Save(1);
        shelf.Save(2);
        var whileAway = shelf.Reads - reads;
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, CancellationToken.None);
        await ws.SendJsonAsync(new { type = "hello", session = session.Id }, ct: TestContext.Current.CancellationToken);
        await ws.ReceiveUntilAsync(static frame => frame.Contains("rows 2.", StringComparison.Ordinal), "the rows saved meanwhile");

        Assert.Equal(0, whileAway);
    }

    private static void SaveHalfwayThroughAChange(LiveSession session, Shelf shelf)
    {
        using var mine = PageTurn.Take(((IRenderHandle)session).Turn, by: null, "a test");
        shelf.Left = 1;
        var saver = new Thread(() => shelf.Save(1));
        saver.Start();
        saver.Join();
        shelf.Right = 1;
    }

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

    private sealed class OpenPage(WebSocket ws, LiveSession session, Shelf shelf) : IDisposable
    {
        public WebSocket Ws => ws;

        public LiveSession Session => session;

        public Shelf Shelf => shelf;

        public Task<string> Until(string text) =>
            ws.ReceiveUntilAsync(frame => frame.Contains(text, StringComparison.Ordinal), $"a frame that shows '{text}'");

        public void Dispose() => ws.Dispose();
    }
}

/// <summary>What the page reads.</summary>
public sealed class ShelfRow;

/// <summary>What is on the shelf, how often the page read and drew it, and when a read is answered.</summary>
public sealed class Shelf
{
    private int _value;
    private int _reads;
    private int _renders;
    private volatile TaskCompletionSource? _answer;

    public int Reads => Volatile.Read(ref _reads);

    public int Renders => Volatile.Read(ref _renders);

    public volatile bool ShowsFetching;

    public volatile bool Closed;

    public int Left { get; set; }

    public int Right { get; set; }

    /// <summary>What the last read found the page's state to be as it began.</summary>
    public string? AskedWith { get; private set; }

    /// <summary>Every read from here on is answered once the source returned is completed.</summary>
    public TaskCompletionSource HoldAnswers()
    {
        var answer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _answer = answer;
        return answer;
    }

    /// <summary>A save, told as Rask.Data tells it.</summary>
    public void Save(int value)
    {
        Volatile.Write(ref _value, value);
        QueryChanges.Saved([typeof(ShelfRow)], QueryChanges.Next(), Clock.Now);
    }

    public async Task<int> Read()
    {
        AskedWith = $"left {Left} right {Right}";
        var value = Volatile.Read(ref _value);
        Interlocked.Increment(ref _reads);
        await Task.Yield();
        if (_answer is { } answer)
        {
            await answer.Task;
        }

        return value;
    }

    public void Drawn() => Interlocked.Increment(ref _renders);
}

public sealed partial class ShelfApp(Shelf shelf) : Component
{
    private Query<int> Rows => Query(new QuerySite([typeof(ShelfRow)], null), _ => shelf.Read());

    protected override bool BypassRenderCache => true;

    protected override Component? HeadAssets => Title["shelf"];

    protected override Component? Render()
    {
        shelf.Drawn();
        return shelf.Closed
            ? P["closed."]
            : Div[P[$"rows {Rows.Data}."], shelf.ShowsFetching && Rows.IsFetching ? P["reading."] : null];
    }
}
