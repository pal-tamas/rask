using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     <c>.Confirm("…")</c> and <c>ConfirmLeave("…")</c> on the WebAssembly host, through the forms guide's demo, the UI
///     tab's modal example, and the UI tab's Confirm and Confirm leave pages with the demo they frame: the site's
///     layouts place <c>Ui.Confirm</c>, so the question is asked in that dialog before the click reaches .NET, and a
///     refused one changes nothing. The Server host's half is <c>ConfirmTests</c> and <c>ConfirmDialogTests</c> in
///     <c>Rask.Server.E2E.Tests</c>, which also hold the browser's own dialog where no layout placed one.
/// </summary>
/// <remarks>
///     Two journeys: the forms guide's demo with a layout's own words, and the UI tab's pages. Each loads a page once and
///     walks its demos in an order where what one leaves behind is what the next starts from.
/// </remarks>
public sealed class ConfirmWasmTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string Dialog = "#ui-confirm";
    private const string Heading = Dialog + " [data-rask-confirm-dialog=heading]";
    private const string Message = Dialog + " [data-rask-confirm-dialog=message]";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string No = Dialog + " [data-rask-confirm-dialog=no]";
    private const string Field = Dialog + " [data-rask-confirm-dialog=field] input";

    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_forms_guides_partners_ask_before_a_delete_and_a_layouts_own_words_name_the_dialog() => RunAsync(async () =>
    {
        var browserDialogs = Count();
        await Page.GotoAsync(Docs + "/guides/forms");
        await WaitForInteractiveAsync();
        var demo = Page.Locator("#fc-demo");
        await Expect(demo).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await demo.ScrollIntoViewIfNeededAsync();
        var left = Page.Locator("#fc-left");

        await StepAsync("No keeps the row and Yes deletes it", async () =>
        {
            var delete = Page.Locator("#fc-delete-Acme");

            await delete.ClickAsync();
            await Expect(Page.Locator(Message)).ToHaveTextAsync("Delete Acme?");
            await Page.ClickAsync(No);
            await Expect(Page.Locator(Dialog)).ToBeHiddenAsync();
            await Expect(left).ToHaveTextAsync("3 partners");
            await delete.ClickAsync();
            await Page.ClickAsync(Yes);

            await Expect(left).ToHaveTextAsync("2 partners", new() { Timeout = 10_000 });
            await Expect(delete).ToHaveCountAsync(0);
            Assert.Empty(browserDialogs);
        });

        await StepAsync("Yes waits for the name typed exactly", async () =>
        {
            await Page.ClickAsync("#fc-wipe-Globex");
            await Expect(Page.Locator(Field)).ToBeFocusedAsync();
            await Page.Keyboard.TypeAsync("globex");
            var disabledInAnotherCase = await Page.Locator(Yes).IsDisabledAsync();
            await Page.FillAsync(Field, "Globex");
            await Page.ClickAsync(Yes);

            // The demo writes the count as it is, one included.
            await Expect(left).ToHaveTextAsync("1 partners", new() { Timeout = 10_000 });
            Assert.True(disabledInAnotherCase);
            Assert.Empty(browserDialogs);
        });

        await StepAsync("a layout's own words name the dialog and its buttons", async () =>
        {
            await Page.GotoAsync("/demo/confirm-words/");
            await WaitForInteractiveAsync();

            await Page.ClickAsync("#uc-words-archive");
            await Expect(Page.Locator(Heading)).ToHaveTextAsync("Megerősítés");
            await Page.Locator(Dialog).GetByRole(AriaRole.Button, new() { Name = "Nem" }).ClickAsync();
            await Expect(Page.Locator(Dialog)).ToBeHiddenAsync();
            await Page.ClickAsync("#uc-words-delete");
            await Expect(Page.Locator(Heading)).ToHaveTextAsync("Cég törlése");
            await Page.Locator(Dialog).GetByRole(AriaRole.Button, new() { Name = "Igen" }).ClickAsync();

            await Expect(Page.Locator("#uc-words-left")).ToHaveTextAsync("2 cég", new() { Timeout = 10_000 });
            Assert.Empty(browserDialogs);
        });
    });

    [Fact]
    public Task The_ui_tabs_pages_ask_in_the_kits_dialog_from_a_click_a_form_code_and_a_link_and_before_a_note_is_left() => RunAsync(async () =>
    {
        var browserDialogs = Count();

        await StepAsync("the modal page's example asks in the kit's dialog and Escape calls it off", async () =>
        {
            await OpenUiPageAsync("modal", "Modal");
            var state = Page.Locator("#ui-confirm-state");

            await Page.ClickAsync("#ui-confirm-delete");
            await Expect(Page.Locator(Dialog)).ToBeVisibleAsync();
            await Expect(Page.Locator(Heading)).ToHaveTextAsync("Delete project?");
            await Page.Keyboard.PressAsync("Escape");
            await Expect(Page.Locator(Dialog)).ToBeHiddenAsync();
            await Expect(state).ToHaveTextAsync("The Rask project is still there.");
            await Page.ClickAsync("#ui-confirm-delete");
            await Page.ClickAsync(Yes);

            await Expect(state).ToHaveTextAsync("You deleted the project.", new() { Timeout = 10_000 });
            Assert.Empty(browserDialogs);
        });

        await StepAsync("the confirm page asks before a delete and before a form is sent", async () =>
        {
            await OpenUiPageAsync("confirm", "Confirm");
            var state = Page.Locator("#uc-state");

            await Page.ClickAsync("#uc-delete");
            await Expect(Page.Locator(Heading)).ToHaveTextAsync("Delete project?");
            await Page.ClickAsync(No);
            await Expect(Page.Locator(Dialog)).ToBeHiddenAsync();
            await Expect(state).ToHaveTextAsync("The Rask project is still there.");
            await Page.ClickAsync("#uc-send");
            await Expect(Page.Locator(Heading)).ToHaveTextAsync("Send the order?");
            await Page.ClickAsync(Yes);

            await Expect(Page.Locator("#uc-sent")).ToHaveTextAsync("Sent: Pancakes", new() { Timeout = 10_000 });
            Assert.Empty(browserDialogs);
        });

        await StepAsync("on a desktop a handler asks from code after its check and goes on with the answer", async () =>
        {
            await Page.SetViewportSizeAsync(1280, 800);

            await AskAboutMarchAsync(browserDialogs, alsoSaveApril: true);
        });

        await StepAsync("on a phone's screen the same question holds the focus and goes on with the answer", async () =>
        {
            await Page.SetViewportSizeAsync(390, 844);

            try
            {
                // April was saved by the step before, so asking for it again would now overlap: March alone here.
                await AskAboutMarchAsync(browserDialogs, alsoSaveApril: false);
            }
            finally
            {
                await Page.SetViewportSizeAsync(1280, 720);
            }
        });

        await StepAsync("a sign-out link asks in the catalog's words and is followed only after a yes", async () =>
        {
            // Last on this page: a yes moves the address to #signed-out.
            var signOut = Page.GetByTestId("ui-confirm-sign-out").GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" });

            await Page.ClickAsync("#uc-account");
            await signOut.ClickAsync();
            await Expect(Page.Locator(Heading)).ToHaveTextAsync("Sign out");
            await Expect(Page.Locator(Message)).ToHaveTextAsync("Are you sure you want to sign out?");
            await Page.ClickAsync(No);
            await Expect(Page.Locator(Dialog)).ToBeHiddenAsync();
            var stayed = Page.Url;
            await Page.ClickAsync("#uc-account");
            await signOut.ClickAsync();
            await Page.ClickAsync(Yes);

            await Expect(Page).ToHaveURLAsync(new Regex("#signed-out$"), new() { Timeout = 10_000 });
            Assert.DoesNotContain("#signed-out", stayed, StringComparison.Ordinal);
            Assert.Empty(browserDialogs);
        });

        await StepAsync("the confirm leave page keeps an unsaved note when the reader stays", async () =>
        {
            await OpenUiPageAsync("confirm-leave", "Confirm leave");
            var leave = Page.Locator("#ui-confirm-leave");

            await Page.Locator("#ucl-input").FillAsync("remember the milk");
            await Page.Locator("[data-ui-sidebar] nav[data-ui-navlist]").GetByRole(AriaRole.Link, new() { Name = "Modal", Exact = true }).ClickAsync();
            await Expect(leave).ToBeVisibleAsync();
            await Expect(leave.Locator("h2")).ToHaveTextAsync("Leave without saving your note?");
            await leave.GetByRole(AriaRole.Button, new() { Name = "Stay" }).ClickAsync();
            await Expect(leave).ToBeHiddenAsync();
            await Expect(Page.Locator("#ucl-input")).ToHaveValueAsync("remember the milk");
            Assert.Contains("/ui/confirm-leave", Page.Url, StringComparison.Ordinal);
            await Page.ClickAsync("#ucl-save");

            await Expect(Page.Locator("#ucl-saved")).ToHaveTextAsync("Saved: remember the milk", new() { Timeout = 10_000 });
            await Expect(Page.Locator("#ucl-form")).ToHaveAttributeAsync("data-rask-saved", "1");
            Assert.Empty(browserDialogs);
        });
    });

    // The ask-from-code demo: March is already saved, so saving it asks; April is not, so saving it goes ahead.
    private async Task AskAboutMarchAsync(List<string> browserDialogs, bool alsoSaveApril)
    {
        var state = Page.Locator("#uc-ask-state");
        var march = Page.Locator("#uc-ask-march");

        await march.ClickAsync();
        await Expect(Page.Locator(Heading)).ToHaveTextAsync("Overlapping period");
        await Expect(Page.Locator(Message)).ToHaveTextAsync("March overlaps a period already saved. Save it anyway?");
        var look = await Page.Locator(Yes).GetAttributeAsync("class");
        var label = await Page.Locator(Dialog + " [data-rask-confirm-dialog=go] > span").TextContentAsync();
        // The modal's focus placeholder holds focus for an instant and then leaves it on nothing (ui.css), so what
        // stays true however slow the machine is: the dialog is modal and the first Tab lands on one of its controls.
        await Page.Keyboard.PressAsync("Tab");
        var focusInside = await Page.Locator(Dialog).EvaluateAsync<bool>(
            "d => d.matches(':modal') && d.contains(document.activeElement) && document.activeElement.matches('button, input')");
        await Page.Keyboard.PressAsync("Escape");
        await Expect(state).ToHaveTextAsync("March was not saved.", new() { Timeout = 10_000 });
        var focusBack = await march.EvaluateAsync<bool>("b => b === document.activeElement");
        var askedForApril = false;
        if (alsoSaveApril)
        {
            await Page.ClickAsync("#uc-ask-april");
            await Expect(state).ToHaveTextAsync("April is saved.", new() { Timeout = 10_000 });
            askedForApril = await Page.Locator(Dialog).IsVisibleAsync();
        }

        await march.ClickAsync();
        await Page.ClickAsync(No);
        await Expect(state).ToHaveTextAsync("March was not saved.", new() { Timeout = 10_000 });
        await march.ClickAsync();
        await Page.ClickAsync(Yes);

        await Expect(state).ToHaveTextAsync("March is saved.", new() { Timeout = 10_000 });
        await Expect(Page.Locator(Dialog)).ToBeHiddenAsync();
        Assert.Contains("bg-accent", look, StringComparison.Ordinal);
        Assert.DoesNotContain("bg-red-500", look, StringComparison.Ordinal);
        Assert.Equal("Save anyway", label);
        Assert.True(focusInside);
        Assert.True(focusBack);
        Assert.False(askedForApril);
        Assert.Empty(browserDialogs);
    }

    // Every browser dialog that appears: with the kit's dialog on the page, one appearing is the bug.
    private List<string> Count()
    {
        List<string> asked = [];
        Page.Dialog += (_, dialog) =>
        {
            asked.Add(dialog.Type + ":" + dialog.Message);
            _ = dialog.DismissAsync();
        };
        return asked;
    }
}
