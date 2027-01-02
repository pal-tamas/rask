using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     <c>Ui.ConfirmLeave</c> in a real browser: with it on the page, a guarded form asks in that dialog and not
///     in the browser's <c>confirm</c>, every way of closing it but one keeps the reader where they were, and
///     that one carries on with the navigation that was asked for.
/// </summary>
/// <remarks>
///     The page is <see cref="LeaveGuardPage" /> with the element added, so <c>ConfirmLeaveHookTests</c> beside
///     this is the same journeys without it. Every step fails on a browser dialog: with the element there, one
///     appearing is the bug.
///     <para>
///         One journey: the form typed into once and asked about by a press, every way of staying, the keyboard and
///         a navigation from code; then, from a fresh load each, Leave on a link, Back, and a form nobody typed into.
///     </para>
/// </remarks>
public sealed class ConfirmLeaveDialogTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm-leave";

    [Fact]
    public async Task A_guarded_form_asks_in_the_kit_dialog_staying_keeps_the_page_and_leaving_carries_on()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        await session.StepAsync("a press on a nav link opens the dialog with the form's own message and sends nothing", async () =>
        {
            await page.FillAsync("#title", "Minutes");
            await page.ClickAsync("#to-list");

            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await Expect(page.Locator(Dialog + " h2")).ToHaveTextAsync("Leave without saving?");
            // The modal's focus placeholder holds focus for an instant and then leaves it on nothing (ui.css), so what
            // stays true however slow the machine is: the dialog is modal and the first Tab lands on one of its controls.
            await page.Keyboard.PressAsync("Tab");
            Assert.True(await page.Locator(Dialog).EvaluateAsync<bool>(
                "d => d.matches(':modal') && d.contains(document.activeElement) && document.activeElement.matches('button, input')"));
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
            Assert.Empty(session.BrowserDialogs);
        });

        // The first way closes the question the step before left open; every other asks it again. Each press on
        // "count" after it reaches the server, so the count goes up by one a step.
        var counted = 0;
        foreach (var way in new[] { "stay", "x", "escape", "outside" })
        {
            await session.StepAsync($"closing the dialog by {way} keeps the page and what was typed", async () =>
            {
                if (counted > 0)
                {
                    await page.ClickAsync("#to-list");
                }

                await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

                await CloseAsync(page, way);
                await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
                await page.ClickAsync("#count");

                counted++;
                await Expect(page.Locator("#counted")).ToHaveTextAsync($"count={counted}");
                await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
                await Expect(page.Locator("#title")).ToHaveValueAsync("Minutes");
                Assert.Equal("/", new Uri(page.Url).AbsolutePath);
                Assert.Empty(session.BrowserDialogs);
            });
        }

        await session.StepAsync("the dialog carries the labels the layout gave it and focus returns to the page when it closes", async () =>
        {
            await page.FillAsync("#title", "Minutes");
            await page.FocusAsync("#to-list");

            await page.Keyboard.PressAsync("Enter");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            var labels = await page.Locator(Dialog + " .flex button").AllInnerTextsAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

            Assert.Equal(["Nem", "Igen"], labels.Select(label => label.Trim()));
            Assert.Equal("to-list", await page.EvaluateAsync<string>("() => document.activeElement.id"));
        });

        await session.StepAsync("a navigation from front-end code waits for the dialog and Leave makes it", async () =>
        {
            await page.FillAsync("#title", "Minutes");

            await page.EvaluateAsync("() => window.__raskHost.navigate('/list?from=code')");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            var pathWhileAsked = await page.TextContentAsync("#path");
            await page.ClickAsync(Dialog + " [data-rask-leave=go]");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Equal("path=/", pathWhileAsked);
            Assert.EndsWith("/list?from=code", page.Url, StringComparison.Ordinal);
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("Leave carries on to the page the link led to, and the form that left guards nothing", async () =>
        {
            await FreshAsync(session.Session);
            await page.FillAsync("#title", "Minutes");
            await page.ClickAsync("#to-list");

            await page.ClickAsync(Dialog + " [data-rask-leave=go]");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await page.ClickAsync("#to-other");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/other");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            Assert.Equal("/other", new Uri(page.Url).AbsolutePath);
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("staying after Back leaves the address and the history where they were, and Leave goes back", async () =>
        {
            await FreshAsync(session.Session);
            await page.ClickAsync("#to-list");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await page.ClickAsync("#to-form");
            await page.FillAsync("#title", "Minutes");

            await page.EvaluateAsync("() => history.back()");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await CloseAsync(page, "stay");
            await page.ClickAsync("#count");
            await Expect(page.Locator("#counted")).ToHaveTextAsync("count=1");
            var addressAfterStaying = new Uri(page.Url).AbsolutePath;
            var pathAfterStaying = await page.TextContentAsync("#path");
            var typedAfterStaying = await page.InputValueAsync("#title");
            await page.EvaluateAsync("() => history.back()");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await page.ClickAsync(Dialog + " [data-rask-leave=go]");

            // One entry back from where the reader stayed is the list: the refused Back moved nothing.
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Equal("/", addressAfterStaying);
            Assert.Equal("path=/", pathAfterStaying);
            Assert.Equal("Minutes", typedAfterStaying);
            Assert.Equal("/list", new Uri(page.Url).AbsolutePath);
            Assert.Empty(session.BrowserDialogs);
        });

        // A dialog's `close` event is a task of its own, fired after the close. A question asked again before it fired — the
        // reader stays, and code navigates in the same moment — was answered by that late event: it cleared the new
        // question, and Leave then went nowhere (this journey's code-navigation step failed that way under load).
        await session.StepAsync("a question asked again before the last one's close event has fired still carries on with Leave", async () =>
        {
            await FreshAsync(session.Session);
            await page.FillAsync("#title", "Minutes");
            await page.ClickAsync("#to-list");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

            await page.EvaluateAsync("""
                () => {
                    document.querySelector('#ui-confirm-leave').close();
                    window.__raskHost.navigate('/list?from=code');
                }
                """);
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await page.ClickAsync(Dialog + " [data-rask-leave=go]");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.EndsWith("/list?from=code", page.Url, StringComparison.Ordinal);
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("a form nobody typed into and a save that goes elsewhere never open the dialog", async () =>
        {
            await FreshAsync(session.Session);

            await page.ClickAsync("#to-list");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await page.ClickAsync("#to-form");
            await page.FillAsync("#title", "go");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=go");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            Assert.Empty(session.BrowserDialogs);
        });
    }

    // A fresh load of the form, from a page that holds no form, so the browser is never asked about the reload: what
    // the reader typed and where history stands are the step's own.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
    }

    private static async Task CloseAsync(IPage page, string way)
    {
        switch (way)
        {
            case "stay":
                await page.ClickAsync(Dialog + " .flex button:not([data-rask-leave])");
                break;
            case "x":
                await page.ClickAsync(Dialog + " button[aria-label='Close modal']");
                break;
            case "escape":
                await page.Keyboard.PressAsync("Escape");
                break;
            default:
                // The backdrop: a corner of the viewport, well outside the centred panel.
                await page.Mouse.ClickAsync(5, 690);
                break;
        }
    }

    private async Task<DialogSession> OpenAsync()
    {
        var session = await HookSession.OpenAsync<LeaveDialogPage>(playwright, journey: nameof(ConfirmLeaveDialogTests));
        List<string> browserDialogs = [];
        session.Page.Dialog += (_, dialog) =>
        {
            browserDialogs.Add(dialog.Type + ":" + dialog.Message);
            _ = dialog.DismissAsync();
        };
        await session.HooksLoadedAsync();
        return new DialogSession(session, browserDialogs);
    }

    private sealed record DialogSession(HookSession Session, List<string> BrowserDialogs) : IAsyncDisposable
    {
        public IPage Page => Session.Page;

        public Task StepAsync(string step, Func<Task> body) => Session.StepAsync(step, body);

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }
}

/// <summary><see cref="LeaveGuardPage" />'s form and links, with the kit's dialog placed beside them as a layout would.</summary>
public sealed partial class LeaveDialogPage(RouteState route) : Component
{
    private readonly Minutes _minutes = new();
    private string _saved = "";
    private int _count;

    protected override Component? HeadAssets => Markup.Title["leave dialog"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("path")[$"path={route.Path}"],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("counted")[$"count={_count}"],
        Button.Id("count").OnClick(() => _count++)["count"],
        NavLink.Href("/").Id("to-form")["form"],
        NavLink.Href("/list").Id("to-list")["list"],
        NavLink.Href("/other").Id("to-other")["other"],
        string.Equals(route.Path, "/", StringComparison.Ordinal)
            ? Form.Model(_minutes).OnSubmit(Save).NoValidate(true).ConfirmLeave("Leave without saving?")[
                Input.Bind(() => _minutes.Title).Id("title"),
                Button.Type(ButtonType.Submit).Id("save")["save"]
            ]
            : null,
        Ui.ConfirmLeave.Stay("Nem").Leave("Igen")
    ];

    private void Save(Minutes minutes)
    {
        _saved = minutes.Title;
        if (string.Equals(minutes.Title, "go", StringComparison.Ordinal))
        {
            Go.To("/list");
        }
    }
}
