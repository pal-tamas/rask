using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A press on a page whose listener is told of a tick more often than it can handle one, with a second page open on
///     the host: the press is answered at once, not after the deliveries queued behind the one in progress.
/// </summary>
/// <remarks>
///     TA, 2026-12-21: pump pages re-rendered by their listeners several times a second, a few sessions on the host, and a
///     press took 17-44 s to start — each delivery and its render waited in the presses' own queue. Here every delivery
///     takes 100 ms and a tick comes every 20 ms, so the deliveries fall further behind the longer the page is open; the
///     press is made once thirty of them wait, which before the fix was three seconds of waiting at the least.
/// </remarks>
public sealed class PressBehindDeliveriesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_press_is_answered_while_the_deliveries_its_page_is_told_of_fall_behind()
    {
        await using var session = await HookSession.OpenAsync<BusyBoardPage>(
            playwright, services: static services => services.AddRaskEvents(), journey: nameof(PressBehindDeliveriesTests));
        var page = session.Page;

        await session.StepAsync("a press made sixty deliveries behind is handled within a delivery and a render", async () =>
        {
            var other = await page.Context.NewPageAsync();
            await other.GotoAsync(session.BaseUrl + "/");
            await Expect(other.Locator("#ticks")).ToHaveTextAsync("ticks=0");
            await page.ClickAsync("#start");
            for (var waited = 0; BusyBoard.Published - BusyBoard.Heard < 60; waited += 50)
            {
                Assert.True(waited < 20_000, $"the deliveries never fell behind: {BusyBoard.Published} published, {BusyBoard.Heard} heard");
                await page.WaitForTimeoutAsync(50);
            }

            await page.ClickAsync("#press");

            await Expect(page.Locator("#pressed")).ToHaveTextAsync("pressed=1", new() { Timeout = 1500 });
            BusyBoard.Stop();
            await other.CloseAsync();
        });
    }
}

/// <summary>A tick of the board, published every 20 ms once started.</summary>
public sealed record BoardTicked(int Number) : IEvent;

/// <summary>The board's ticker, one for the host, and what its pages have heard of it.</summary>
public static class BusyBoard
{
    private static Timer? _timer;
    private static int _published;
    private static int _heard;

    public static int Published => Volatile.Read(ref _published);

    // Counted on both pages: the second open page hears every tick too.
    public static int Heard => Volatile.Read(ref _heard) / 2;

    public static void Start(IEvents dispatcher)
    {
        _timer ??= new Timer(
            _ => _ = dispatcher.Publish(new BoardTicked(Interlocked.Increment(ref _published))),
            null,
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(20));
    }

    public static void Stop() => Interlocked.Exchange(ref _timer, null)?.Dispose();

    public static void HeardOne() => Interlocked.Increment(ref _heard);
}

/// <summary>A board that draws every tick it hears, each one taking a tenth of a second, and a press that counts.</summary>
public sealed partial class BusyBoardPage(IEvents dispatcher) : Component, IEventHandler<BoardTicked>, IDisposable
{
    private int _ticks;
    private int _pressed;

    public async Task Handle(BoardTicked e)
    {
        await Task.Delay(100);
        _ticks = e.Number;
        BusyBoard.HeardOne();
        StateHasChanged();
    }

    public void Dispose() => BusyBoard.Stop();

    protected override Component? HeadAssets => Markup.Title["board"];

    protected override Component? Render() =>
        Div[
            Button.Id("start").OnClick(() => BusyBoard.Start(dispatcher))["start"],
            Button.Id("press").OnClick(() => _pressed++)["press"],
            Span.Id("ticks")[$"ticks={_ticks}"],
            Span.Id("pressed")[$"pressed={_pressed}"]
        ];
}
