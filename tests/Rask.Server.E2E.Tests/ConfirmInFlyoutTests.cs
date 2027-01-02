using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A <c>.Confirm("…")</c> delete inside a <c>Ui.Dialog</c> flyout holding a guarded form, the shape of an edit
///     sheet: yes runs the handler exactly once and no runs nothing, asked in <c>Ui.Confirm</c> or in the browser's
///     own dialog — and whatever the page renders while the reader is being asked. A delete drawn anew in the
///     meantime is still the one said yes to; another action drawn where it was is never run in its place.
///     <para>
///         Two journeys, one per page: the kit dialog (yes, no, and the swapped action) and the browser's own dialog,
///         each step on a fresh load of the sheet.
///     </para>
/// </summary>
public sealed class ConfirmInFlyoutTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string No = Dialog + " [data-rask-confirm-dialog=no]";
    private const string Delete = "button[data-rask-confirm]";

    [Fact]
    public async Task The_kit_dialog_runs_the_delete_once_on_yes_and_nothing_on_no_whatever_the_sheet_renders_meanwhile()
    {
        await using var session = await HookSession.OpenAsync<ConfirmFlyoutDialogPage>(
            playwright, journey: nameof(ConfirmInFlyoutTests) + ".KitDialog");
        var page = session.Page;

        foreach (var typedFirst in new[] { false, true })
        {
            foreach (var whileAsked in new SheetChange?[] { null, SheetChange.Rendered, SheetChange.Redrawn })
            {
                await session.StepAsync($"yes in the kit dialog runs the delete once ({(typedFirst ? "typed first" : "nothing typed")}, {whileAsked?.ToString() ?? "nothing"} rendered while asked)", async () =>
                {
                    await FreshAsync(session);
                    await OpenFlyoutAsync(page);
                    if (typedFirst) await page.FillAsync("#item", "Polc 3");

                    await page.ClickAsync(Delete);
                    await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
                    if (whileAsked is { } change) await RenderAgainAsync(session, change);
                    await page.ClickAsync(Yes);

                    await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=1");
                    await page.WaitForTimeoutAsync(300);
                    await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=1");
                    Assert.Empty(session.PageErrors);
                });
            }
        }

        foreach (var whileAsked in new SheetChange?[] { null, SheetChange.Rendered, SheetChange.Redrawn })
        {
            await session.StepAsync($"no in the kit dialog runs nothing ({whileAsked?.ToString() ?? "nothing"} rendered while asked)", async () =>
            {
                await FreshAsync(session);
                await OpenFlyoutAsync(page);

                await page.ClickAsync(Delete);
                await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
                if (whileAsked is { } change) await RenderAgainAsync(session, change);
                await page.ClickAsync(No);
                await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
                await page.WaitForTimeoutAsync(300);

                await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=0");
                Assert.True(await page.Locator("#well").EvaluateAsync<bool>("d => d.matches(':modal')"));
            });
        }

        await session.StepAsync("yes runs nothing once another action took the delete's place", async () =>
        {
            await FreshAsync(session);
            await OpenFlyoutAsync(page);
            var handler = await page.Locator(Delete).GetAttributeAsync("data-rask-on-click");

            await page.ClickAsync(Delete);
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await RenderAgainAsync(session, SheetChange.Swapped);
            var taken = await page.Locator("button:has-text('Archiválás')").GetAttributeAsync("data-rask-on-click");
            await page.ClickAsync(Yes);
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            await page.WaitForTimeoutAsync(500);

            // The archive took the delete's very id: a yes that went by the id alone would run it.
            Assert.Equal(handler, taken);
            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=0");
            await Expect(page.Locator("#archived")).ToHaveTextAsync("archived=0");
        });
    }

    [Fact]
    public async Task The_browsers_own_dialog_runs_the_delete_only_on_yes()
    {
        await using var session = await HookSession.OpenAsync<ConfirmFlyoutFallbackPage>(
            playwright, journey: nameof(ConfirmInFlyoutTests) + ".BrowserDialog");
        var page = session.Page;
        // One listener for the journey: each step says how the browser's dialog is answered and counts it afresh.
        var asked = 0;
        Func<IDialog, Task> answer = dialog => dialog.DismissAsync();
        page.Dialog += (_, dialog) =>
        {
            asked++;
            _ = answer(dialog);
        };

        foreach (var (yes, renderedWhileAsked) in new[] { (true, false), (true, true), (false, false), (false, true) })
        {
            await session.StepAsync($"the browser's own dialog, answered {(yes ? "yes" : "no")}{(renderedWhileAsked ? " after a render" : "")}, runs the delete only on yes", async () =>
            {
                await FreshAsync(session);
                await OpenFlyoutAsync(page);
                asked = 0;
                answer = dialog => Answer(dialog, yes, renderedWhileAsked);

                await page.ClickAsync(Delete);
                await page.WaitForTimeoutAsync(300);

                await Expect(page.Locator("#deleted")).ToHaveTextAsync(yes ? "deleted=1" : "deleted=0");
                Assert.Equal(1, asked);
            });
        }
    }

    // The server renders again, the delete drawn anew, while the browser's dialog holds the page still.
    private static async Task Answer(IDialog dialog, bool yes, bool renderedWhileAsked)
    {
        if (renderedWhileAsked) ConfirmFlyoutPulse.Beat(SheetChange.Redrawn);
        await Task.Delay(renderedWhileAsked ? 200 : 0);
        await (yes ? dialog.AcceptAsync() : dialog.DismissAsync());
    }

    // A render the reader did not ask for — a poll, a toast arriving — that reaches the open flyout.
    private static async Task RenderAgainAsync(HookSession session, SheetChange change)
    {
        ConfirmFlyoutPulse.Beat(change);
        await Expect(session.Page.Locator("#beats")).ToHaveTextAsync("beats=1");
    }

    private static async Task OpenFlyoutAsync(IPage page)
    {
        await page.ClickAsync("#open");
        await Expect(page.Locator("#well")).ToBeVisibleAsync();
        await Expect(page.Locator(Delete)).ToBeVisibleAsync();
    }

    // A fresh load of the sheet: each step's question is asked over a sheet no beat has reached yet.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
    }
}

/// <summary>What a render the reader did not ask for changes in the open sheet.</summary>
public enum SheetChange
{
    /// <summary>Text, and a line above the delete: the delete stays the element it was.</summary>
    Rendered = 1,

    /// <summary>
    ///     The delete drawn as a new element, as a render that rebuilds the sheet does. It is still the same item, so
    ///     it keeps its key: a press acts only on the item it was pressed on, and a new key is a new item.
    /// </summary>
    Redrawn,

    /// <summary>The delete gone, and another action drawn where it was.</summary>
    Swapped,
}

/// <summary>A beat a test sends the open sheet from outside it. Only <see cref="ConfirmInFlyoutTests" /> uses it, one test at a time.</summary>
public static class ConfirmFlyoutPulse
{
    public static event EventHandler<SheetChange>? Beats;

    public static void Beat(SheetChange change) => Beats?.Invoke(null, change);
}

/// <summary>A flyout edit sheet: a guarded form, and a delete that asks first; it renders again on every beat.</summary>
public sealed partial class ConfirmFlyoutSheet : Component
{
    private readonly ConfirmOrder _well = new();
    private bool _open;
    private int _deleted;
    private int _archived;
    private int _beats;
    private SheetChange? _change;

    protected override Task OnMount()
    {
        ConfirmFlyoutPulse.Beats += Beat;
        return Task.CompletedTask;
    }

    protected override Task OnUnmount()
    {
        ConfirmFlyoutPulse.Beats -= Beat;
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        _beats > 0 ? Div.Class("notice")["A new well was reported."] : null,
        P.Id("deleted")[$"deleted={_deleted}"],
        P.Id("archived")[$"archived={_archived}"],
        P.Id("beats")[$"beats={_beats}"],
        Button.Id("open").OnClick(() => _open = true)["open"],
        Ui.Dialog.Name("well").Flyout().Open(_open).OnClose(() => _open = false)[
            _open
                ? Form.Model(_well).OnSubmit(_ => _open = false).ConfirmLeave("Mentetlen változások")[
                    _beats > 0 ? P["Someone else is editing this well."] : null,
                    Input.Bind(() => _well.Item).Id("item"),
                    Ui.Button.Id("save").Type(Ui.ButtonType.Submit)["Mentés"],
                    (Component)(_change switch
                    {
                        SheetChange.Swapped => (Component)Ui.Button.Key("archive").OnClick(Archive)["Archiválás"],
                        // The same delete — the same item, so the same key — drawn as a new element inside a new box.
                        SheetChange.Redrawn => Div.Class("redrawn")[Delete()],
                        _ => Delete(),
                    })
                ]
                : null
        ]
    ];

    private Component Delete() => Ui.Button.Key("remove").Danger.OnClick(Remove).Confirm("Biztosan törli a kutat?")["Törlés"];

    private void Remove()
    {
        _deleted++;
        _open = false;
    }

    private void Archive() => _archived++;

    private void Beat(object? sender, SheetChange change)
    {
        _beats++;
        _change = change;
        StateHasChanged();
    }
}

/// <summary>The sheet with the kit's dialogs placed beside it as a layout would.</summary>
public sealed partial class ConfirmFlyoutDialogPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm in a flyout"];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() =>
    [
        ConfirmFlyoutSheet,
        Ui.ConfirmLeave.Heading("Mentetlen változások").Stay("Nem").Leave("Igen"),
        Ui.Confirm.Heading("Megerősítés").No("Nem").Yes("Igen")
    ];
}

/// <summary>The sheet alone: the browser asks.</summary>
public sealed partial class ConfirmFlyoutFallbackPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm in a flyout, the browser asks"];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() => ConfirmFlyoutSheet;
}
