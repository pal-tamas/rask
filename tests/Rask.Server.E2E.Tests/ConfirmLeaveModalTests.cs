using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A guarded form inside a <c>Ui.Dialog</c> in a real browser: closing the modal is leaving the form, so every
///     way the reader closes it asks first in the kit's dialog, staying keeps the modal and what was typed,
///     and letting it go closes it once — the page hears the close — and asks nothing more. One journey: every way
///     of staying in the one modal; then every way of letting it go and an Escape unasked, each from a fresh load; and
///     a save.
/// </summary>
public sealed class ConfirmLeaveModalTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Leave = "#ui-confirm-leave";

    private const string Edit = "#edit";

    [Fact]
    public async Task Every_way_the_reader_closes_the_modal_asks_first_and_only_letting_it_go_closes_it()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        foreach (var way in new[] { "x", "escape", "outside", "cancel" })
        {
            await session.StepAsync($"closing the modal by {way} asks, and staying keeps it and what was typed", async () =>
            {
                await page.FillAsync("#title", "Minutes");

                await CloseAsync(page, way);
                await Expect(page.Locator(Leave)).ToBeVisibleAsync();
                await Expect(page.Locator(Leave + " [data-rask-leave=message]")).ToHaveTextAsync("Discard the minutes?");
                await page.ClickAsync(Leave + " button:not([data-rask-leave])");
                await Expect(page.Locator(Leave)).ToBeHiddenAsync();

                Assert.True(await page.Locator(Edit).EvaluateAsync<bool>("d => d.matches(':modal')"));
                await Expect(page.Locator("#title")).ToHaveValueAsync("Minutes");
                await Expect(page.Locator("#closed")).ToHaveTextAsync("closed=0");
                Assert.Empty(session.BrowserDialogs);
            });
        }

        // The first goes on from the modal the reader stayed in; every other from a fresh load with the modal open,
        // so the page has heard no close and the nav link leads somewhere new.
        var stayedIn = true;
        foreach (var way in new[] { "x", "escape", "outside", "cancel" })
        {
            await session.StepAsync($"letting the modal go after {way} closes it once and the page hears it", async () =>
            {
                if (!stayedIn)
                {
                    await FreshAsync(session.Session);
                }

                stayedIn = false;
                await page.FillAsync("#title", "Minutes");

                await CloseAsync(page, way);
                await page.ClickAsync(Leave + " [data-rask-leave=go]");

                await Expect(page.Locator(Edit)).ToBeHiddenAsync();
                await Expect(page.Locator("#closed")).ToHaveTextAsync("closed=1");
                await page.ClickAsync("#to-other");
                await Expect(page.Locator("#path")).ToHaveTextAsync("path=/other");
                Assert.Empty(session.BrowserDialogs);
            });
        }

        await session.StepAsync("a modal nobody typed into closes on Escape unasked", async () =>
        {
            await FreshAsync(session.Session);

            await page.FocusAsync("#title");
            await page.Keyboard.PressAsync("Escape");

            await Expect(page.Locator(Edit)).ToBeHiddenAsync();
            await Expect(page.Locator(Leave)).ToBeHiddenAsync();
            await Expect(page.Locator("#closed")).ToHaveTextAsync("closed=1");
            Assert.Empty(session.BrowserDialogs);
        });

        await session.StepAsync("a save that closes the modal from the page is never asked about", async () =>
        {
            await OpenTheModalAsync(page);

            await page.FillAsync("#title", "Minutes");
            await page.ClickAsync("#save");

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Minutes");
            await Expect(page.Locator(Edit)).ToBeHiddenAsync();
            await Expect(page.Locator(Leave)).ToBeHiddenAsync();
            Assert.Empty(session.BrowserDialogs);
        });
    }

    private static async Task CloseAsync(IPage page, string way)
    {
        switch (way)
        {
            case "x":
                await page.ClickAsync(Edit + " [data-slot=dialog-close][aria-label], " + Edit + " [data-slot=dialog-close]:not(#cancel)");
                break;
            case "escape":
                await page.FocusAsync("#title");
                await page.Keyboard.PressAsync("Escape");
                break;
            case "cancel":
                await page.ClickAsync("#cancel");
                break;
            default:
                // The backdrop: a corner of the viewport, well outside the centred panel.
                await page.Mouse.ClickAsync(5, 690);
                break;
        }
    }

    private async Task<ModalSession> OpenAsync()
    {
        var session = await HookSession.OpenAsync<LeaveModalPage>(playwright, services: KitQuestions.Drawn, journey: nameof(ConfirmLeaveModalTests));
        List<string> browserDialogs = [];
        session.Page.Dialog += (_, dialog) =>
        {
            browserDialogs.Add(dialog.Type + ":" + dialog.Message);
            _ = dialog.DismissAsync();
        };
        await session.HooksLoadedAsync();
        await OpenTheModalAsync(session.Page);
        return new ModalSession(session, browserDialogs);
    }

    // A fresh load with the modal open, from a page whose modal is closed, so the browser is never asked about it.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
        await OpenTheModalAsync(session.Page);
    }

    private static async Task OpenTheModalAsync(IPage page)
    {
        await page.ClickAsync("#open");
        await Expect(page.Locator(Edit)).ToBeVisibleAsync();
    }

    private sealed record ModalSession(HookSession Session, List<string> BrowserDialogs) : IAsyncDisposable
    {
        public IPage Page => Session.Page;

        public Task StepAsync(string step, Func<Task> body) => Session.StepAsync(step, body);

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }
}

/// <summary>A guarded form in a modal the page opens and closes, with the kit's dialog placed beside it as a layout would.</summary>
public sealed partial class LeaveModalPage(RouteState route) : Component
{
    private Minutes _minutes = new();
    private bool _open;
    private string _saved = "";
    private int _closed;

    protected override Component? HeadAssets => Markup.Title["leave modal"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("path")[$"path={route.Path}"],
        P.Id("saved")[$"saved={_saved}"],
        P.Id("closed")[$"closed={_closed}"],
        Button.Id("open").OnClick(Open)["open"],
        NavLink.Href("/other").Id("to-other")["other"],
        Ui.Dialog.Id("edit").Open(_open).OnClose(Closed)[
            _open
                ? Form.Model(_minutes).OnSubmit(Save).NoValidate(true).ConfirmLeave("Discard the minutes?")[
                    Input.Bind(() => _minutes.Title).Id("title"),
                    Button.Type(ButtonType.Submit).Id("save")["save"],
                    Ui.DialogClose[Button.Type(ButtonType.Button).Id("cancel")["cancel"]]
                ]
                : null
        ]
    ];

    private void Open()
    {
        _minutes = new Minutes();
        _open = true;
    }

    private void Closed()
    {
        if (_open)
        {
            _open = false;
            _closed++;
        }
    }

    private void Save(Minutes minutes)
    {
        _saved = minutes.Title;
        _open = false;
    }
}
