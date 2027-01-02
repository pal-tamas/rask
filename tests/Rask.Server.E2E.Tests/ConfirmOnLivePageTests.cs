using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A <c>.Confirm("…")</c> delete on a page that renders again every 200 ms the whole time the reader is asked —
///     a board told of every change, its rows read anew, so the delete's handler is a new closure in every render
///     and its id moves as a control before it comes and goes. Yes still runs the delete the reader pressed, exactly
///     once, however many pages were drawn while the question was open; no, a delete gone, or another action drawn
///     where it was runs nothing. Asked in <c>Ui.Confirm</c> and in the browser's own dialog.
///     <para>
///         Two journeys, one per page: the kit dialog (each scene, then a yes that reaches the server pages later) and
///         the browser's own dialog (each scene, then a yes whose pages land long after it), each step on a fresh load.
///     </para>
/// </summary>
public sealed class ConfirmOnLivePageTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string No = Dialog + " [data-rask-confirm-dialog=no]";
    private const string Delete = "button[data-rask-confirm]";

    // Long enough for ten renders: far past the two pages an event outlives a render by.
    private const int Asked = 2000;

    // How late what the page sends reaches the server on a slow line, in ms: six renders, so the press made again
    // after a yes arrives far past the two pages an event outlives a render by — as it does on a board redrawn every
    // few dozen ms while a long sending reports its progress, however fast the line.
    private const int SlowLine = 1200;

    // Later than the board's next render (200 ms), sooner than the one after it.
    private const int LateByARender = 300;

    [Fact]
    public async Task The_kit_dialog_runs_the_pressed_delete_only_on_yes_however_the_page_renders_and_however_late_the_yes_arrives()
    {
        // The slow line is put in the page before it loads and does nothing until a step says so.
        await using var session = await HookSession.OpenAsync<ConfirmLiveDialogPage>(
            playwright, beforeLoad: SlowUplink.Install, journey: nameof(ConfirmOnLivePageTests) + ".KitDialog");
        var page = session.Page;

        // The board renders every 200 ms, and every handler of its render shares one closure with the row it read, `well`
        // — the sheet's "open" and its close too, which read nothing of it. Pressed on a line slower than a render, the
        // press is read from a page the board has drawn past, and was judged stale for a row it never reads (#1430).
        await session.StepAsync("the sheet opens and closes however late the press reaches a board that renders on its own", async () =>
        {
            await FreshAsync(session);
            ConfirmLiveScene.Now = LiveScene.Delete;
            // Longer than a render and within the two pages a press outlives one by.
            await SlowUplink.SlowAsync(page, LateByARender);
            await page.ClickAsync("#open");
            await Expect(page.Locator("#well")).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#well")).ToBeHiddenAsync();
            await page.WaitForTimeoutAsync(LateByARender + 400);

            // The close reached the page as the board's: a render after it draws the sheet shut, not open again.
            await Expect(page.Locator("#well")).ToBeHiddenAsync();
            Assert.Empty(session.PageErrors);
        });

        foreach (var (meanwhile, yes, deleted) in new[] { (LiveScene.Delete, true, 1), (LiveScene.Delete, false, 0), (LiveScene.Gone, true, 0), (LiveScene.Archive, true, 0) })
        {
            await session.StepAsync($"the kit dialog, with {meanwhile} drawn while asked and {(yes ? "yes" : "no")} pressed, runs {deleted} delete(s)", async () =>
            {
                await FreshAsync(session);
                await OpenFlyoutAsync(page);

                await page.ClickAsync(Delete);
                await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
                ConfirmLiveScene.Now = meanwhile;
                await RendersAsync(page);
                await page.ClickAsync(yes ? Yes : No);
                await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

                await SettledAsync(page, deleted);
                Assert.Empty(session.PageErrors);
            });
        }

        foreach (var (meanwhile, deleted) in new[] { (LiveScene.Delete, 1), (LiveScene.Gone, 0), (LiveScene.Archive, 0) })
        {
            await session.StepAsync($"a yes that reaches the server pages later, with {meanwhile} drawn while asked, runs {deleted} delete(s) and nothing else", async () =>
            {
                await FreshAsync(session);
                await OpenFlyoutAsync(page);
                await page.ClickAsync(Delete);
                await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
                ConfirmLiveScene.Now = meanwhile;
                await RendersAsync(page);

                // The press is made again on the page the server said the browser holds, and arrives six renders later.
                await SlowUplink.SlowAsync(page, SlowLine);
                await page.ClickAsync(Yes);
                await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

                await SettledAsync(page, deleted);
                Assert.Empty(session.PageErrors);
            });
        }
    }

    [Fact]
    public async Task The_browsers_own_dialog_runs_the_pressed_delete_only_on_yes_even_when_the_pages_land_long_after_the_answer()
    {
        // The hold on the server's replies is put in the page before it loads and holds nothing until a step says so.
        await using var session = await HookSession.OpenAsync<ConfirmLiveFallbackPage>(
            playwright, beforeLoad: HeldReplies.Install, journey: nameof(ConfirmOnLivePageTests) + ".BrowserDialog");
        var page = session.Page;
        // One listener for the journey: each step says how the browser's dialog is answered and counts it afresh.
        var asked = 0;
        Func<IDialog, Task> answer = dialog => dialog.DismissAsync();
        page.Dialog += (_, dialog) =>
        {
            asked++;
            _ = answer(dialog);
        };

        foreach (var (meanwhile, yes, deleted) in new[] { (LiveScene.Delete, true, 1), (LiveScene.Delete, false, 0), (LiveScene.Gone, true, 0), (LiveScene.Archive, true, 0) })
        {
            await session.StepAsync($"the browser's own dialog, with {meanwhile} drawn while asked and {(yes ? "yes" : "no")} answered, runs {deleted} delete(s)", async () =>
            {
                await FreshAsync(session);
                await OpenFlyoutAsync(page);
                asked = 0;
                answer = dialog => AnswerAsync(dialog, meanwhile, yes);

                await page.ClickAsync(Delete);
                await page.WaitForTimeoutAsync(Asked + 300);

                await SettledAsync(page, deleted);
                Assert.Equal(1, asked);
            });
        }

        await session.StepAsync("a yes whose pages land long after the answer still runs the delete", async () =>
        {
            await FreshAsync(session);
            await OpenFlyoutAsync(page);
            var answered = new TaskCompletionSource();
            answer = dialog => AnswerThenSayAsync(dialog, answered);
            await HeldReplies.HoldAsync(page);

            // The pages drawn while the browser asked are still on the line well past the answer: the press must
            // wait for them, not go from the page the question was asked on, ten renders behind the server's.
            await page.ClickAsync(Delete);
            await answered.Task;
            await page.WaitForTimeoutAsync(1000);
            await HeldReplies.ReleaseAsync(page);

            await SettledAsync(page, 1);
        });
    }

    private static async Task AnswerThenSayAsync(IDialog dialog, TaskCompletionSource answered)
    {
        await AnswerAsync(dialog, LiveScene.Delete, yes: true);
        answered.SetResult();
    }

    // The server renders on while the browser's dialog holds the page still.
    private static async Task AnswerAsync(IDialog dialog, LiveScene meanwhile, bool yes)
    {
        ConfirmLiveScene.Now = meanwhile;
        await Task.Delay(Asked);
        await (yes ? dialog.AcceptAsync() : dialog.DismissAsync());
    }

    // Ten renders or so land while the question is open.
    private static async Task RendersAsync(IPage page)
    {
        var before = await TicksAsync(page);
        await page.WaitForTimeoutAsync(Asked);
        Assert.True(await TicksAsync(page) >= before + 5, "the page went on rendering while the reader was asked");
    }

    private static async Task<int> TicksAsync(IPage page) =>
        int.Parse((await page.Locator("#ticks").TextContentAsync())!["ticks=".Length..],
            System.Globalization.CultureInfo.InvariantCulture);

    private static async Task SettledAsync(IPage page, int deleted)
    {
        await Expect(page.Locator("#deleted")).ToHaveTextAsync($"deleted={deleted}");
        await page.WaitForTimeoutAsync(500);
        await Expect(page.Locator("#deleted")).ToHaveTextAsync($"deleted={deleted}");
        await Expect(page.Locator("#archived")).ToHaveTextAsync("archived=0");
    }

    private static async Task OpenFlyoutAsync(IPage page)
    {
        ConfirmLiveScene.Now = LiveScene.Delete;
        await page.ClickAsync("#open");
        await Expect(page.Locator("#well")).ToBeVisibleAsync();
        await Expect(page.Locator(Delete)).ToBeVisibleAsync();
    }

    // A fresh load of the board: each step's question is asked over a sheet nobody has answered from yet.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
    }
}

/// <summary>What the live sheet draws where the delete is.</summary>
public enum LiveScene
{
    /// <summary>The delete, asking first.</summary>
    Delete = 1,

    /// <summary>Nothing: the well was deleted elsewhere.</summary>
    Gone,

    /// <summary>Another action, under the delete's own key, asking nothing.</summary>
    Archive,
}

/// <summary>What the open sheet draws from its next render on; set by <see cref="ConfirmOnLivePageTests" />, one test at a time.</summary>
public static class ConfirmLiveScene
{
    private static volatile LiveScene _now = LiveScene.Delete;

    public static LiveScene Now
    {
        get => _now;
        set => _now = value;
    }
}

/// <summary>A row as a board reads it anew on every change: a new object every render.</summary>
public sealed record LiveWell(int Read);

/// <summary>An edit sheet on a board that renders again every 200 ms, its rows read anew each time.</summary>
public sealed partial class ConfirmLiveSheet : Component
{
    private Timer? _timer;
    private bool _open;
    private int _ticks;
    private int _deleted;
    private int _archived;
    private int _refreshed;

    protected override Task OnMount()
    {
        _timer = new Timer(_ => Tick(), null, 200, 200);
        return Task.CompletedTask;
    }

    protected override async Task OnUnmount()
    {
        if (_timer is { } timer) await timer.DisposeAsync();
    }

    protected override Component? Render()
    {
        var well = new LiveWell(_ticks);
        return
        [
            P.Id("deleted")[$"deleted={_deleted}"],
            P.Id("archived")[$"archived={_archived}"],
            P.Id("ticks")[$"ticks={_ticks}"],
            Button.Id("open").OnClick(() => _open = true)["open"],
            Ui.Dialog.Name("well").Flyout().Open(_open).OnClose(() => _open = false)[
                _open
                    ? Div[
                        // A control that comes and goes before the delete: the delete's handler id moves with it.
                        _ticks % 2 == 1 ? Button.OnClick(() => _refreshed += well.Read)["Frissítés"] : null,
                        ConfirmLiveScene.Now switch
                        {
                            LiveScene.Gone => null,
                            LiveScene.Archive => Ui.Button.Key("remove").OnClick(() => Archive(well))["Archiválás"],
                            _ => Ui.Button.Key("remove").Danger.OnClick(() => Remove(well))
                                .Confirm("Biztosan törli a kutat?")["Törlés"],
                        }
                    ]
                    : null
            ]
        ];
    }

    private void Remove(LiveWell well)
    {
        _deleted += well.Read >= 0 ? 1 : 0;
        _open = false;
    }

    private void Archive(LiveWell well) => _archived += well.Read >= 0 ? 1 : 0;

    private void Tick()
    {
        _ticks++;
        StateHasChanged();
    }
}

/// <summary>The live sheet with the kit's dialog placed beside it as a layout would.</summary>
public sealed partial class ConfirmLiveDialogPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm on a live page"];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() =>
    [
        ConfirmLiveSheet,
        Ui.Confirm.Heading("Megerősítés").No("Nem").Yes("Igen")
    ];
}

/// <summary>The live sheet alone: the browser asks.</summary>
public sealed partial class ConfirmLiveFallbackPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm on a live page, the browser asks"];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() => ConfirmLiveSheet;
}
