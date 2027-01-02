using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     The kit's date picker at a phone's width, in a real browser over the live socket: under 640 px the popup is
///     Flux UI's sheet in the middle of the screen, a pick marks a day and writes nothing, and the button at its
///     foot writes it. On a wide window the same picker writes on the pick, as it always did.
/// </summary>
/// <remarks>
///     One journey over one host: at a phone's width the pointer over the sheet, the three ways to close it, a day
///     and a range written by the sheet's button; then, on fresh loads in a wide window, the popup hanging from its
///     trigger, and the window narrowed under an open popup.
/// </remarks>
public sealed class UiDatePickerPhoneTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly BrowserNewContextOptions Phone = new() { ViewportSize = new() { Width = 390, Height = 844 } };

    private static ILocator Picker(IPage page, int nth) => page.Locator("[data-ui-date-picker]").Nth(nth);

    private static ILocator Day(ILocator picker, int day) =>
        picker.Locator("dialog td:not([data-outside]) button").Filter(new() { HasTextRegex = new Regex("^\\s*" + day + "\\s*$") });

    private static string ThisMonth(int day)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        return new DateOnly(today.Year, today.Month, day).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private static async Task<ILocator> OpenSheetAsync(IPage page, int nth)
    {
        var picker = Picker(page, nth);
        await picker.Locator("button[role=combobox]").ClickAsync();
        await Expect(picker.Locator("dialog")).ToBeVisibleAsync();
        return picker;
    }

    // A popup open across the breakpoint keeps the place the runtime gave it beside the trigger until the frame
    // after the resize, when rask-place.ts hands it to the sheet's stylesheet: read before that, it is still there.
    private static async Task HandedToTheSheetAsync(IPage page, ILocator picker) =>
        await page.WaitForFunctionAsync(
            "d => { const r = d.getBoundingClientRect(); return Math.abs(r.left - (innerWidth - r.width) / 2) < 1; }",
            await picker.Locator("dialog").ElementHandleAsync(),
            new() { Timeout = 5_000 });

    [Fact]
    public async Task A_date_picker_is_a_sheet_that_writes_from_its_button_on_a_phone_and_a_popup_that_writes_on_the_pick_on_a_wide_window()
    {
        var sent = 0;
        SocketHello? hello = null;
        await using var session = await HookSession.OpenAsync<DatePickerPhonePage>(playwright, Phone, beforeLoad: page =>
        {
            page.WebSocket += (_, socket) => socket.FrameSent += (_, _) => Interlocked.Increment(ref sent);
            hello = SocketHello.Watch(page);
            return Task.CompletedTask;
        }, journey: nameof(UiDatePickerPhoneTests));
        var page = session.Page;

        await session.StepAsync("moving the pointer over the days of the sheet sends the server nothing", async () =>
        {
            await session.HooksLoadedAsync();
            // The page's hello is in the count before the count is read (SocketHello).
            await hello!.SentAsync();
            var picker = await OpenSheetAsync(page, 0);
            await page.WaitForTimeoutAsync(300);
            var before = Volatile.Read(ref sent);

            foreach (var day in new[] { 8, 9, 16, 23 })
            {
                await Day(picker, day).HoverAsync();
            }

            await page.WaitForTimeoutAsync(300);

            Assert.Equal(before, Volatile.Read(ref sent));
            await picker.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
            await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
        });

        await session.StepAsync("cancel, Escape and a press on the dimmed page each close the sheet and write nothing", async () =>
        {
            var picker = await OpenSheetAsync(page, 0);
            await Day(picker, 15).ClickAsync();
            await picker.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Cancel", Exact = true }).ClickAsync();
            await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
            await OpenSheetAsync(page, 0);
            await Day(picker, 16).ClickAsync();
            await page.Keyboard.PressAsync("Escape");
            await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
            await OpenSheetAsync(page, 0);
            await Day(picker, 17).ClickAsync();
            await page.Mouse.ClickAsync(8, 30);

            await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
            await Expect(page.Locator("#day-state")).ToHaveTextAsync("none");
        });

        await session.StepAsync("on a phone the popup is a sheet in the middle and a pick writes nothing until Select date", async () =>
        {
            var picker = await OpenSheetAsync(page, 0);
            var box = await picker.Locator("dialog").BoundingBoxAsync();
            await Day(picker, 15).ClickAsync();
            await Expect(picker.Locator("td[data-selected]")).ToHaveTextAsync("15");
            var whileMarked = await page.Locator("#day-state").TextContentAsync();
            var stillOpen = await picker.Locator("dialog").IsVisibleAsync();
            await picker.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Select date", Exact = true }).Last.ClickAsync();

            await Expect(page.Locator("#day-state")).ToHaveTextAsync(ThisMonth(15));
            await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
            Assert.Equal("none", whileMarked);
            Assert.True(stillOpen);
            // In the middle both ways. (How wide it is belongs to the page's reset, which this page has none of.)
            Assert.Equal(Math.Round((390 - box!.Width) / 2), Math.Round(box.X));
            Assert.Equal(Math.Round((844 - box.Height) / 2), Math.Round(box.Y));
        });

        await session.StepAsync("a range on a phone draws one month and Select range writes both days", async () =>
        {
            var picker = await OpenSheetAsync(page, 1);
            await Expect(picker.Locator("[data-month]")).ToHaveCountAsync(1);
            await Day(picker, 10).ClickAsync();
            await Day(picker, 12).ClickAsync();
            await Expect(picker.Locator("td[data-end]")).ToHaveTextAsync("12");
            var whileMarked = await page.Locator("#stay-state").TextContentAsync();
            await picker.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Select range", Exact = true }).Last.ClickAsync();

            await Expect(page.Locator("#stay-state")).ToHaveTextAsync(ThisMonth(10) + ".." + ThisMonth(12));
            Assert.Equal("none", whileMarked);
        });

        await session.StepAsync("on a fresh load in a wide window the same picker hangs from its trigger and writes on the pick", async () =>
        {
            await page.SetViewportSizeAsync(1000, 700);
            await page.GotoAsync(session.BaseUrl + "/");
            await session.HooksLoadedAsync();
            var picker = Picker(page, 0);

            await picker.Locator("button[role=combobox]").ClickAsync();
            await Expect(picker.Locator("dialog")).ToBeVisibleAsync();
            var trigger = await picker.Locator("button[role=combobox]").BoundingBoxAsync();
            var box = await picker.Locator("dialog").BoundingBoxAsync();
            var footer = await picker.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Cancel", Exact = true }).IsVisibleAsync();
            await Day(picker, 15).ClickAsync();

            await Expect(page.Locator("#day-state")).ToHaveTextAsync(ThisMonth(15));
            await Expect(picker.Locator("dialog")).ToBeHiddenAsync();
            Assert.Equal(Math.Round(trigger!.Y + trigger.Height + 5), Math.Round(box!.Y));
            Assert.Equal(Math.Round(trigger.X), Math.Round(box.X));
            Assert.False(footer);
        });

        await session.StepAsync("on a fresh load a window narrowed with the popup open turns it into the sheet and the next pick waits", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/");
            await session.HooksLoadedAsync();
            var picker = Picker(page, 0);

            await picker.Locator("button[role=combobox]").ClickAsync();
            await Expect(picker.Locator("dialog")).ToBeVisibleAsync();
            await page.SetViewportSizeAsync(390, 844);
            await HandedToTheSheetAsync(page, picker);
            var box = await picker.Locator("dialog").BoundingBoxAsync();
            await Day(picker, 15).ClickAsync();
            await Expect(picker.Locator("td[data-selected]")).ToHaveTextAsync("15");

            await Expect(picker.Locator("dialog")).ToBeVisibleAsync();
            await Expect(page.Locator("#day-state")).ToHaveTextAsync("none");
            Assert.Equal(Math.Round((390 - box!.Width) / 2), Math.Round(box.X));
        });
    }
}

/// <summary>A day and a range, each with the value the page holds written beside it, under the kit's own stylesheet.</summary>
public sealed partial class DatePickerPhonePage : Component
{
    private DateOnly _day;
    private UiDateRange _stay;

    protected override Component? HeadAssets => [Markup.Title["date picker on a phone"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("padding:24px")[
            P.Id("day-state")[_day == default ? "none" : Iso(_day)],
            Ui.DatePicker.Value(_day).Type(Ui.DatePickerType.Button).OnChange(day => { _day = day; }).Locale("en-US"),
            P.Id("stay-state")[_stay == default ? "none" : Iso(_stay.Start) + ".." + Iso(_stay.End)],
            Ui.DatePicker.Range.Value(_stay).Type(Ui.DatePickerType.Button).OnChange(stay => { _stay = stay; }).Locale("en-US")
        ];

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
