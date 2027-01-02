using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     <c>await Ui.Confirm.Ask("…")</c> on the Server host, at a desktop's width and a phone's: a handler asks after the
///     press, the layout's dialog opens with the question, and the handler goes on with the answer — true for Yes,
///     false for No, the close button and Escape — with focus moved in and handed back.
/// </summary>
/// <remarks>
///     The WebAssembly host's half is <c>ConfirmWasmTests</c> in <c>Rask.Site.E2E.Tests</c>. One journey: every way of
///     answering, a question in words of its own and two questions at once at a desk's width; then, reloaded at a
///     phone's, the ways of answering the phone was asked about before.
/// </remarks>
public sealed class ConfirmAskTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string Message = Dialog + " [data-rask-confirm-dialog=message]";

    // The steps are ordered so that every answer differs from the one before it, so waiting for it waits for this
    // step's answer: a close that answered nothing cannot pass on what the step before left on the page.
    [Fact]
    public async Task A_question_asked_from_code_answers_with_what_the_reader_pressed_at_a_desks_width_and_a_phones()
    {
        await using var session = await HookSession.OpenAsync<ConfirmAskPage>(
            playwright, new BrowserNewContextOptions { ViewportSize = new() { Width = 1280, Height = 800 } }, journey: nameof(ConfirmAskTests));
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("at 1280 px, No answers false", () => ClosingAnswersFalseAsync(session, "no"));
        await session.StepAsync("at 1280 px, Yes after a press answers true and focus goes back to the button", () => YesAnswersTrueAsync(session));
        await session.StepAsync("at 1280 px, Escape answers false", () => ClosingAnswersFalseAsync(session, "escape"));

        await session.StepAsync("two questions at once are asked one after the other", async () =>
        {
            await page.ClickAsync("#ask-twice");
            await Expect(page.Locator(Message)).ToHaveTextAsync("First?");
            await page.ClickAsync(Yes);
            await Expect(page.Locator(Message)).ToHaveTextAsync("Second?");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await page.Keyboard.PressAsync("Escape");

            await Expect(page.Locator("#answer")).ToHaveTextAsync("yes,no");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        });

        await session.StepAsync("a question with words of its own and a primary Yes leaves the layout's for the next", async () =>
        {
            var heading = page.Locator(Dialog + " [data-rask-confirm-dialog=heading]");

            await page.ClickAsync("#ask-own");
            await Expect(heading).ToHaveTextAsync("Km");
            var own = await WordsAsync(page);
            var ownLook = await page.Locator(Yes).GetAttributeAsync("class");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#answer")).ToHaveTextAsync("no");
            await page.ClickAsync("#ask");
            await Expect(heading).ToHaveTextAsync("Confirm");
            var layouts = await WordsAsync(page);
            var layoutsLook = await page.Locator(Yes).GetAttributeAsync("class");
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#answer")).ToHaveTextAsync("yes");
            Assert.Equal(("Nem", "Igen"), own);
            Assert.Equal(("No", "Yes"), layouts);
            Assert.Contains("bg-old-accent", ownLook, StringComparison.Ordinal);
            Assert.DoesNotContain("bg-red-500", ownLook, StringComparison.Ordinal);
            Assert.Contains("bg-red-500", layoutsLook, StringComparison.Ordinal);
        });

        await session.StepAsync("a No to a required question stops the handler there and the button works again at once", async () =>
        {
            await page.ClickAsync("#require");
            await Expect(page.Locator(Message)).ToHaveTextAsync("Delete it?");
            await CloseAsync(page, "no");
            await Expect(page.Locator("#required")).ToHaveTextAsync("asked 1, deleted 0");
            await page.ClickAsync("#require");
            await page.ClickAsync(Yes);

            await Expect(page.Locator("#required")).ToHaveTextAsync("asked 2, deleted 1");
        });

        await session.StepAsync("a No in a form's submit keeps it as typed, unsaved and asking before it is left", async () =>
        {
            await page.FillAsync("#name", "Grace");
            await page.ClickAsync("#save");
            await Expect(page.Locator(Message)).ToHaveTextAsync("Save it anyway?");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

            await Expect(page.Locator("#save")).ToBeEnabledAsync();
            await Expect(page.Locator("#name")).ToHaveValueAsync("Grace");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 0");
            await Expect(page.Locator("form")).Not.ToHaveAttributeAsync("data-rask-saved", new System.Text.RegularExpressions.Regex(".*"));
            await page.ClickAsync("#save");
            await page.ClickAsync(Yes);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved 1");
        });

        await session.StepAsync("at 1280 px, the close button answers false", () => ClosingAnswersFalseAsync(session, "x"));

        await session.StepAsync("reloaded at a phone's 390 px, No answers false", async () =>
        {
            await page.SetViewportSizeAsync(390, 844);
            await page.ReloadAsync();
            await session.HooksLoadedAsync();

            await ClosingAnswersFalseAsync(session, "no");
        });
        await session.StepAsync("at 390 px, Yes after a press answers true and focus goes back to the button", () => YesAnswersTrueAsync(session));
        await session.StepAsync("at 390 px, Escape answers false", () => ClosingAnswersFalseAsync(session, "escape"));
    }

    private static async Task YesAnswersTrueAsync(HookSession session)
    {
        var page = session.Page;

        await page.ClickAsync("#ask");
        // The closed dialog still holds the question a step before asked: open is what says this one was asked.
        await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
        await Expect(page.Locator(Message)).ToHaveTextAsync("Save it anyway?");
        // The modal's focus placeholder holds focus for an instant and then leaves it on nothing (ui.css), so what
        // stays true however slow the machine is: the dialog is modal and the first Tab lands on one of its controls.
        await page.Keyboard.PressAsync("Tab");
        var focusInside = await page.Locator(Dialog).EvaluateAsync<bool>(
            "d => d.matches(':modal') && d.contains(document.activeElement) && document.activeElement.matches('button, input')");
        await page.ClickAsync(Yes);

        await Expect(page.Locator("#answer")).ToHaveTextAsync("yes");
        await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        Assert.True(focusInside);
        Assert.Equal("ask", await session.FocusAsync());
    }

    private static async Task ClosingAnswersFalseAsync(HookSession session, string way)
    {
        var page = session.Page;

        await page.ClickAsync("#ask");
        await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
        await CloseAsync(page, way);

        await Expect(page.Locator("#answer")).ToHaveTextAsync("no");
        await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        Assert.Equal("ask", await session.FocusAsync());
    }

    private static async Task<(string No, string Yes)> WordsAsync(IPage page) =>
        ((await page.TextContentAsync(Dialog + " [data-rask-confirm-dialog=no]"))!,
            (await page.TextContentAsync(Dialog + " [data-rask-confirm-dialog=go] > span"))!);

    private static async Task CloseAsync(IPage page, string way)
    {
        switch (way)
        {
            case "no":
                await page.ClickAsync(Dialog + " [data-rask-confirm-dialog=no]");
                break;
            case "x":
                await page.ClickAsync(Dialog + " button[aria-label='Close modal']");
                break;
            default:
                await page.Keyboard.PressAsync("Escape");
                break;
        }
    }
}

/// <summary>Buttons whose handlers ask from code, beside the kit's dialog placed as a layout would.</summary>
public sealed partial class ConfirmAskPage : Component
{
    private readonly Crewed _crew = new();
    private string _answer = "";
    private int _asked;
    private int _deleted;
    private int _saved;

    protected override Component? HeadAssets => Markup.Title["confirm ask"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("answer")[_answer],
        Button.Id("ask").OnClick(Ask)["ask"],
        Button.Id("ask-own").OnClick(AskOwn)["ask own"],
        Button.Id("ask-twice").OnClick(AskTwice)["ask twice"],
        P.Id("required")[$"asked {_asked}, deleted {_deleted}"],
        Button.Id("require").OnClick(Delete)["delete"],
        P.Id("saved")[$"saved {_saved}"],
        Form.Model(_crew).ConfirmLeave("Leave?").OnSubmit(Save)[(_, f) => [
            Input.Bind(() => _crew.Name).Id("name"),
            Button.Id("save").Type(ButtonType.Submit).Disabled(f.Submitting)["save"]
        ]],
        Ui.Confirm
    ];

    private async Task Ask() => _answer = Said(await Ui.Confirm.Ask("Save it anyway?"));

    private async Task AskOwn() =>
        _answer = Said(await Ui.Confirm.Heading("Km").No("Nem").Yes("Igen").Primary().Ask("Rögzíti a km-t?"));

    private async Task AskTwice()
    {
        var first = Ui.Confirm.Ask("First?");
        var second = Ui.Confirm.Ask("Second?");
        _answer = Said(await first) + "," + Said(await second);
    }

    private async Task Delete()
    {
        _asked++;
        await Ui.Confirm.Require("Delete it?");
        _deleted++;
    }

    private async Task Save()
    {
        await Ui.Confirm.Require("Save it anyway?");
        _saved++;
    }

    private static string Said(bool yes) => yes ? "yes" : "no";

    private sealed class Crewed
    {
        public string Name { get; set; } = "";
    }
}
