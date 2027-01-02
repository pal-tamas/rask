using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Every overlay whose open state the SERVER owns — a state-driven <c>Ui.Dialog</c>, a controlled
///     <c>Ui.DropdownMenu</c>, the toasts — ends up showing what the server last said, even when the browser did not carry
///     out the one change the runtime was handed (<see cref="BrowserRefuses" />), on a slow processor and a slow line.
/// </summary>
/// <remarks>
///     Found as a modal the server had closed staying open in production: the runtime acted on
///     the attribute's change alone, so a change lost once was lost for good. The runtime now sweeps the page back to
///     the server's word once the page has its answers (rask-owned.ts, <c>converges</c>).
///     <para>
///         One journey over one host: at a desk's width, then reloaded at a phone's, a step per kind of change lost
///         once, then the script-opened modal left alone and pressed.
///     </para>
/// </remarks>
public sealed class ServerOpenStateConvergesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Modal = "dialog[data-rask-modal-open]";

    private const string Menu = "#menu [data-rask-popover-open]";

    private const string Toast = "[data-slot=toast]";

    [Fact]
    public async Task What_the_server_says_last_is_what_the_browser_shows_on_a_desk_and_on_a_phone()
    {
        await using var session = await HookSession.OpenAsync<ServerOpenStatePage>(
            playwright, new() { ViewportSize = new() { Width = 1280, Height = 800 } }, journey: nameof(ServerOpenStateConvergesTests));
        var page = session.Page;

        foreach (var width in new[] { 1280, 390 })
        {
            await session.StepAsync($"loaded at {width} px on a slow processor and a slow line", async () =>
            {
                await page.SetViewportSizeAsync(width, 800);
                await page.GotoAsync(session.BaseUrl + "/");
                await session.HooksLoadedAsync();
                await SlowAsync(page);
                await BrowserRefuses.InstallAsync(page);
            });

            foreach (var change in new[] { "modal-close", "modal-open", "menu-hide", "menu-show", "toast-show" })
            {
                await session.StepAsync($"at {width} px, {change}: the browser ends up showing what the server said last, though it once did not carry it out", async () =>
                {
                    await NoneRefusedAsync(page);

                    for (var run = 0; run < 5; run++)
                    {
                        await ChangeAsync(page, change);
                    }

                    Assert.Empty(session.PageErrors);
                });
            }

            // The server closed its modal, a script opened it again with showModal(), and
            // it stayed open through a press on its submit and the render that answered it. The runtime held the open as the
            // reader's own, since nothing told the page of it. An open against the server's word is nobody's to keep.
            foreach (var after in new[] { "left alone", "then pressed" })
            {
                await session.StepAsync($"at {width} px, a modal the server closed and a script opened again closes again, {after}", async () =>
                {
                    await NoneRefusedAsync(page);
                    var modal = page.Locator(Modal);
                    var closes = int.Parse((await page.Locator("#modal-closes").TextContentAsync())!, CultureInfo.InvariantCulture);

                    for (var run = 0; run < 5; run++)
                    {
                        await page.ClickAsync("#open-modal");
                        await Expect(modal).ToBeVisibleAsync();
                        await page.ClickAsync("#close-modal");
                        await Expect(modal).ToBeHiddenAsync();
                        await Expect(page.Locator("#modal-closes")).ToHaveTextAsync($"{++closes}");

                        // Forced open; "then pressed" also presses its button in the same task, before any frame could close it,
                        // so the handler runs and the page answers with the modal still closed.
                        await modal.EvaluateAsync(after == "then pressed"
                            ? "d => { d.showModal(); d.querySelector('#close-modal').click(); }"
                            : "d => d.showModal()");
                        if (after == "then pressed")
                        {
                            await Expect(page.Locator("#modal-closes")).ToHaveTextAsync($"{++closes}");
                        }

                        await Expect(modal).ToBeHiddenAsync();
                        await Expect(modal).ToHaveAttributeAsync("data-rask-modal-open", "false");
                        await page.WaitForTimeoutAsync(500);
                        await Expect(modal).ToBeHiddenAsync();
                    }

                    Assert.Empty(session.PageErrors);
                });
            }
        }
    }

    // It is asked for until it is on the screen, and its second runs from then: it was up before anybody had seen it.
    [Fact]
    public async Task A_toast_the_browser_refuses_for_longer_than_its_time_is_seen_all_the_same()
    {
        await using var session = await HookSession.OpenAsync<ServerOpenStatePage>(playwright, journey: nameof(ServerOpenStateConvergesTests) + "-refused");
        var page = session.Page;
        await session.HooksLoadedAsync();
        await BrowserRefuses.InstallAsync(page);

        await session.StepAsync("refused for three times its time it waits, then it shows and goes by itself", async () =>
        {
            await BrowserRefuses.NextAsync(page, "showPopover", times: int.MaxValue);
            await page.ClickAsync("#toast-short");
            await Expect(page.Locator(Toast)).ToHaveCountAsync(1);
            await page.WaitForTimeoutAsync(3 * ServerOpenStatePage.ShortMilliseconds);
            var unseen = (await page.Locator(Toast).CountAsync(), await page.Locator(Toast).IsVisibleAsync());
            await BrowserRefuses.NextAsync(page, "showPopover", times: 0);

            await Expect(page.Locator(Toast)).ToBeVisibleAsync();
            await Expect(page.Locator(Toast)).ToHaveCountAsync(0);
            Assert.Equal((1, false), unseen);
            Assert.Empty(session.PageErrors);
        });
    }

    // A middle click on a row, a link out of a mail: nobody is on the page yet. The browser says so by document.hidden, which a test's own pages never are:
    // it is said for them here.
    [Fact]
    public async Task A_toast_of_a_page_opened_in_the_background_waits_until_somebody_comes()
    {
        await using var session = await HookSession.OpenAsync<ToastFromTheStartPage>(
            playwright, journey: nameof(ServerOpenStateConvergesTests) + "-background", beforeLoad: page => page.AddInitScriptAsync(
                """
                window.__hidden = true;
                Object.defineProperty(document, "hidden", {get: () => window.__hidden});
                Object.defineProperty(document, "visibilityState", {get: () => window.__hidden ? "hidden" : "visible"});
                """));
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("after three times its time it is still there, and it goes once it was seen for its time", async () =>
        {
            await Expect(page.Locator(Toast)).ToHaveCountAsync(1);
            await page.WaitForTimeoutAsync(3 * ServerOpenStatePage.ShortMilliseconds);
            var waiting = await page.Locator(Toast).CountAsync();
            await page.EvaluateAsync("() => { window.__hidden = false; document.dispatchEvent(new Event('visibilitychange')); }");

            await Expect(page.Locator(Toast)).ToBeVisibleAsync();
            await Expect(page.Locator(Toast)).ToHaveCountAsync(0);
            Assert.Equal(1, waiting);
            Assert.Empty(session.PageErrors);
        });
    }

    // What one step asked the browser to refuse and it never got to is not the next step's: each sets its own.
    private static async Task NoneRefusedAsync(IPage page)
    {
        foreach (var call in new[] { "showModal", "close", "showPopover", "hidePopover" })
        {
            await BrowserRefuses.NextAsync(page, call, times: 0);
        }
    }

    private static async Task ChangeAsync(IPage page, string change)
    {
        switch (change)
        {
            case "modal-close":
                await page.ClickAsync("#open-modal");
                await Expect(page.Locator(Modal)).ToBeVisibleAsync();
                await BrowserRefuses.NextAsync(page, "close");
                await page.ClickAsync("#close-modal");
                await Expect(page.Locator(Modal)).ToHaveAttributeAsync("data-rask-modal-open", "false");
                await Expect(page.Locator(Modal)).ToBeHiddenAsync();
                await Expect(page.Locator("#modal-closes")).Not.ToHaveTextAsync("0");
                break;
            case "modal-open":
                await BrowserRefuses.NextAsync(page, "showModal");
                await page.ClickAsync("#open-modal");
                await Expect(page.Locator(Modal)).ToBeVisibleAsync();
                Assert.True(await page.Locator(Modal).EvaluateAsync<bool>("d => d.matches(':modal')"), "the dialog opened, but not as a modal");
                await page.ClickAsync("#close-modal");
                await Expect(page.Locator(Modal)).ToBeHiddenAsync();
                break;
            case "menu-hide":
                // Opened, then closed by the server once it was seen: nothing outside it is pressed.
                await BrowserRefuses.NextAsync(page, "hidePopover");
                ServerOpenStatePage.MenuSeen = new(TaskCreationOptions.RunContinuationsAsynchronously);
                await page.ClickAsync("#menu-briefly");
                await Expect(page.Locator(Menu)).ToBeVisibleAsync();
                ServerOpenStatePage.MenuSeen.SetResult();
                await Expect(page.Locator(Menu)).ToHaveAttributeAsync("data-rask-popover-open", "false");
                await Expect(page.Locator(Menu)).ToBeHiddenAsync();
                break;
            case "menu-show":
                await BrowserRefuses.NextAsync(page, "showPopover");
                await page.ClickAsync("#open-menu");
                await Expect(page.Locator(Menu)).ToBeVisibleAsync();
                await page.Keyboard.PressAsync("Escape");
                await Expect(page.Locator(Menu)).ToBeHiddenAsync();
                await Expect(page.Locator(Menu)).ToHaveAttributeAsync("data-rask-popover-open", "false");
                break;
            default:
                await BrowserRefuses.NextAsync(page, "showPopover");
                await page.ClickAsync("#toast");
                await Expect(page.Locator(Toast).Last).ToBeVisibleAsync();
                break;
        }
    }

    // A quarter of a processor and a line with a round trip of a quarter second.
    private static async Task SlowAsync(IPage page)
    {
        var cdp = await page.Context.NewCDPSessionAsync(page);
        await cdp.SendAsync("Emulation.setCPUThrottlingRate", new Dictionary<string, object> { ["rate"] = 4 });
        await cdp.SendAsync("Network.enable");
        await cdp.SendAsync("Network.emulateNetworkConditions", new Dictionary<string, object>
        {
            ["offline"] = false,
            ["latency"] = 120,
            ["downloadThroughput"] = -1,
            ["uploadThroughput"] = -1,
        });
    }
}

/// <summary>A page that says a toast as it opens.</summary>
public sealed partial class ToastFromTheStartPage : Component
{
    protected override Component? HeadAssets => Markup.Title["toast from the start"];

    protected override string? HtmlLang => "en";

    protected override Task OnMount()
    {
        Toast.Error("Not saved.").For(TimeSpan.FromMilliseconds(ServerOpenStatePage.ShortMilliseconds));
        return Task.CompletedTask;
    }

    protected override Component? Render() => Div[Main[P["A page opened in the background."]], Ui.Toaster];
}

/// <summary>A modal, a controlled popover and the toasts, each opened and closed by the server.</summary>
public sealed partial class ServerOpenStatePage : Component
{
    /// <summary>What the server waits for before it closes the menu: the test says when, no clock.</summary>
    internal static TaskCompletionSource MenuSeen { get; set; } = new();

    internal const int ShortMilliseconds = 1_000;

    private bool _modal;
    private bool _menu;
    private int _closes;

    protected override Component? HeadAssets => Markup.Title["server open state"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Main.Class("space-y-4 p-4")[
            P.Id("modal-closes")[$"{_closes}"],
            Ui.Button.Id("open-modal").OnClick(() => { _modal = true; })["Open the modal"],
            Ui.Dialog.Key("server-modal").Open(_modal).OnClose(() => { _modal = false; })[
                Ui.DialogTitle["Server modal"],
                Ui.Button.Id("close-modal").OnClick(CloseModalLaterAsync)["Close"]
            ],
            Ui.Button.Id("open-menu").OnClick(() => { _menu = true; })["Open the menu"],
            Ui.Button.Id("menu-briefly").OnClick(MenuBriefly)["Show the menu briefly"],
            Div.Id("menu")[
                Ui.Popover.Open(_menu).OnOpenChange(open => { _menu = open; })[
                    Ui.PopoverTrigger[Ui.Button["Options"]],
                    Ui.PopoverContent[Button["Edit"], Button["Copy"]]
                ]
            ],
            Ui.Button.Id("toast").OnClick(() => Toast.Success("Saved."))["Toast"],
            Ui.Button.Id("toast-short").OnClick(() => Toast.Error("Not saved.").For(TimeSpan.FromMilliseconds(ShortMilliseconds)))["Short toast"]
        ],
        Ui.Toaster
    ];

    // A job that takes a moment, then closes the modal: what the reported dialog's submit did.
    private async Task CloseModalLaterAsync()
    {
        await Task.Delay(300);
        _modal = false;
        _closes++;
    }

    // Open now; closed by the server later, in a render no event of the page asked for.
    private void MenuBriefly()
    {
        _menu = true;
        _ = CloseMenuLaterAsync();
    }

    private async Task CloseMenuLaterAsync()
    {
        await MenuSeen.Task;
        _menu = false;
        StateHasChanged();
    }
}
