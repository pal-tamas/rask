using System.Collections.Concurrent;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>.Confirm("…")</c> — Livewire's <c>wire:confirm</c> — in a real browser: the browser's dialog is asked before a
///     click or a submit leaves it, and an action the reader refused sends nothing at all.
/// </summary>
/// <remarks>
///     What was sent is read off the socket, because a refused action and a lost one look the same from the page.
///     The WebAssembly host's half is <c>ConfirmWasmTests</c> in <c>Rask.Site.E2E.Tests</c>. One journey over one load:
///     a dismissed confirm, an accepted one, the prompt and the form that asks, in turn.
/// </remarks>
public sealed class ConfirmTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_browser_asks_before_a_press_or_a_submit_goes_and_what_the_reader_refused_sends_nothing()
    {
        var sent = new ConcurrentQueue<string>();
        await using var session = await HookSession.OpenAsync<ConfirmPage>(playwright, beforeLoad: Listen(sent), journey: nameof(ConfirmTests));
        var page = session.Page;
        // One listener for the journey, answering each dialog with what the step's `reply` says — null dismisses it, a
        // string accepts it (typed into a prompt) — and recording it as "<type>:<message>" for the step to read.
        List<string> asked = [];
        Func<IDialog, string?> reply = _ => null;
        page.Dialog += (_, dialog) =>
        {
            asked.Add(dialog.Type + ":" + dialog.Message);
            _ = reply(dialog) is { } text ? dialog.AcceptAsync(text) : dialog.DismissAsync();
        };

        await session.StepAsync("a dismissed confirm sends neither the click nor the field waiting to go with it", async () =>
        {
            asked.Clear();
            reply = _ => null;
            await page.FillAsync("#name", "Ada");
            sent.Clear();

            await page.ClickAsync("#delete");
            await page.WaitForTimeoutAsync(300);

            Assert.Equal(["confirm:Delete it?"], asked);
            Assert.DoesNotContain(sent, frame => frame.Contains("Ada", StringComparison.Ordinal) || frame.Contains("click", StringComparison.Ordinal));
            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=0");
        });

        await session.StepAsync("an accepted confirm sends the click and the field ahead of it", async () =>
        {
            asked.Clear();
            reply = _ => "";
            await page.FillAsync("#name", "Ada");

            await page.ClickAsync("#delete");

            await Expect(page.Locator("#deleted")).ToHaveTextAsync("deleted=1 name=Ada");
            Assert.Equal(["confirm:Delete it?"], asked);
        });

        await session.StepAsync("the prompt goes only when the answer is typed exactly", async () =>
        {
            asked.Clear();
            var typed = new Queue<string>(["delete", "DELETE"]);
            reply = _ => typed.Dequeue();

            await page.ClickAsync("#wipe");
            await page.ClickAsync("#wipe");

            await Expect(page.Locator("#wiped")).ToHaveTextAsync("wiped=1");
            Assert.Equal(["prompt:Type DELETE to wipe it", "prompt:Type DELETE to wipe it"], asked);
        });

        await session.StepAsync("a form that asks submits only once the reader said yes", async () =>
        {
            asked.Clear();
            var answers = new Queue<string?>([null, ""]);
            reply = _ => answers.Dequeue();

            await page.ClickAsync("#send");
            await page.ClickAsync("#send");

            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=1");
            Assert.Equal(["confirm:Send the order?", "confirm:Send the order?"], asked);
        });
    }

    // Every frame the page sends over its socket, from the first.
    private static Func<IPage, Task> Listen(ConcurrentQueue<string> sent) => page =>
    {
        page.WebSocket += (_, socket) => socket.FrameSent += (_, frame) => sent.Enqueue(frame.Text ?? "");
        return Task.CompletedTask;
    };
}

internal sealed class ConfirmOrder
{
    public string Item { get; set; } = "";
}

/// <summary>The page <see cref="ConfirmActions" /> is on, alone: every question is the browser's.</summary>
public sealed partial class ConfirmPage : Component
{
    protected override Component? HeadAssets => Markup.Title["confirm"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => ConfirmActions;
}

/// <summary>A button, a prompt and a form that each ask first, beside a field that waits for the next action.</summary>
public sealed partial class ConfirmActions : Component
{
    private readonly ConfirmOrder _order = new();
    private readonly ConfirmOrder _draft = new();
    private int _deleted;
    private int _wiped;
    private int _sent;

    protected override Component? Render() =>
    [
        P.Id("deleted")[_deleted == 0 ? "deleted=0" : $"deleted={_deleted} name={_draft.Item}"],
        P.Id("wiped")[$"wiped={_wiped}"],
        P.Id("sent")[$"sent={_sent}"],
        Input.Bind(() => _draft.Item).Id("name"),
        Button.Id("delete").OnClick(() => _deleted++).Confirm("Delete it?")["delete"],
        Button.Id("wipe").OnClick(() => _wiped++).Confirm("Type DELETE to wipe it", expect: "DELETE")["wipe"],
        Button.Id("remove").OnClick(() => _deleted++).Confirm("Biztosan törli a céget?", heading: "Cég törlése")["remove"],
        Form.Model(_order).OnSubmit(_ => _sent++).Confirm("Send the order?")[
            Button.Type(ButtonType.Submit).Id("send")["send"]
        ]
    ];
}
