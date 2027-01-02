using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A press on a header's notices bell — a keyed, tooltip'd square button in a child component — opens its flyout
///     while the page renders on its own every 100 ms: a printer's progress in a row, pushed by the server, in the
///     layout itself, in a table beside the header, or in the notices through an event they handle.
/// </summary>
/// <remarks>
///     One journey, a step for each shape and race below, each on a page loaded afresh in its shape.
///     <para>
///         Every row moves a handler, so every push is a new page. The race is forced with held replies, not timed: a
///         press read four pushed pages behind the server, a press made on the first response before any live page
///         landed, and a press made while the answer to the Escape that closed the flyout is still on its way.
///     </para>
/// </remarks>
public sealed class PressOnARenderingPageTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static ILocator NoticesButton(IPage page) =>
        page.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Értesítés központ" });

    [Fact]
    public async Task A_press_on_a_page_that_renders_on_its_own_opens_the_flyout_however_far_behind_it_is_read()
    {
        // The page opened first is the first step's: the shape is read as the page mounts.
        PrinterScene.Shape = PrinterShape.Parent;
        await using var session = await HookSession.OpenAsync<PrinterLayoutPage>(
            playwright, beforeLoad: InstallHolds, services: Cqrs, journey: nameof(PressOnARenderingPageTests));
        var page = session.Page;
        var opened = false;

        foreach (var shape in new[] { PrinterShape.Parent, PrinterShape.Sibling, PrinterShape.Itself })
        {
            await session.StepAsync($"a press sent four pushed pages behind the server opens the flyout ({shape})", async () =>
            {
                await LoadAsync(session, shape, holdFromTheStart: false, again: opened);
                opened = true;
                await page.WaitForTimeoutAsync(500);
                await HeldReplies.HoldAsync(page);
                await page.WaitForFunctionAsync("() => window.__held().length >= 4");

                await NoticesButton(page).ClickAsync();
                await page.WaitForTimeoutAsync(300);
                await HeldReplies.ReleaseAsync(page);

                await Expect(page.Locator("#opened")).ToHaveTextAsync("opened=1");
                await Expect(page.Locator("#notices-body")).ToBeVisibleAsync();
            });
        }

        foreach (var (shape, behind) in new[] { (PrinterShape.Parent, 0), (PrinterShape.Itself, 3) })
        {
            await session.StepAsync($"a press made on the first response {behind} live pages behind opens the flyout ({shape})", async () =>
            {
                await LoadAsync(session, shape, holdFromTheStart: true, again: true);
                await page.WaitForFunctionAsync("n => window.__held().length >= n", behind);

                await NoticesButton(page).ClickAsync();
                await page.WaitForTimeoutAsync(300);
                await HeldReplies.ReleaseAsync(page);

                await Expect(page.Locator("#opened")).ToHaveTextAsync("opened=1");
                await Expect(page.Locator("#notices-body")).ToBeVisibleAsync();
            });
        }

        foreach (var closeAnswerFirst in new[] { false, true })
        {
            var when = closeAnswerFirst ? "after" : "before";
            await session.StepAsync($"the bell pressed while the answer to escape is on its way opens the notices ({when} the close is answered)", async () =>
            {
                await LoadAsync(session, PrinterShape.Itself, holdFromTheStart: false, again: true);
                await NoticesButton(page).ClickAsync();
                await Expect(page.Locator("dialog[open]")).ToContainTextAsync("chips sent");
                await HeldReplies.HoldAsync(page);

                await page.Keyboard.PressAsync("Escape");
                await Expect(page.Locator("dialog[open]")).ToHaveCountAsync(0);
                if (closeAnswerFirst)
                {
                    await HeldReplies.UntilHeldAsync(page, "\"false\"");
                }

                await NoticesButton(page).ClickAsync();
                await page.WaitForTimeoutAsync(400);
                await HeldReplies.ReleaseAsync(page);

                await Expect(page.Locator("#opened")).ToHaveTextAsync("opened=2");
                await Expect(page.Locator("dialog[open]")).ToContainTextAsync("chips sent", new() { Timeout = 5000 });
            });
        }
    }

    private static void Cqrs(IServiceCollection services) => services.AddRaskEvents();

    // The hold in every page the journey loads; one loaded with "?hold" holds what the server says from its start.
    private static async Task InstallHolds(IPage page)
    {
        await HeldReplies.Install(page);
        await page.AddInitScriptAsync("if (new URLSearchParams(location.search).has('hold')) window.__holding = true;");
    }

    // The page in this shape: loaded afresh unless it is the one the session opened, and waited on as the old tests
    // waited — for the hooks, or not at all when what the server says is held from the start.
    private static async Task LoadAsync(HookSession session, PrinterShape shape, bool holdFromTheStart, bool again)
    {
        PrinterScene.Shape = shape;
        if (again)
        {
            await session.Page.GotoAsync(session.BaseUrl + (holdFromTheStart ? "/?hold" : "/"));
        }

        if (!holdFromTheStart)
        {
            await session.HooksLoadedAsync();
        }
    }
}

/// <summary>Where the printer that renders on its own sits.</summary>
public enum PrinterShape
{
    /// <summary>In the layout itself: the header's parent renders on every tick.</summary>
    Parent = 1,

    /// <summary>In a table beside the header: only it renders on every tick.</summary>
    Sibling,

    /// <summary>In the notices themselves: the bell's component handles an event published on every tick.</summary>
    Itself,
}

/// <summary>The shape the next page opens with; set by <see cref="PressOnARenderingPageTests" />, one test at a time.</summary>
public static class PrinterScene
{
    private static volatile PrinterShape _shape = PrinterShape.Parent;

    public static PrinterShape Shape
    {
        get => _shape;
        set => _shape = value;
    }
}

/// <summary>A printer sending, its progress pushed every 100 ms.</summary>
public sealed class PrinterTicker : IDisposable
{
    private readonly Timer _timer;

    public PrinterTicker(Action tick) => _timer = new Timer(_ => tick(), null, 100, 100);

    public void Dispose() => _timer.Dispose();
}

/// <summary>A layout: a header with the notices button, and the printer's table.</summary>
public sealed partial class PrinterLayoutPage(IEvents dispatcher) : Component
{
    private PrinterTicker? _ticker;
    private int _ticks;

    protected override Component? HeadAssets => Markup.Title["printer"];

    protected override string? HtmlLang => "hu";

    protected override Task OnMount()
    {
        _ticker = PrinterScene.Shape switch
        {
            PrinterShape.Parent => new PrinterTicker(() =>
            {
                _ticks++;
                StateHasChanged();
            }),
            PrinterShape.Itself => new PrinterTicker(() => _ = dispatcher.Publish(new PrinterHeard(Interlocked.Increment(ref _ticks)))),
            _ => null,
        };

        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        _ticker?.Dispose();
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        Header[PrinterNotices],
        PrinterScene.Shape == PrinterShape.Sibling ? PrinterTable : PrinterRows(_ticks)
    ];

    /// <summary>The tick the last stop was pressed on.</summary>
    public static int Stopped { get; private set; }

    // A printer as a board reads it anew on every push: a new object every render, so the row's stop is a new handler.
    internal static Component PrinterRows(int ticks)
    {
        var printer = new LivePrinter(ticks);
        return Ui.Table[
            Ui.TableBody[
                Ui.TableRow.Key("printer-1")[
                    Ui.TableCell[P.Id("ticks")[$"ticks={ticks}"]],
                    Ui.TableCell[Div.Style($"width:{ticks % 100}%")["sending"]],
                    Ui.TableCell[Ui.Button.Key("stop").OnClick(() => Stopped = printer.Ticks)["Leállítás"]]
                ]
            ]
        ];
    }
}

/// <summary>What the printer board heard: published on every tick of a sending.</summary>
public sealed record PrinterHeard(int Number) : IEvent;

/// <summary>A printer's progress as read on one push.</summary>
public sealed record LivePrinter(int Ticks);

/// <summary>The printer's table, rendering on its own.</summary>
public sealed partial class PrinterTable : Component
{
    private PrinterTicker? _ticker;
    private int _ticks;

    protected override Task OnMount()
    {
        _ticker = new PrinterTicker(() =>
        {
            _ticks++;
            StateHasChanged();
        });
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        _ticker?.Dispose();
        return Task.CompletedTask;
    }

    protected override Component? Render() => PrinterLayoutPage.PrinterRows(_ticks);
}

/// <summary>
///     The header's notices, as a notification centre draws them: a tooltip'd square bell opening a flyout that
///     lists the last word on each printer, drawn again on every push of its own.
/// </summary>
public sealed partial class PrinterNotices : Component, IEventHandler<PrinterHeard>
{
    private bool _open;
    private int _opened;
    private int _heard;

    // What the board heard is drawn again whenever it changes.
    public Task Handle(PrinterHeard e)
    {
        _heard = e.Number;
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        P.Id("opened")[$"opened={_opened}"],
        Ui.Tooltip.Key("notices")[
            Ui.TooltipTrigger[Ui.Button.Ghost.Icon.Aria("label", "Értesítés központ")
                .OnClick(() =>
                {
                    _open = true;
                    _opened++;
                })[Lucide.Bell]],
            Ui.TooltipContent["Értesítés központ"]],
        Ui.Dialog.Key("notice-centre").Open(_open).OnClose(() => { _open = false; })[
            Div.Id("notices-body").Class("min-w-[22rem] space-y-6")[
                Ui.DialogTitle["Értesítés központ"],
                Div.Key("list")[
                    Enumerable.Range(0, 3).Select(printer =>
                        Div.Key($"printer-{printer}").Class("py-3")[$"printer {printer}: {_heard + printer} chips sent"])
                ]
            ]
        ]
    ];
}
