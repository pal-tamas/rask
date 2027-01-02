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
///     A <c>Ui.Form</c> that says nothing about leaving asks anyway, in a real browser: changed and navigated away from it
///     asks in <c>Ui.ConfirmLeave</c>, Stay keeps the page and what was typed, Leave goes on; a value typed back to what the
///     form opened with, a save, and a form that says <c>.ConfirmLeave(false)</c> never ask.
/// </summary>
public sealed class ConfirmLeaveDefaultTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm-leave";

    [Fact]
    public async Task A_changed_ui_form_asks_before_a_navigation_and_only_Leave_goes_on()
    {
        await using var session = await HookSession.OpenAsync<DefaultGuardPage>(playwright, journey: nameof(ConfirmLeaveDefaultTests));
        var page = session.Page;
        List<string> browserDialogs = [];
        page.Dialog += (_, dialog) =>
        {
            browserDialogs.Add(dialog.Type);
            _ = dialog.DismissAsync();
        };
        await session.HooksLoadedAsync();

        await session.StepAsync("a change then a link asks, and Stay keeps the page and what was typed", async () =>
        {
            await page.FillAsync("#title", "Minutes");
            await page.ClickAsync("#to-list");

            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await page.ClickAsync(Dialog + " .flex button:not([data-rask-leave])");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
            await Expect(page.Locator("#title")).ToHaveValueAsync("Minutes");
            Assert.Empty(browserDialogs);
        });

        await session.StepAsync("Leave goes on to the page the link led to", async () =>
        {
            await page.ClickAsync("#to-list");
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

            await page.ClickAsync(Dialog + " [data-rask-leave=go]");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            Assert.Empty(browserDialogs);
        });

        await session.StepAsync("a value typed back to what the form opened with asks nothing", async () =>
        {
            await page.ClickAsync("#to-form");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/");
            // The page holds what the first step left in the model, and that is what the form opened with.
            var opened = await page.InputValueAsync("#title");
            await page.FillAsync("#title", "Something else");
            await page.FillAsync("#title", opened);

            await page.ClickAsync("#to-list");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
        });

        await session.StepAsync("a save, then a link, asks nothing", async () =>
        {
            await page.ClickAsync("#to-form");
            await page.FillAsync("#title", "Saved");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=Saved");

            await page.ClickAsync("#to-list");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            Assert.Empty(browserDialogs);
        });

        await session.StepAsync("a save of what a list holds, then a link, asks nothing, whatever letters it is written with", async () =>
        {
            foreach (var room in DefaultGuardPage.Rooms)
            {
                await page.ClickAsync("#to-rooms");
                await Expect(page.Locator("#path")).ToHaveTextAsync("path=/rooms");
                await page.ClickAsync("#rooms [data-ui-select-button]");
                await page.Locator("#rooms [role=option]:visible").Filter(new() { HasText = room }).ClickAsync();
                await page.ClickAsync("#save");
                await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=" + room);

                await page.ClickAsync("#to-list");

                await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
                await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            }

            Assert.Empty(browserDialogs);
        });

        await session.StepAsync("a plain form told to ask with no words asks in the framework's own", async () =>
        {
            await page.ClickAsync("#to-plain");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/plain");
            await page.FillAsync("#title", "Plain");
            await page.ClickAsync("#to-list");

            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();
            await Expect(page.Locator(Dialog)).ToContainTextAsync("Leave without saving?");
            await page.ClickAsync(Dialog + " [data-rask-leave=go]");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
        });

        await session.StepAsync("a form that says ConfirmLeave(false) never asks", async () =>
        {
            await page.ClickAsync("#to-off");
            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/off");
            await page.FillAsync("#title", "Another");

            await page.ClickAsync("#to-list");

            await Expect(page.Locator("#path")).ToHaveTextAsync("path=/list");
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            Assert.Empty(browserDialogs);
        });
    }
}

/// <summary>A <c>Ui.Form</c> with nothing said about leaving, a second with <c>.ConfirmLeave(false)</c>, and the kit's dialog beside them.</summary>
public sealed partial class DefaultGuardPage(RouteState route) : Component
{
    // Letters an encoder may escape and the browser does not: accents, quotes, markup, an emoji, a backslash.
    internal static readonly string[] Rooms = ["Vízöblítő", "The \"small\" one", "R&D <1>", "Rakodó 🚚", "C:\\cellar"];

    private readonly Minutes _minutes = new();
    private string _saved = "";

    protected override Component? HeadAssets => Markup.Title["default guard"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("path")[$"path={route.Path}"],
        P.Id("saved")[$"saved={_saved}"],
        NavLink.Href("/").Id("to-form")["form"],
        NavLink.Href("/list").Id("to-list")["list"],
        NavLink.Href("/off").Id("to-off")["off"],
        NavLink.Href("/rooms").Id("to-rooms")["rooms"],
        NavLink.Href("/plain").Id("to-plain")["plain"],
        route.Path switch
        {
            "/" => Ui.Form.Model(_minutes).OnSubmit(Save)[
                m => Div[Input.Bind(() => m.Title).Id("title"), Button.Type(ButtonType.Submit).Id("save")["save"]]],
            "/off" => Ui.Form.Model(_minutes).OnSubmit(Save).ConfirmLeave(false)[
                m => Div[Input.Bind(() => m.Title).Id("title"), Button.Type(ButtonType.Submit).Id("save")["save"]]],
            "/plain" => Form.Model(_minutes).OnSubmit(Save).ConfirmLeave()[
                Input.Bind(() => _minutes.Title).Id("title"), Button.Type(ButtonType.Submit).Id("save")["save"]],
            "/rooms" => Ui.Form.Model(_minutes).OnSubmit(Save)[
                m => Div[
                    Div.Id("rooms")[Ui.Select.Bind(() => m.Title).Choices(Rooms.Select(r => new Ui.Choice<string>(r, r)).ToArray()).Key("room").Listbox],
                    Button.Type(ButtonType.Submit).Id("save")["save"]]],
            _ => null,
        },
        Ui.ConfirmLeave
    ];

    private Task Save(Minutes minutes)
    {
        _saved = minutes.Title;
        return Task.CompletedTask;
    }
}
