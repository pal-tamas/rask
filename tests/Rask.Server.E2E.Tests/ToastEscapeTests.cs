using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     Escape with a toast showing, as on Flux (measured on fluxui.dev 2026-10-29): it takes the toast down, and a
///     modal under the toast closes on the same press — with focus on the page, on a button in the modal or in a
///     field of it.
/// </summary>
/// <remarks>
///     One journey over one page: a toast on its own, then the modal opened twice, Escape pressed from its button
///     and from its field.
/// </remarks>
public sealed class ToastEscapeTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Toast = "[data-ui-toast-dialog]";

    // Where focus is when Escape is pressed, and how many closes the page has counted after it.
    private static readonly (string Focused, int Closed)[] InTheModal = [("#save", 1), ("#title", 2)];

    [Fact]
    public async Task Escape_takes_a_toast_down_and_the_modal_under_it_with_the_same_press()
    {
        await using var session = await HookSession.OpenAsync<ToastOverModalPage>(playwright, journey: nameof(ToastEscapeTests));
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("Escape takes a toast on its own down", async () =>
        {
            await page.ClickAsync("#raise");
            await Expect(page.Locator(Toast)).ToBeVisibleAsync();

            await page.Keyboard.PressAsync("Escape");

            await Expect(page.Locator(Toast)).ToHaveCountAsync(0);
        });

        foreach (var (focused, closed) in InTheModal)
        {
            await session.StepAsync($"one Escape from {focused} closes the toast and the modal under it", async () =>
            {
                await page.ClickAsync("#open");
                await Expect(page.Locator("#edit")).ToBeVisibleAsync();
                await page.ClickAsync("#save");
                await Expect(page.Locator(Toast)).ToBeVisibleAsync();
                await page.FocusAsync(focused);

                await page.Keyboard.PressAsync("Escape");

                await Expect(page.Locator(Toast)).ToHaveCountAsync(0);
                await Expect(page.Locator("#edit")).ToBeHiddenAsync();
                await Expect(page.Locator("#closed")).ToHaveTextAsync($"closed={closed}");
            });
        }
    }
}

/// <summary>A modal whose save raises a toast that stays until dismissed, with the layout's toast host.</summary>
public sealed partial class ToastOverModalPage : Component
{
    private bool _open;
    private int _closed;
    private readonly ConfirmOrder _draft = new();

    protected override Component? HeadAssets => Markup.Title["toast over a modal"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("closed")[$"closed={_closed}"],
        Button.Id("open").OnClick(() => _open = true)["open"],
        Button.Id("raise").OnClick(Raise)["raise"],
        Ui.Dialog.Name("edit").Open(_open).OnClose(Closed)[
            Input.Bind(() => _draft.Item).Id("title"),
            Button.Id("save").OnClick(Raise)["save"]
        ],
        Ui.Toast
    ];

    private static void Raise() => Rask.Core.Toast.Info("Saved.").UntilDismissed();

    private void Closed()
    {
        _open = false;
        _closed++;
    }
}
