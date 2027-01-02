using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wire;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A list's bin whose delete the store refuses, in a real browser on a live server page that wrote nothing
///     for it: the reader is told why in a toast, the row is still there, and the page goes on working.
///     One journey: the refused delete, then another row's delete that goes through.
/// </summary>
/// <remarks>
///     That the toast is a danger one is the kit's own test's (<c>Rask.OldTests.Live.HandlerThatRefusesTests</c>).
/// </remarks>
public sealed class RefusedDeleteTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_delete_the_store_refuses_says_why_in_a_toast_keeps_the_row_and_leaves_the_page_usable()
    {
        SocketFrames? frames = null;
        await using var session = await HookSession.OpenAsync<TrailerListPage>(
            playwright,
            options: new() { ViewportSize = new() { Width = 1000, Height = 700 } },
            beforeLoad: page =>
            {
                frames = SocketFrames.Of(page);
                return Task.CompletedTask;
            },
            environment: "Production",
            journey: nameof(RefusedDeleteTests));
        var page = session.Page;

        await session.StepAsync("a delete the store refuses says why in a toast and keeps the row", async () =>
        {
            await Expect(page.Locator("li")).ToHaveCountAsync(2);
            await page.ClickAsync("#bin-ABC-123");
            await Expect(page.Locator("dialog")).ToBeVisibleAsync();

            await page.ClickAsync("#confirm");

            await Expect(page.Locator("[data-slot=toast]").Filter(new() { HasText = TrailerListPage.Sentence })).ToBeVisibleAsync();
            await Expect(page.Locator("#row-ABC-123")).ToBeVisibleAsync();
            await Expect(page.Locator(".rask-error-boundary")).ToHaveCountAsync(0);
        });
        await session.StepAsync("the page goes on working: the dialog shuts and another row's delete goes through", async () =>
        {
            await page.ClickAsync("#cancel");
            await Expect(page.Locator("dialog")).ToBeHiddenAsync();
            await page.ClickAsync("#bin-XYZ-789");
            await page.ClickAsync("#confirm");

            await Expect(page.Locator("li")).ToHaveCountAsync(1);
            await Expect(page.Locator("#row-ABC-123")).ToBeVisibleAsync();
            Assert.True(frames!.FullPages.Count == 0, "The refusal was answered with the whole document:" + Environment.NewLine + frames.Trace());
        });
    }
}

/// <summary>A toast too tall for the viewport stays in its corner and scrolls, and a page button stays clickable.</summary>
public sealed class TallToastClicksTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_tall_toast_scrolls_inside_itself_and_a_page_button_under_its_region_is_clicked_at_once()
    {
        await using var app = await SampleApp.StartAsync();
        await using var session = await Journey.StartAsync(playwright.Browser, "server", nameof(TallToastClicksTests), new() { ViewportSize = new() { Width = 1000, Height = 700 } });
        var page = session.Page;

        await session.StepAsync("a sentence taller than the viewport shows in a capped toast", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/tall-toast");
            await page.ClickAsync("#raise");
            var toast = page.Locator("[data-slot=toast]");
            await Expect(toast).ToBeVisibleAsync();

            var words = toast.Locator("[data-slot=toast-description]").Locator("..");
            await Expect(toast).ToBeInViewportAsync(new() { Ratio = 0.99f });
            await words.HoverAsync();
            await page.Mouse.WheelAsync(0, 200);

            var box = await toast.BoundingBoxAsync();
            Assert.True(box is { Height: < 400f }, $"The toast is {box?.Height}px tall in a 700px viewport.");
            await page.WaitForFunctionAsync("() => document.querySelector('[data-slot=toast-description]').parentElement.scrollTop > 0");
            Assert.Equal("none", await page.Locator("[data-slot=toast-viewport]").EvaluateAsync<string>("e => getComputedStyle(e).pointerEvents"));
        });
        await session.StepAsync("a page button in the toasts' column is pressed at once, and a drag over words that scroll is no swipe", async () =>
        {
            await page.ClickAsync("#corner", new() { Timeout = 3000 });
            await Expect(page.Locator("#clicks")).ToHaveTextAsync("1");

            await page.Locator("[data-slot=toast-description]").Locator("..").HoverAsync();
            await page.Mouse.DownAsync();
            await page.Mouse.MoveAsync(990, 690, new() { Steps = 5 });
            await page.Mouse.UpAsync();
            await Expect(page.Locator("[data-slot=toast]")).ToBeInViewportAsync(new() { Ratio = 0.99f });
        });
        await session.StepAsync("its cross is in reach", async () =>
        {
            await page.Locator("[data-slot=toast-close]").ClickAsync();
            await Expect(page.Locator("[data-slot=toast]")).ToHaveCountAsync(0);
        });
    }
}

/// <summary>
///     A list as an app writes it — a bin on each row, a confirm dialog, the kit's toasts in the layout and no
///     error handling of its own — where one row's delete is refused by the store.
/// </summary>
public sealed partial class TrailerListPage : Component
{
    public const string Sentence = "A pótkocsi nem törölhető, mert menetlevél hivatkozik rá.";

    private readonly List<string> _plates = ["ABC-123", "XYZ-789"];
    private string? _asking;

    // The page has no stylesheet of the kit: its toasts stand in a corner, as they do with one.
    protected override Component? HeadAssets => [Markup.Title["a delete the store refuses"], Markup.Style["[data-slot=toast-viewport]{inset:auto 0 0 auto}"]];

    protected override Component? Render() => Div[Main[
        Ul[_plates.Select(plate => (Component)Li.Key(plate).Id($"row-{plate}")[
            Span[plate],
            Button.Id($"bin-{plate}").OnClick(() => _asking = plate)["Törlés"]
        ])],
        Ui.Dialog.Open(_asking is not null).OnClose(() => _asking = null)[
            Ui.DialogTitle["Biztosan törli?"],
            Ui.Button.Id("cancel").OnClick(() => _asking = null)["Mégse"],
            Ui.Button.Destructive.Id("confirm").OnClick(Delete)["Törlés"]
        ]
    ], Ui.Toaster
    ];

    // As an app writes it: the store first, the dialog closed once it took the delete.
    private async Task Delete()
    {
        await Task.Delay(1);
        if (_asking == "ABC-123")
        {
            throw new TestRefusal(new FieldFailure(Sentence, [], Source: "FK_Waybill_Trailer"));
        }

        _plates.Remove(_asking!);
        _asking = null;
    }
}
