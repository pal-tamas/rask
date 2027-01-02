using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     The date picker both apps put on every form: typed into by hand, with the month and the year chosen from the
///     header's lists — <c>.SelectableHeader().Trigger(Ui.DatePickerInput)</c>, bound and not live — low in a
///     1280 × 800 window. A month chosen from a list is a page like the arrows': the calendar goes to the side Flux's
///     goes to and nothing is sent; it reopens on that month; a date typed while it is shut is the one it opens on.
/// </summary>
/// <remarks>
///     One journey over one form: the single date's header paged, reopened, typed over and saved; the range above it
///     typed into, then typed years apart; and, over the page loaded again, the range picked by paging its header.
/// </remarks>
public sealed class TypedHeaderDatePickerTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Root = "[data-ui-date-picker]:has(#fulfilled)";

    private const string Popup = Root + " [popover]";

    private const string Frames = "() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => requestAnimationFrame(done))))";

    private const string Top = "s => Math.round(document.querySelector(s).getBoundingClientRect().top)";

    // The day in the middle of what the calendar shows, which names its month.
    private const string Month = "s => document.querySelector(s + ' td[data-date$=\"-15\"]:not([data-outside])').dataset.date";

    // The single date's trigger low in the window, as the apps' forms have it.
    private static Task ScrollAsync(IPage page) =>
        page.EvaluateAsync("s => window.scrollBy(0, document.querySelector(s).getBoundingClientRect().bottom - 466)", Root);

    private static async Task TypeAsync(IPage page, string digits)
    {
        await page.Locator("#fulfilled [data-rask-segment=\"year\"]").ClickAsync();
        await page.Keyboard.TypeAsync(digits);
    }

    private static async Task OpenCalendarAsync(IPage page)
    {
        await page.Locator("#fulfilled > svg").Last.ClickAsync();
        await Expect(page.Locator(Popup)).ToBeVisibleAsync();
        await page.EvaluateAsync(Frames);
    }

    private static async Task ChooseAsync(IPage page, string part, string value, string day)
    {
        await page.Locator(Popup + $" [data-rask-calendar-part={part}]").SelectOptionAsync(value);
        await Expect(page.Locator(Popup + $" td[data-date=\"{day}\"]:not([data-outside])")).ToHaveCountAsync(1);
        await page.EvaluateAsync(Frames);
    }

    [Fact]
    public async Task A_typed_date_picker_with_a_selectable_header_pages_and_opens_in_the_browser_and_saves_what_was_typed()
    {
        SocketFrames? frames = null;
        await using var session = await HookSession.OpenAsync<TypedHeaderDatePage>(
            playwright, new() { Locale = "hu-HU", ViewportSize = new() { Width = 1280, Height = 800 } },
            beforeLoad: opened =>
            {
                frames = SocketFrames.Of(opened);
                return Task.CompletedTask;
            },
            cultures: o => o.SupportedCultures.Add(Culture.Hu), journey: nameof(TypedHeaderDatePickerTests));
        await session.HooksLoadedAsync();
        var socket = frames!;
        // The socket's hello is behind what a journey counts (SocketHello).
        await socket.OpenedAsync();
        var page = session.Page;
        await ScrollAsync(page);
        var range = page.Locator("[data-ui-date-picker]").First;

        await session.StepAsync("a month and a year chosen from the header send nothing and are where it reopens", async () =>
        {
            await TypeAsync(page, "20261015");
            await OpenCalendarAsync(page);
            var opened = await page.EvaluateAsync<int>(Top, Popup);
            var sentBefore = socket.Sent;

            await ChooseAsync(page, "month", "8", "2026-08-15");
            await ChooseAsync(page, "year", "2027", "2027-08-15");
            var sentByChoosing = socket.Sent - sentBefore;
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Popup)).ToBeHiddenAsync();
            await OpenCalendarAsync(page);
            var reopened = await page.EvaluateAsync<string>(Month, Popup);

            // October has five weeks and fits under the field.
            Assert.Equal(471, opened);
            Assert.Equal(0, sentByChoosing);
            Assert.Equal("2027-08-15", reopened);
        });
        await session.StepAsync("a date typed while the calendar is shut is the one it opens on, and the typed date is saved", async () =>
        {
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator(Popup)).ToBeHiddenAsync();

            await TypeAsync(page, "20260320");
            await OpenCalendarAsync(page);
            var marked = await page.Locator(Popup + " td[data-selected]").EvaluateAllAsync<string[]>("cells => cells.map(c => c.dataset.date)");
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#save");

            Assert.Equal(["2026-03-20"], marked);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=2026-03-20");
        });
        await session.StepAsync("a range typed into its two fields is the range its calendar opens on", async () =>
        {
            await range.Locator("[data-rask-segment=\"year\"]").First.ClickAsync();
            await page.Keyboard.TypeAsync("20260803");
            await range.Locator("[data-rask-segment=\"year\"]").Nth(1).ClickAsync();
            await page.Keyboard.TypeAsync("20260807");
            await range.Locator("[data-rask-toggle] > svg").Last.ClickAsync();
            await Expect(range.Locator("[popover]")).ToBeVisibleAsync();

            await Expect(range.Locator("[popover] td[data-in-range]:not([data-outside])")).ToHaveCountAsync(5);
            await Expect(range.Locator("[popover] td[data-start]")).ToHaveAttributeAsync("data-date", "2026-08-03");
        });
        await session.StepAsync("a range typed years apart opens on its first day and marks the months between", async () =>
        {
            await page.Keyboard.PressAsync("Escape");
            await Expect(range.Locator("[popover]")).ToBeHiddenAsync();

            await range.Locator("[data-rask-segment=\"year\"]").First.ClickAsync();
            await page.Keyboard.TypeAsync("20190101");
            await range.Locator("[data-rask-segment=\"year\"]").Nth(1).ClickAsync();
            await page.Keyboard.TypeAsync("20251231");
            await range.Locator("[data-rask-toggle] > svg").Last.ClickAsync();
            await Expect(range.Locator("[popover]")).ToBeVisibleAsync();

            await Expect(range.Locator("[popover] td[data-start]")).ToHaveAttributeAsync("data-date", "2019-01-01");
            await Expect(range.Locator("[popover] td[data-date=\"2019-02-14\"]:not([data-outside])")).ToHaveAttributeAsync("data-in-range", "");
        });
        await session.StepAsync("a range years long is picked by paging the header between its two days", async () =>
        {
            // A range with nothing chosen yet: the page loaded again.
            var hello = SocketHello.Watch(page);
            await page.ReloadAsync();
            await session.HooksLoadedAsync();
            await hello.SentAsync();
            await ScrollAsync(page);
            var popup = range.Locator("[popover]");
            await range.Locator("[data-rask-toggle] > svg").Last.ClickAsync();
            await Expect(popup).ToBeVisibleAsync();

            await popup.Locator("[data-rask-calendar-part=year]").SelectOptionAsync("2021");
            await popup.Locator("[data-rask-calendar-part=month]").SelectOptionAsync("3");
            await popup.Locator("td[data-date=\"2021-03-10\"]:not([data-outside]) button").ClickAsync();
            await popup.Locator("[data-rask-calendar-part=year]").SelectOptionAsync("2025");
            await popup.Locator("[data-rask-calendar-part=month]").SelectOptionAsync("11");
            await popup.Locator("td[data-date=\"2025-11-20\"]:not([data-outside]) button").ClickAsync();

            var years = range.Locator("[data-rask-segment=\"year\"]");
            await Expect(years.First).ToHaveValueAsync("2021");
            await Expect(range.Locator("[data-rask-segment=\"month\"]").First).ToHaveValueAsync("03");
            await Expect(years.Nth(1)).ToHaveValueAsync("2025");
            await Expect(range.Locator("[data-rask-segment=\"day\"]").Nth(1)).ToHaveValueAsync("20");
        });
    }
}

/// <summary>A form with the apps' date pickers: one low in the window, and a range typed into two fields above it.</summary>
public sealed partial class TypedHeaderDatePage : Component
{
    private readonly Delivery _delivery = new();
    private string _saved = "";

    protected override Component? HeadAssets => [Markup.Title["typed header date"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() =>
    [
        P.Id("saved")[$"saved={_saved}"],
        Form.Model(_delivery).OnSubmit(d => _saved = d.Fulfilled?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "")[
            Ui.DatePicker.Range.Bind(() => _delivery.Stay).Locale("hu").SelectableHeader().Id("stay").Label("Időszak")
                .Trigger(Div[Ui.DatePickerInput, Ui.DatePickerInput]),
            Div.Style("height:900px"),
            Ui.DatePicker.Bind(() => _delivery.Fulfilled).Locale("hu").Clearable(true).SelectableHeader().Id("fulfilled")
                .Label("Teljesítve").Trigger(Ui.DatePickerInput),
            Ui.Button.Submit.Id("save")["Mentés"]
        ],
        Div.Style("height:2000px")
    ];

    private sealed class Delivery
    {
        public DateOnly? Fulfilled { get; set; }

        public UiDateRange Stay { get; set; }
    }
}
