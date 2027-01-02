using System.Text.RegularExpressions;
using System.Threading.Channels;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A page that renders on its own every few dozen milliseconds — a long download reporting its progress — reached
///     over a line that brings each page 800 ms late: a press is read from a page twenty renders behind the host's, and
///     still runs the handler pressed. A menu item, and a dialog's close.
/// </summary>
/// <remarks>
///     <para>
///         A menu item pressed on page 18 reached a host at page 37, and a
///         slot remembers only the two handlers before its last change, so "an event for handler 0 of UiMenuItem ran
///         nothing" though the item's handler was the same one made again on every tick; a dialog's close was dropped the
///         same way. A handler made again the same (the same method over what it reads, for the same item) is no change:
///         the slot keeps the page it has held it since, however many pages pass.
///     </para>
///     <para>
///         The delay is on what the host sends, ordered, so every page arrives, late: what the browser shows is always
///         about twenty pages behind the host while the page ticks.
///     </para>
/// </remarks>
public sealed class PressOnATickingPageTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const int Late = 800;

    [Fact]
    public async Task A_press_read_twenty_renders_behind_a_ticking_page_runs_the_handler_pressed()
    {
        await using var session = await HookSession.OpenAsync<PrintersTickingPage>(
            playwright, beforeLoad: page => LateDownlink(page, Late), journey: nameof(PressOnATickingPageTests));
        var page = session.Page;
        await session.HooksLoadedAsync();
        await Expect(page.Locator("#ticks")).Not.ToHaveTextAsync("ticks=0");

        await session.StepAsync("a menu item pressed on a page twenty renders behind runs", async () =>
        {
            await page.ClickAsync("#menu");
            await page.Locator("[role=menuitem]").Filter(new() { HasTextString = "Printer 2" }).ClickAsync();

            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked=Printer 2", new() { Timeout = 10_000 });
        });

        await session.StepAsync("a dialog closed on a page twenty renders behind is closed on the host too", async () =>
        {
            await page.ClickAsync("#open");
            await Expect(page.Locator("dialog#sheet")).ToBeVisibleAsync(new() { Timeout = 10_000 });
            await Expect(page.Locator("#opened")).ToHaveTextAsync("open=True", new() { Timeout = 10_000 });

            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("dialog#sheet")).ToBeHiddenAsync();

            await Expect(page.Locator("#opened")).ToHaveTextAsync("open=False", new() { Timeout = 10_000 });
            await Expect(page.Locator("#closed")).ToHaveTextAsync("closed=1");
            // Drawn shut by every tick since, not opened again by one that never heard the close.
            await page.WaitForTimeoutAsync(Late + 400);
            await Expect(page.Locator("dialog#sheet")).ToBeHiddenAsync();
            Assert.Empty(session.PageErrors);
        });
    }

    // Everything the host sends reaches the page `milliseconds` late, in order.
    private static Task LateDownlink(IPage page, int milliseconds) =>
        page.RouteWebSocketAsync(new Regex("/rask/ws"), browser =>
        {
            var host = browser.ConnectToServer();
            var line = Channel.CreateUnbounded<(DateTime At, IWebSocketFrame Frame)>();
            _ = Task.Run(async () =>
            {
                await foreach (var (at, frame) in line.Reader.ReadAllAsync())
                {
                    var wait = at.AddMilliseconds(milliseconds) - DateTime.UtcNow;
                    if (wait > TimeSpan.Zero)
                    {
                        await Task.Delay(wait);
                    }

                    if (frame.Text is { } text)
                    {
                        browser.Send(text);
                    }
                    else
                    {
                        browser.Send(frame.Binary!);
                    }
                }
            });
            host.OnMessage(frame => line.Writer.TryWrite((DateTime.UtcNow, frame)));
            browser.OnMessage(frame =>
            {
                if (frame.Text is { } text)
                {
                    host.Send(text);
                }
                else
                {
                    host.Send(frame.Binary!);
                }
            });
        });
}

/// <summary>What a long download says as it goes: read anew on every tick.</summary>
public sealed record TickingProgress(int Done);

/// <summary>A printer list whose download reports its progress every 40 ms, with a menu of printers and a sheet.</summary>
public sealed partial class PrintersTickingPage : Component
{
    private static readonly string[] Printers = ["Printer 1", "Printer 2", "Printer 3"];

    private Timer? _timer;
    private int _ticks;
    private string _picked = "";
    private bool _open;
    private int _closed;

    protected override Component? HeadAssets => Markup.Title["ticking"];

    protected override string? HtmlLang => "en";

    protected override Task OnMount()
    {
        _timer = new Timer(_ => Tick(), null, 40, 40);
        return Task.CompletedTask;
    }

    protected override async Task OnUnmount()
    {
        if (_timer is { } timer)
        {
            await timer.DisposeAsync();
        }
    }

    protected override Component? Render()
    {
        // Every handler below shares one closure with `progress`, made anew on every tick, and reads none of it.
        var progress = new TickingProgress(_ticks);
        var listed = Printers;
        return Div[
            P.Id("ticks")[$"ticks={_ticks}"],
            P.Id("progress")[$"{progress.Done} queried"],
            P.Id("picked")[$"picked={_picked}"],
            P.Id("opened")[$"open={_open}"],
            P.Id("closed")[$"closed={_closed}"],
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Id("menu")["Printers"]],
                Ui.DropdownMenuContent[listed.Select(printer => Ui.DropdownMenuItem.Key(printer).OnClick(() => _picked = printer)[printer])]
            ],
            Button.Id("open").OnClick(() => _open = true)["open"],
            Ui.Dialog.Id("sheet").Open(_open).OnClose(() =>
            {
                _open = false;
                _closed++;
            })[P.Id("sheet-text")["The printer's sheet."]]
        ];
    }

    private void Tick()
    {
        _ticks++;
        StateHasChanged();
    }
}
