using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // small test pages; their <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     #1245: a chat box empties itself. A bound field that waits for the next action goes with the submit, whose
///     handler sets it to "", and the browser shows what the page says — the field is still focused, and the last
///     render had it empty too. A render that knows nothing newer still leaves what is being typed alone.
/// </summary>
/// <remarks>
///     One journey over the chat box of plain Core controls and one over the kit's: a message sent with Enter, a
///     textarea sent twice, a password, a render nobody asked for over what is typed next, and an action that keeps
///     the value. That a password's text is in no frame the server sends is <c>SecretHeardTests</c>' (Rask.Server.Tests).
/// </remarks>
public sealed class EmptiedOnSubmitTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_core_chat_box_empties_what_its_submit_empties_and_keeps_what_is_typed_next()
    {
        await using var session = await HookSession.OpenAsync<ChatCorePage>(playwright, journey: nameof(EmptiedOnSubmitTests) + "-core");

        await ChatStepsAsync(session);
    }

    [Fact]
    public async Task The_kit_chat_box_empties_what_its_submit_empties_and_keeps_what_is_typed_next()
    {
        await using var session = await HookSession.OpenAsync<ChatKitPage>(playwright, journey: nameof(EmptiedOnSubmitTests) + "-kit");

        await ChatStepsAsync(session);
    }

    // Each step starts where the one before left the box: empty, the server holding it empty too.
    private static async Task ChatStepsAsync(HookSession session)
    {
        var page = session.Page;

        await session.StepAsync("Enter in a chat box sends the message and empties the box it is still in", async () =>
        {
            await Ready(page);
            await page.Locator("#message").PressSequentiallyAsync("hello");
            await page.Locator("#message").PressAsync("Enter");

            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=hello|");
            await Expect(page.Locator("#message")).ToHaveValueAsync("");
            await Expect(page.Locator("#message")).ToBeFocusedAsync();
        });
        await session.StepAsync("a textarea the submit empties is empty and a second message goes the same way", async () =>
        {
            await page.Locator("#notes").PressSequentiallyAsync("first");
            await page.ClickAsync("#send");
            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=|first");
            await page.Locator("#notes").PressSequentiallyAsync("second");
            await page.ClickAsync("#send");

            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=|second");
            await Expect(page.Locator("#notes")).ToHaveValueAsync("");
        });
        await session.StepAsync("a password the submit empties is empty", async () =>
        {
            await page.Locator("#secret").PressSequentiallyAsync("hunter2-correct-horse");
            await page.Locator("#secret").PressAsync("Enter");

            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=|");
            await Expect(page.Locator("#secret")).ToHaveValueAsync("");
        });
        await session.StepAsync("what is typed after the box was emptied survives a render nobody asked for", async () =>
        {
            await page.Locator("#message").PressSequentiallyAsync("hi");
            await page.Locator("#message").PressAsync("Enter");
            await Expect(page.Locator("#message")).ToHaveValueAsync("");

            await page.ClickAsync("#later");
            await page.Locator("#message").PressSequentiallyAsync("next");
            await Expect(page.Locator("#ticked")).ToHaveTextAsync("ticks=1");

            await Expect(page.Locator("#message")).ToHaveValueAsync("next");
            await page.Locator("#message").PressAsync("Enter");
            await Expect(page.Locator("#sent")).ToHaveTextAsync("sent=next|");
        });
        await session.StepAsync("an action that keeps the value leaves what was typed", async () =>
        {
            await page.Locator("#message").PressSequentiallyAsync("kept");
            await page.ClickAsync("#peek");

            await Expect(page.Locator("#peeked")).ToHaveTextAsync("peeked=kept");
            await Expect(page.Locator("#message")).ToHaveValueAsync("kept");
        });
    }

    // The page is live once a press reaches the server and comes back.
    private static async Task Ready(IPage page)
    {
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#is-ready")).ToHaveTextAsync("ready");
    }
}

/// <summary>What both chat pages hold.</summary>
public sealed class ChatDraft
{
    public string Message { get; set; } = "";

    public string Notes { get; set; } = "";

    public string Secret { get; set; } = "";
}

/// <summary>A chat box of plain Core controls.</summary>
public sealed partial class ChatCorePage : Component
{
    private readonly ChatDraft _draft = new();
    private string _sent = "";
    private string _peeked = "";
    private int _ticks;
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["emptied on submit, core"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("sent")[$"sent={_sent}"],
        P.Id("peeked")[$"peeked={_peeked}"],
        P.Id("ticked")[$"ticks={_ticks}"],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("later").OnClick(TickLater)["later"],
        Button.Id("peek").OnClick(() => _peeked = _draft.Message)["peek"],
        Form.Model(_draft).OnSubmit(Send).NoValidate(true)[
            Input.Bind(() => _draft.Message).Id("message"),
            Textarea.Bind(() => _draft.Notes).Id("notes"),
            Input.Bind(() => _draft.Secret).Type(InputType.Password).Id("secret"),
            Button.Type(ButtonType.Submit).Id("send")["send"]
        ]
    ];

    private async Task TickLater()
    {
        await Task.Delay(300);
        _ticks++;
    }

    private void Send(ChatDraft draft)
    {
        _sent = $"{draft.Message}|{draft.Notes}";
        draft.Message = "";
        draft.Notes = "";
        draft.Secret = "";
    }
}

/// <summary>The same chat box drawn with the kit's controls.</summary>
public sealed partial class ChatKitPage : Component
{
    private readonly ChatDraft _draft = new();
    private string _sent = "";
    private string _peeked = "";
    private int _ticks;
    private bool _ready;

    protected override Component? HeadAssets => Markup.Title["emptied on submit, kit"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("sent")[$"sent={_sent}"],
        P.Id("peeked")[$"peeked={_peeked}"],
        P.Id("ticked")[$"ticks={_ticks}"],
        P.Id("is-ready")[_ready ? "ready" : "loading"],
        Button.Id("ready").OnClick(() => _ready = true)["ready"],
        Button.Id("later").OnClick(TickLater)["later"],
        Button.Id("peek").OnClick(() => _peeked = _draft.Message)["peek"],
        Form.Model(_draft).OnSubmit(Send).NoValidate(true)[
            Ui.Field[Ui.Input.Bind(() => _draft.Message).Id("message")],
            Ui.Field[Ui.Textarea.Bind(() => _draft.Notes).Id("notes")],
            Ui.Field[Ui.Input.Bind(() => _draft.Secret).Type(InputType.Password).Id("secret")],
            Ui.Button.Submit.Id("send")["send"]
        ]
    ];

    private async Task TickLater()
    {
        await Task.Delay(300);
        _ticks++;
    }

    private void Send(ChatDraft draft)
    {
        _sent = $"{draft.Message}|{draft.Notes}";
        draft.Message = "";
        draft.Notes = "";
        draft.Secret = "";
    }
}
