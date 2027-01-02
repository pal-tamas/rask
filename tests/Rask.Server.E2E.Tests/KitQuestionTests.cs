using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The app's one question, in the dialog the kit brings with nothing placed, or in a <c>Ui.AlertDialog</c> of the app's own (<c>ConfirmQuestion</c> in
///     tests/Rask.Ui.Sample): <c>.Confirm("…")</c> on a button and <c>Confirm.Ask</c> and <c>Require</c> from code are asked in it, each in its own words, and
///     the dialog's stand again for the next.
/// </summary>
public sealed class KitQuestionTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData("/questions", "#ui-confirm", "Confirm")]
    [InlineData("/questions/own", "#question", "Are you sure?")]
    public async Task Every_question_of_the_app_is_asked_in_its_one_dialog(string address, string its, string itsHeading)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(KitQuestionTests));
        var page = journey.Page;
        var dialog = page.Locator(its);
        var (heading, message, no, yes) = (Part("heading"), Part("message"), Part("no"), Part("go"));
        var answer = page.Locator("#answer");

        await journey.StepAsync("a press asks first and goes on with yes", async () =>
        {
            await page.GotoAsync(app.BaseUrl + address);
            await page.WaitForRask();
            await page.ClickAsync("#press");
            await Expect(heading).ToHaveTextAsync("Delete the parcel");
            await Expect(message).ToHaveTextAsync("Delete it?");
            await Expect(answer).ToHaveTextAsync("none");
            await yes.ClickAsync();
            await Expect(answer).ToHaveTextAsync("pressed");
            await Expect(dialog).ToBeHiddenAsync();
        });
        await journey.StepAsync("a question from code in words and a look of its own", async () =>
        {
            await page.ClickAsync("#own");
            await Expect(heading).ToHaveTextAsync("Kilometres");
            await Expect(no).ToHaveTextAsync("Nem");
            await Expect(yes).ToHaveTextAsync("Igen");
            await Expect(yes).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("ui-button-variant-default"));
            await no.ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(answer).ToHaveTextAsync("pressed");
        });
        await journey.StepAsync("the next is in the layout's words again, and both answers go on", async () =>
        {
            await page.ClickAsync("#ask");
            await Expect(heading).ToHaveTextAsync(itsHeading);
            await Expect(message).ToHaveTextAsync("Tell the driver?");
            await Expect(yes).ToHaveTextAsync("Yes");
            await Expect(yes).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("ui-button-variant-destructive"));
            await page.Keyboard.PressAsync("Escape");
            await Expect(answer).ToHaveTextAsync("no");
            await Expect(page.Locator("#ask")).ToBeFocusedAsync();
        });

        // One dialog is asked in, though the kit's stands in the page beside the app's own.
        await Expect(page.Locator("dialog[open]")).ToHaveCountAsync(0);

        ILocator Part(string name) => dialog.Locator($"[data-rask-confirm-dialog={name}]");
    }

    [Fact]
    public async Task An_answer_to_be_typed_is_typed_in_the_kits_dialog_and_yes_waits_for_it()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(KitQuestionTests) + "-typed");
        var page = journey.Page;
        var dialog = page.GetByRole(AriaRole.Alertdialog, new() { Name = "Confirm" });
        var (field, yes) = (dialog.GetByRole(AriaRole.Textbox, new() { Name = "Type oak to delete it." }), dialog.GetByRole(AriaRole.Button, new() { Name = "Yes" }));

        await journey.StepAsync("yes can be pressed once the answer is there", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/questions");
            await page.WaitForRask();
            await page.ClickAsync("#typed");
            await Expect(field).ToBeFocusedAsync();
            await Expect(yes).ToBeDisabledAsync();
            await field.FillAsync("oak");
            await yes.ClickAsync();
            await Expect(page.Locator("#answer")).ToHaveTextAsync("typed");
        });
        await journey.StepAsync("a question with nothing to type shows no field", async () =>
        {
            await page.ClickAsync("#ask");
            await Expect(yes).ToBeEnabledAsync();
            await Expect(dialog.GetByRole(AriaRole.Textbox)).ToHaveCountAsync(0);
        });
    }
}
