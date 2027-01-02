using Rask.Core;
using Rask.Core.Components;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A toast that dismisses itself, in a real browser, and the page state that goes with it.
/// </summary>
/// <remarks>
///     <para>
///     <c>UiToastTests</c> proves the markup: the dismiss control the runtime looks for and the attribute that
///     says how long to wait. What only a browser proves is the part that matters — that the timer fires, that
///     it dismisses by CLICKING that control so the page's own handler runs and the page removes the toast from
///     its state, and that the countdown pauses while somebody is reading it.
///     </para>
///     <para>
///     The last one is the reason this is not a script fixture. Pausing on a real pointer entering a real element
///     is the behaviour, and a stub DOM would be asserting that the code calls the functions it calls.
///     </para>
///     <para>
///     Two journeys: a desktop's (a toast leaving by itself, held by the pointer, several leaving together, one that
///     waits to be acknowledged — each from the page loaded afresh, as the count is the page's) and a phone's (a tap
///     holding the countdown).
///     </para>
/// </remarks>
public sealed class ToastDismissTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_toast_leaves_by_itself_through_the_pages_own_handler_unless_it_is_read_or_has_no_duration()
    {
        await using var host = await LiveServerHost.StartAsync<ToastPage>(blockWebSockets: false);
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(ToastDismissTests));
        var page = journey.Page;

        await journey.StepAsync("a toast with a duration dismisses itself through the page's own handler", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/");

            await page.Locator("#show").ClickAsync();
            await Expect(page.Locator("[role=\"status\"]")).ToBeVisibleAsync(new() { Timeout = 5_000 });

            // It goes on its own, and the page KNOWS it went — the counter is the page's own state, written by the
            // handler the runtime clicked. A toast that merely hid itself would leave this at 0.
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=1", new() { Timeout = 10_000 });
            await Expect(page.Locator("[role=\"status\"]")).ToHaveCountAsync(0);
        });

        await journey.StepAsync("the countdown pauses while somebody is reading it", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/");

            await page.Locator("#show").ClickAsync();
            var toast = page.Locator("[role=\"status\"]");
            await Expect(toast).ToBeVisibleAsync(new() { Timeout = 5_000 });

            // Hold the pointer over it for well past the duration. A notice that disappears while somebody is
            // reading it, or mid-way through reaching for its action, is worse than one that stays.
            await toast.HoverAsync();
            await page.WaitForTimeoutAsync(2_500);
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=0");

            // Move away and the rest of the countdown runs.
            await page.Mouse.MoveAsync(0, 0);
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=1", new() { Timeout = 10_000 });
        });

        await journey.StepAsync("toasts whose countdowns end in the same frame all leave", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/");

            // One render, one duration: every countdown ends together, and every press is the runtime's (#1202).
            await page.Locator("#show-several").ClickAsync();
            await Expect(page.Locator("[role=\"status\"]")).ToHaveCountAsync(5, new() { Timeout = 5_000 });

            // None is left behind: a later press must not carry a handler id an earlier one's render retired.
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=5", new() { Timeout = 10_000 });
            await Expect(page.Locator("[role=\"status\"]")).ToHaveCountAsync(0);
        });

        await journey.StepAsync("a toast with no duration stays until it is acknowledged", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/");

            await page.Locator("#show-sticky").ClickAsync();
            await Expect(page.Locator("[role=\"status\"]")).ToBeVisibleAsync(new() { Timeout = 5_000 });

            await page.WaitForTimeoutAsync(2_500);
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=0");

            // The button is still the way out.
            await page.Locator("[data-rask-dismiss]").ClickAsync();
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=1", new() { Timeout = 5_000 });
        });
    }

    [Fact]
    public async Task On_a_phone_a_tap_on_a_toast_holds_its_countdown_until_a_tap_elsewhere()
    {
        await using var host = await LiveServerHost.StartAsync<ToastPage>(blockWebSockets: false);
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(ToastDismissTests) + "-phone",
            new() { ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true });
        var page = journey.Page;

        await journey.StepAsync("a tap on a toast holds its countdown until a tap elsewhere", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/");
            await page.Locator("#show-long").TapAsync();
            var toast = page.Locator("[role=\"status\"] span");
            await Expect(toast).ToBeVisibleAsync(new() { Timeout = 5_000 });

            // Flux UI's toast on a phone: a tap leaves the browser's mouse where the finger was — over the toast, :hover and
            // all — until the next tap moves it. The mouse is put there and taken away as those taps do: whether a desktop
            // browser's touch emulation moves its mouse for a tap is its platform's choice (macOS's does, Linux's not).
            // A 3 s toast, waited past: held, it is still there.
            var box = (await toast.BoundingBoxAsync())!;
            await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
            await page.WaitForTimeoutAsync(4_000);
            var held = await page.Locator("#dismissed").TextContentAsync();
            await page.Mouse.MoveAsync(300, 700);

            Assert.Equal("dismissed=0", held);
            await Expect(page.Locator("#dismissed")).ToHaveTextAsync("dismissed=1", new() { Timeout = 10_000 });
        });
    }
}

/// <summary>A page that shows a notice and counts the ones it has taken back off its own list.</summary>
/// <remarks>
///     Plain elements rather than <c>Ui.Toaster</c>, deliberately: the hook is a CORE one — any element carrying
///     <c>data-rask-dismiss-after</c> is dismissed by clicking its own <c>[data-rask-dismiss]</c> control, and the kit's toast
///     writes that same attribute (<c>ToastDrawing</c>) — and testing it through the kit would prove the kit rather than
///     the runtime. What the kit's toasts do beyond it (lying behind each other, swipes, Escape) is <c>ToasterTests</c>.
/// </remarks>
public sealed partial class ToastPage : Component
{
    private readonly List<string> _up = [];
    private bool _sticky;
    private int _dismissed;
    private int _after = 1000;

    protected override Component? HeadAssets => Markup.Title["toast"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("dismissed")[$"dismissed={_dismissed}"],
        Button.Id("show").OnClick(() => Show(false, "saved"))["show"],
        Button.Id("show-sticky").OnClick(() => Show(true, "saved"))["show sticky"],
        Button.Id("show-long").OnClick(() => Show(false, "saved", after: 3000))["show long"],
        Button.Id("show-several").OnClick(() => Show(false, ["saved", "sent", "copied", "moved", "archived"]))["show several"],
        Div.Id("toasts")[_up.Select(Notice).ToArray()]
    ];

    private void Show(bool sticky, string notice, int after = 1000) => Show(sticky, [notice], after);

    private void Show(bool sticky, string[] notices, int after = 1000)
    {
        _up.Clear();
        _up.AddRange(notices);
        _sticky = sticky;
        _after = after;
    }

    private Component Notice(string text)
    {
        var notice = Div.Key(text).Role("status").Class("notice");
        if (!_sticky)
        {
            notice = notice.Data("rask-dismiss-after", _after.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return notice[
            Span[text],
            Button
                .Attributes(("data-rask-dismiss", null))
                .OnClick(() => { _up.Remove(text); _dismissed++; })["Dismiss"]
        ];
    }
}
