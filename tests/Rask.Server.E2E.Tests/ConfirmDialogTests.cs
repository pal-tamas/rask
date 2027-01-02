using System.Collections.Concurrent;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The kit's dialog for a question, in a real browser: in a host that draws it, <c>.Confirm("…")</c> asks in that dialog and not in
///     the browser's <c>confirm</c> or <c>prompt</c>, every way of closing it but Yes calls the action off, and Yes
///     lets the very press or submit go — with nothing sent while the reader is being asked.
/// </summary>
/// <remarks>
///     The page is <see cref="ConfirmActions" /> with the element added, so <c>ConfirmTests</c> beside
///     this is the same actions without it. Every step fails on a browser dialog: with the element there, one
///     appearing is the bug.
///     <para>
///         Two journeys: one load of the page with the dialog, every question asked and answered on it in turn (the
///         counts it shows go up step by step); and the same actions without the dialog, where the browser asks.
///     </para>
/// </remarks>
public sealed class ConfirmDialogTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string Field = Dialog + " [data-rask-confirm-dialog=field] input";

    [Fact]
    public async Task Every_question_asks_in_the_kit_dialog_sends_nothing_until_Yes_and_hands_focus_back()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        await session.StepAsync("a press opens the dialog with the heading over the question and sends nothing", async () =>
        {
            await page.FillAsync("#name", "Ada");
            session.Sent.Clear();

            await page.ClickAsync("#delete");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await page.WaitForTimeoutAsync(300);

            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=heading]")).ToHaveTextAsync("Confirm");
            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=message]")).ToHaveTextAsync("Delete it?");
            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=field]")).ToBeHiddenAsync();
            // What stays true however slow the machine is: the dialog is modal and the first Tab lands on one of its controls.
            await page.Keyboard.PressAsync("Tab");
            Assert.True(await page.Locator(Dialog).EvaluateAsync<bool>(
                "d => d.matches(':modal') && d.contains(document.activeElement) && document.activeElement.matches('button, input')"));
            Assert.Empty(session.Sent);
            Assert.Empty(session.BrowserDialogs);
        });

        // The first way closes the question the step before left open; every other asks it again. "Ada" still waits in
        // the field for the next action that goes, and none of these is one.
        var leftOpen = true;
        foreach (var way in new[] { "no", "escape" })
        {
            await session.StepAsync($"closing the dialog by {way} calls the action off and sends nothing", async () =>
            {
                session.Sent.Clear();
                if (!leftOpen)
                {
                    await page.ClickAsync("#delete");
                }

                leftOpen = false;
                await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
                await CloseAsync(page, way);
                await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
                await page.WaitForTimeoutAsync(300);

                Assert.Empty(session.Sent);
                await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=0");
                Assert.Empty(session.BrowserDialogs);
            });
        }

        await session.StepAsync("a press beside the question leaves it open: it asks for an answer", async () =>
        {
            await page.ClickAsync("#delete");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            // The backdrop: a corner of the viewport, well outside the centred panel.
            await page.Mouse.ClickAsync(5, 690);
            await page.WaitForTimeoutAsync(300);
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        });

        await session.StepAsync("focus returns to the control that was pressed", async () =>
        {
            await page.FocusAsync("#delete");

            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            // What stays true however slow the machine is: the dialog is modal and the first Tab lands on one of its controls.
            await page.Keyboard.PressAsync("Tab");
            var focusInside = await page.Locator(Dialog).EvaluateAsync<bool>(
                "d => d.matches(':modal') && d.contains(document.activeElement) && document.activeElement.matches('button, input')");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

            Assert.True(focusInside);
            Assert.Equal("delete", await session.Session.FocusAsync());
        });

        await session.StepAsync("yes runs the handler with the field waiting to go ahead of it", async () =>
        {
            await page.FillAsync("#name", "Ada");

            await page.ClickAsync("#delete");
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=1 name=Ada");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("a question with its own heading shows it and the next one shows the layout's again", async () =>
        {
            var heading = page.Locator(Dialog + " [data-rask-confirm-dialog=heading]");
            session.Sent.Clear();

            await page.ClickAsync("#remove");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            var own = await heading.TextContentAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            await page.ClickAsync("#delete");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

            Assert.Equal("Cég törlése", own);
            await Expect(heading).ToHaveTextAsync("Confirm");
            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=message]")).ToHaveTextAsync("Delete it?");
            Assert.Empty(session.Sent);
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        });

        await session.StepAsync("with expect, Yes waits for the answer typed exactly, case and all", async () =>
        {
            await page.ClickAsync("#wipe");
            await Expect(page.Locator(Field)).ToBeFocusedAsync();
            var disabledAtFirst = await page.Locator(Yes).IsDisabledAsync();
            await page.Keyboard.TypeAsync("delete");
            var disabledInAnotherCase = await page.Locator(Yes).IsDisabledAsync();
            await page.Keyboard.PressAsync("Enter");
            var openAfterEnterOnAMismatch = await page.Locator(Dialog).IsVisibleAsync();
            await page.FillAsync(Field, "DELETE");
            var disabledOnTheAnswer = await page.Locator(Yes).IsDisabledAsync();
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#wiped")).ToHaveTextAsync("wiped=1");
            Assert.True(disabledAtFirst);
            Assert.True(disabledInAnotherCase);
            Assert.True(openAfterEnterOnAMismatch);
            Assert.False(disabledOnTheAnswer);
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("Enter on the typed answer is Yes and the field is empty when asked again", async () =>
        {
            await page.ClickAsync("#wipe");
            await page.Keyboard.TypeAsync("DELETE");
            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator("#wiped")).ToHaveTextAsync("wiped=2");
            await page.ClickAsync("#wipe");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

            await Expect(page.Locator(Field)).ToHaveValueAsync("");
            Assert.True(await page.Locator(Yes).IsDisabledAsync());
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("a plain question after a typed one shows no field and Yes may be pressed", async () =>
        {
            // The typed question the step before left open.
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

            await page.ClickAsync("#delete");

            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=field]")).ToBeHiddenAsync();
            Assert.False(await page.Locator(Yes).IsDisabledAsync());
            Assert.Empty(session.BrowserDialogs);
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        });

        await session.StepAsync("a form that asks submits only on Yes and holds only then", async () =>
        {
            await page.ClickAsync("#send");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            var asked = await page.TextContentAsync(Dialog + " [data-rask-confirm-dialog=message]");
            var heldWhileAsked = await page.Locator("#send").IsDisabledAsync();
            await CloseAsync(page, "no");
            await page.WaitForTimeoutAsync(300);
            var sentAfterNo = await page.TextContentAsync("#sent");
            await page.ClickAsync("#send");
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=1");
            Assert.Equal("Send the order?", asked);
            Assert.False(heldWhileAsked);
            Assert.Equal("sent=0", sentAfterNo);
            Assert.Empty(session.BrowserDialogs);
        });
    }

    [Fact]
    public async Task Without_the_dialog_on_the_page_the_browser_asks_though_the_hooks_are_there()
    {
        await using var session = await HookSession.OpenAsync<ConfirmFallbackPage>(
            playwright, journey: nameof(ConfirmDialogTests) + ".Fallback");
        var page = session.Page;
        List<string> asked = [];
        page.Dialog += (_, dialog) =>
        {
            asked.Add(dialog.Type + ":" + dialog.Message);
            _ = dialog.AcceptAsync();
        };
        await session.HooksLoadedAsync();

        await session.StepAsync("without the dialog on the page the browser asks, though the hooks are there", async () =>
        {
            await page.ClickAsync("#delete");

            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=1 name=");
            Assert.Equal(["confirm:Delete it?"], asked);
        });
    }

    private static async Task CloseAsync(IPage page, string way)
    {
        switch (way)
        {
            case "no":
                await page.ClickAsync(Dialog + " [data-rask-confirm-dialog=no]");
                break;
            default:
                await page.Keyboard.PressAsync("Escape");
                break;
        }
    }

    private async Task<DialogSession> OpenAsync()
    {
        var sent = new ConcurrentQueue<string>();
        SocketHello? hello = null;
        var session = await HookSession.OpenAsync<ConfirmDialogPage>(playwright, beforeLoad: page =>
        {
            page.WebSocket += (_, socket) => socket.FrameSent += (_, frame) => sent.Enqueue(frame.Text ?? "");
            hello = SocketHello.Watch(page);
            return Task.CompletedTask;
        }, services: KitQuestions.Drawn, journey: nameof(ConfirmDialogTests));
        List<string> browserDialogs = [];
        session.Page.Dialog += (_, dialog) =>
        {
            browserDialogs.Add(dialog.Type + ":" + dialog.Message);
            _ = dialog.DismissAsync();
        };
        await session.HooksLoadedAsync();
        // The bundle having run says nothing of the socket: a hello sent after a journey cleared what was sent is no
        // frame of the journey's.
        await hello!.SentAsync();
        return new DialogSession(session, browserDialogs, sent);
    }

    private sealed record DialogSession(HookSession Session, List<string> BrowserDialogs, ConcurrentQueue<string> Sent) : IAsyncDisposable
    {
        public IPage Page => Session.Page;

        public Task StepAsync(string step, Func<Task> body) => Session.StepAsync(step, body);

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }
}

/// <summary><see cref="ConfirmActions" />, in a host that draws the kit's dialogs.</summary>
public sealed partial class ConfirmDialogPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm dialog"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        ConfirmActions
    ];
}

/// <summary><see cref="ConfirmActions" /> beside a kit modal that loads the hooks, and no dialog of the kit's for a question.</summary>
public sealed partial class ConfirmFallbackPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm fallback"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        ConfirmActions,
        Ui.Dialog.Id("other").Open(false)[Ui.DialogTitle["Another dialog"]]
    ];
}
