using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     An event published while its page is told of a tick more often than it can draw one: drawn within two renders of
///     its publish, not behind every tick queued before it.
/// </summary>
/// <remarks>
///     TA, 2026-12-22: a 4000-record pump download told every pumps page of each record, each render of the page took
///     1-2.6 s, and each delivery had a render of its own — so the page fell further behind with every record, and the
///     event that mattered (a pump's lane changing) reached it 45 s after it was published. Here a render costs 100 ms,
///     a tick comes every 20 ms and its handler costs nothing: one render per tick fell five ticks behind with each
///     render, so thirty ticks in, the marker waited for some twenty-five of them. Counted in renders, not timed.
/// </remarks>
public sealed class EventBehindTicksTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task An_event_published_behind_ticks_its_page_draws_slower_than_they_come_is_drawn_within_two_renders()
    {
        await using var session = await HookSession.OpenAsync<LaggingBoardPage>(
            playwright, services: static services => services.AddRaskEvents(), journey: nameof(EventBehindTicksTests));
        var page = session.Page;

        await session.StepAsync("a marker published thirty ticks in is drawn by the next render or the one after", async () =>
        {
            await Expect(page.Locator("#tick")).ToHaveTextAsync("tick=0");
            await page.ClickAsync("#start");
            for (var waited = 0; LaggingBoard.Published < 30; waited += 50)
            {
                Assert.True(waited < 20_000, $"the ticks never came: {LaggingBoard.Published} published");
                await page.WaitForTimeoutAsync(50);
            }

            var renders = LaggingBoard.Mark();

            await Expect(page.Locator("#marked")).ToHaveTextAsync("marked=yes", new() { Timeout = 20_000 });
            LaggingBoard.Stop();
            var drawnIn = LaggingBoard.DrawnIn - renders;
            Assert.True(drawnIn <= 2, $"the marker was drawn {drawnIn} renders after its publish");
        });
    }
}

/// <summary>A tick of the lagging board, published every 20 ms once started.</summary>
public sealed record LaggingTicked(int Number) : IEvent;

/// <summary>The event that matters, published once the ticks are well under way.</summary>
public sealed record LaggingMarked : IEvent;

/// <summary>The lagging board's ticker, one for the host, and the renders of its page.</summary>
public static class LaggingBoard
{
    private static Timer? _timer;
    private static IEvents? _dispatcher;
    private static int _published;
    private static int _renders;
    private static int _drawnIn;

    public static int Published => Volatile.Read(ref _published);

    /// <summary>The render that first drew the marker; zero until one has.</summary>
    public static int DrawnIn => Volatile.Read(ref _drawnIn);

    public static void Start(IEvents dispatcher)
    {
        _dispatcher = dispatcher;
        _timer ??= new Timer(
            _ => _ = dispatcher.Publish(new LaggingTicked(Interlocked.Increment(ref _published))),
            null,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(20));
    }

    /// <summary>Publishes the marker, behind every tick published so far; answers the renders made until then.</summary>
    public static int Mark()
    {
        var renders = Volatile.Read(ref _renders);
        _ = _dispatcher!.Publish(new LaggingMarked());
        return renders;
    }

    public static void Stop() => Interlocked.Exchange(ref _timer, null)?.Dispose();

    /// <summary>A render of the page has begun: its number.</summary>
    public static int Rendering() => Interlocked.Increment(ref _renders);

    public static void Drew(int render) => Interlocked.CompareExchange(ref _drawnIn, render, 0);
}

/// <summary>A board that draws the last tick it heard, each render taking a tenth of a second, and the marker.</summary>
public sealed partial class LaggingBoardPage(IEvents dispatcher)
    : Component, IEventHandler<LaggingTicked>, IEventHandler<LaggingMarked>, IDisposable
{
    private int _tick;
    private bool _marked;

    public Task Handle(LaggingTicked e)
    {
        _tick = e.Number;
        return Task.CompletedTask;
    }

    public Task Handle(LaggingMarked e)
    {
        _marked = true;
        return Task.CompletedTask;
    }

    public void Dispose() => LaggingBoard.Stop();

    protected override Component? HeadAssets => Markup.Title["lagging board"];

    protected override Component? Render()
    {
        var render = LaggingBoard.Rendering();

        // What a page reading its rows again costs on a busy box, held on the render's own thread as such a read is.
        SpinWait.SpinUntil(static () => false, TimeSpan.FromMilliseconds(100));
        if (_marked)
        {
            LaggingBoard.Drew(render);
        }

        return Div[
            Button.Id("start").OnClick(() => LaggingBoard.Start(dispatcher))["start"],
            Span.Id("tick")[$"tick={_tick}"],
            Span.Id("marked")[_marked ? "marked=yes" : "marked=no"]
        ];
    }
}
