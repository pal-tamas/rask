using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A window over a query opens before its form is there. The form's first field has the focus once it arrives, and never when the reader has
///     pressed or typed anything by then.
/// </summary>
/// <remarks>The browser half is <c>rask-overlay.ts</c>.</remarks>
public sealed class FormArrivesInADialogTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData("at once")]
    [InlineData("later")]
    [InlineData("later with a link first")]
    public async Task The_first_field_has_the_focus_whenever_it_arrives(string form)
    {
        await using var session = await OpenAsync(form, "Arrives");
        var page = session.Page;

        await page.ClickAsync("#open");
        if (form is not "at once")
        {
            await Expect(page.Locator("#cross")).ToBeFocusedAsync();
            await page.EvaluateAsync("() => window.load()");
        }

        await Expect(page.Locator("#first")).ToBeFocusedAsync();
        await page.EvaluateAsync("() => window.load()"); // drawn again: the reader is in the field now, and it stays there
        await Expect(page.Locator("#draws")).Not.ToHaveTextAsync("0");
        await Expect(page.Locator("#first")).ToBeFocusedAsync();
    }

    [Theory]
    [InlineData("a key", "#cross")]
    [InlineData("a press", "#note")]
    public async Task What_the_reader_has_begun_is_not_taken_from_them(string did, string focused)
    {
        await using var session = await OpenAsync("later", "Begun");
        var page = session.Page;
        await page.ClickAsync("#open");
        await Expect(page.Locator("#cross")).ToBeFocusedAsync();

        if (did is "a key")
        {
            await page.Keyboard.PressAsync("Shift");
        }
        else
        {
            await page.ClickAsync("#note");
        }

        await page.EvaluateAsync("() => window.load()");
        await Expect(page.Locator("#first")).ToBeVisibleAsync();
        await page.WaitForTimeoutAsync(200);

        await Expect(page.Locator(focused)).ToBeFocusedAsync();
        Assert.Empty(session.PageErrors);
    }

    // The form arrives when the test says: `window.load()` presses what the page can't have pressed by hand under a modal dialog.
    private async Task<HookSession> OpenAsync(string form, string journey)
    {
        var session = await HookSession.OpenAsync<ArrivingApp>(
            playwright, path: "/arriving?kind=" + Uri.EscapeDataString(form), journey: $"{nameof(FormArrivesInADialogTests)}-{journey}-{form.Replace(' ', '-')}");
        await session.HooksLoadedAsync();
        await session.Page.EvaluateAsync("() => { window.load = () => document.querySelector('#load').dispatchEvent(new MouseEvent('click', { bubbles: true })); }");
        return session;
    }
}

public sealed partial class ArrivingApp : Component
{
    protected override Component? HeadAssets => Markup.Title["Arriving"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

[Route("/arriving")]
public sealed partial class ArrivingPage : Component
{
    [QueryParam] public string Kind { get; set; } = "";

    private string First { get; set; } = "";
    private string Note { get; set; } = "";
    private bool _isOpen;
    private int _loads;

    protected override Component? Render() =>
    [
        Button.Id("open").OnClick(() => _isOpen = true)["Open"],
        Button.Id("load").OnClick(() => _loads++)["Load"],
        P.Id("draws")[$"{_loads}"],
        Dialog.Id("window").Data(("rask-modal", "any"), ("rask-modal-focus", ""), ("rask-modal-open", _isOpen ? "true" : "false"))[
            Div.Style("overflow-y:auto;height:60px")[
                Kind is "at once" || _loads > 0
                    ? Div.Key("form")[
                        Kind.EndsWith("first", StringComparison.Ordinal) ? A.Href("#help")["Help"] : null,
                        Input.Bind(() => First).Id("first").AriaLabel("First"),
                        P.Style("height:200px")["Below"]]
                    : Div.Key("bars").Style("height:200px")["…"]
            ],
            Button.Id("cross")["Close"],
            Input.Bind(() => Note).Id("note").AriaLabel("Note")
        ]
    ];
}
