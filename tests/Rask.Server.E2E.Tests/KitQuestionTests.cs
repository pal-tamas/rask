using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The app's one question, a <c>Ui.AlertDialog</c> of its own (<c>ConfirmQuestion</c> in tests/Rask.Ui.Sample): <c>.Confirm("…")</c> on a button and
///     <c>Confirm.Ask</c> and <c>Require</c> from code are asked in it, each in its own words, and the layout's stand again for the next.
/// </summary>
public sealed class KitQuestionTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Every_question_of_the_app_is_asked_in_its_one_dialog()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(KitQuestionTests));
        var page = journey.Page;
        var dialog = page.Locator("#question");
        var (heading, message, no, yes) = (Part("heading"), Part("message"), Part("no"), Part("go"));
        var answer = page.Locator("#answer");

        await journey.StepAsync("a press asks first and goes on with yes", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/questions");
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
            await Expect(heading).ToHaveTextAsync("Are you sure?");
            await Expect(message).ToHaveTextAsync("Tell the driver?");
            await Expect(yes).ToHaveTextAsync("Yes");
            await Expect(yes).ToHaveClassAsync(new System.Text.RegularExpressions.Regex("ui-button-variant-destructive"));
            await page.Keyboard.PressAsync("Escape");
            await Expect(answer).ToHaveTextAsync("no");
            await Expect(page.Locator("#ask")).ToBeFocusedAsync();
        });

        ILocator Part(string name) => dialog.Locator($"[data-rask-confirm-dialog={name}]");
    }
}
