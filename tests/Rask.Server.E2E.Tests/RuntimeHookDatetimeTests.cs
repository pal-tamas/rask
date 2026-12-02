using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A datetime picker drawn in the browser (<c>data-rask-calendar</c> with its <c>time</c>), in a real browser, on a
///     page a session drives.
/// </summary>
/// <remarks>
///     Recorded on Flux UI's live datetime picker (2026-10-22): a day alone or a time alone is held; with both, a time
///     picked writes the value and closes the popup, and a day picked beside a chosen time writes it and leaves it open;
///     a range, typed times and a confirmation wait for Select; a range whose end is not after its start says so and
///     cannot be selected; the column's arrows walk the times. What the page hears is counted beside each value.
///     <para>
///         Two journeys over <see cref="DatetimeHookPage" />: the pickers at a desk, and the time as a field on a
///         phone. Each step starts from a document of its own (<see cref="FreshAsync" />), so the values and what the
///         page heard are the first render's again.
///     </para>
/// </remarks>
public sealed class RuntimeHookDatetimeTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static string Day(string root, string date) => root + " td[data-date='" + date + "'] button";

    private static string Time(string root, string time) => root + " [data-rask-calendar-part=times] [data-time='" + time + "']";

    private static string Listed(string root, string end, string time) =>
        root + " [data-ui-datetime-picker-time=" + end + "] [data-rask-calendar-part=time-list] [data-time='" + time + "']";

    [Fact]
    public async Task The_datetime_pickers_hold_write_and_close_as_Flux_does_and_tell_the_page_each_value_once()
    {
        await using var session = await HookSession.OpenAsync<DatetimeHookPage>(playwright, journey: nameof(RuntimeHookDatetimeTests));
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("A day alone is held and a time picked beside it is the value and closes the popup", async () =>
        {
            await page.ClickAsync("#single");

            await page.ClickAsync(Day("#single-box", "2026-01-20"));
            await page.WaitForTimeoutAsync(300);
            var held = await page.TextContentAsync("#single-heard");
            await page.ClickAsync(Time("#single-box", "10:00"));

            Assert.Equal("0", held);
            await Expect(page.Locator("#single-value")).ToHaveTextAsync("2026-01-20T10:00");
            await Expect(page.Locator("#single-heard")).ToHaveTextAsync("1");
            await Expect(page.Locator("#single-box dialog")).Not.ToBeVisibleAsync();
            await Expect(page.Locator("#single")).ToHaveTextAsync("Jan 20, 2026 at 10:00 AM");
        });

        await session.StepAsync("With a time chosen a day picked is the value at once and the popup stays", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#chosen");

            await page.ClickAsync(Day("#chosen-box", "2026-01-21"));

            await Expect(page.Locator("#chosen-value")).ToHaveTextAsync("2026-01-21T09:30");
            await Expect(page.Locator("#chosen-heard")).ToHaveTextAsync("1");
            await Expect(page.Locator("#chosen-box dialog")).ToBeVisibleAsync();
        });

        await session.StepAsync("The columns arrows walk the times and Enter picks the one in focus", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#chosen");
            await page.FocusAsync(Time("#chosen-box", "09:30"));

            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowDown");
            await page.Keyboard.PressAsync("ArrowUp");
            var walked = await page.EvaluateAsync<string>("() => document.activeElement.dataset.time");
            await page.Keyboard.PressAsync("Enter");

            Assert.Equal("10:00", walked);
            await Expect(page.Locator("#chosen-value")).ToHaveTextAsync("2026-01-15T10:00");
            await Expect(page.Locator("#chosen-box dialog")).Not.ToBeVisibleAsync();
        });

        await session.StepAsync("A range waits for Select range and cannot be selected while its end is not after its start", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#range");

            await page.ClickAsync(Day("#range-box", "2026-01-20"));
            await page.ClickAsync(Day("#range-box", "2026-01-20"));
            await page.ClickAsync("#range-box [data-ui-datetime-picker-time=start] button[role=combobox]");
            await page.ClickAsync(Listed("#range-box", "start", "10:00"));
            await page.ClickAsync("#range-box [data-ui-datetime-picker-time=end] button[role=combobox]");
            await page.ClickAsync(Listed("#range-box", "end", "09:00"));
            var crossed = (await page.IsVisibleAsync("#range-box [data-ui-datetime-picker-error]"),
                await page.IsDisabledAsync("#range-box [data-ui-datetime-picker-select]"));
            await page.ClickAsync("#range-box [data-ui-datetime-picker-time=end] button[role=combobox]");
            await page.ClickAsync(Listed("#range-box", "end", "17:00"));
            await page.WaitForTimeoutAsync(300);
            var heard = await page.TextContentAsync("#range-heard");
            await page.ClickAsync("#range-box [data-ui-datetime-picker-select]");

            Assert.Equal((true, true), crossed);
            Assert.Equal("0", heard);
            await Expect(page.Locator("#range-value")).ToHaveTextAsync("2026-01-20T10:00/2026-01-20T17:00");
            await Expect(page.Locator("#range")).ToHaveTextAsync("Jan 20, 10:00 AM – 5:00 PM");
        });

        await session.StepAsync("On the mins day the earlier times cannot be picked and the window lists no other", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#limited");

            await page.ClickAsync(Day("#limited-box", "2026-01-15"));
            var listed = await page.Locator("#limited-box [data-rask-calendar-part=times] [data-time]").CountAsync();
            var off = (await page.IsDisabledAsync(Time("#limited-box", "12:30")), await page.IsDisabledAsync(Time("#limited-box", "13:00")));
            await page.ClickAsync(Day("#limited-box", "2026-01-16"));

            Assert.Equal(17, listed);
            Assert.Equal((true, false), off);
            Assert.False(await page.IsDisabledAsync(Time("#limited-box", "09:00")));
        });

        await session.StepAsync("A typed time waits for Select", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#typed");

            await page.ClickAsync(Day("#typed-box", "2026-01-20"));
            await page.ClickAsync("#typed-box [data-rask-segment=hour]");
            await page.Keyboard.TypeAsync("0945a");
            await page.WaitForTimeoutAsync(300);
            var heard = await page.TextContentAsync("#typed-heard");
            await page.ClickAsync("#typed-box [data-ui-datetime-picker-select]");

            Assert.Equal("0", heard);
            await Expect(page.Locator("#typed-value")).ToHaveTextAsync("2026-01-20T09:45");
            await Expect(page.Locator("#typed-heard")).ToHaveTextAsync("1");
        });

        await session.StepAsync("With confirmation a whole choice waits and Escape drops it", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#confirmed");

            await page.ClickAsync(Day("#confirmed-box", "2026-01-22"));
            await page.ClickAsync(Time("#confirmed-box", "11:00"));
            var open = await page.IsVisibleAsync("#confirmed-box dialog");
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#confirmed");
            var marked = await page.Locator("#confirmed-box td[data-selected]").CountAsync();

            Assert.True(open);
            Assert.Equal(0, marked);
            Assert.Equal("0", await page.TextContentAsync("#confirmed-heard"));
        });

        await session.StepAsync("The cross in the button empties the picker without opening it", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync("#chosen [aria-label='Clear date and time']");

            Assert.False(await page.IsVisibleAsync("#chosen-box dialog"));
            await Expect(page.Locator("#chosen")).ToContainTextAsync("Select a date and time");
            await Expect(page.Locator("#chosen [aria-label='Clear date and time']")).ToBeHiddenAsync();
            Assert.Equal("BODY", await page.EvaluateAsync<string>("document.activeElement.tagName"));
            await Expect(page.Locator("#chosen-value")).ToHaveTextAsync(string.Empty);
        });

        // The theory's rows, a step each: the locale, how its button writes the moment, and the word it joins them with.
        (string Name, string Written, string? Word)[] locales =
        [
            ("french", "20 janv. 2026 à 10:00", " à "),
            ("japanese", "2026年1月20日 10:00", null),
        ];
        foreach (var (name, written, word) in locales)
        {
            await session.StepAsync("The browser joins a picked date and time as the pickers locale does: " + name, async () =>
            {
                await FreshAsync(session);
                var box = "#" + name + "-box";
                await page.ClickAsync("#" + name);

                await page.ClickAsync(Day(box, "2026-01-20"));
                await page.ClickAsync(Time(box, "10:00"));

                await Expect(page.Locator("#" + name)).ToHaveTextAsync(written);
                var grey = await page.Locator("#" + name + " [dir=auto] span").AllTextContentsAsync();
                Assert.Equal(word is null ? [] : [word], grey);
            });
        }
    }

    [Fact]
    public async Task On_a_phone_the_time_is_a_field_under_the_months_and_Select_writes_the_choice()
    {
        await using var session = await HookSession.OpenAsync<DatetimeHookPage>(
            playwright, new() { ViewportSize = new() { Width = 390, Height = 844 }, HasTouch = true }, journey: nameof(RuntimeHookDatetimeTests) + ".Phone");
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("On a phone the time is a field under the months and Select writes the choice", async () =>
        {
            await page.ClickAsync("#single");

            await page.ClickAsync(Day("#single-box", "2026-01-20"));
            await page.ClickAsync("#single-box [data-ui-datetime-picker-time=single] button[role=combobox]");
            await page.ClickAsync(Listed("#single-box", "single", "12:00"));
            var held = (await page.TextContentAsync("#single-heard"), await page.IsVisibleAsync("#single-box [data-rask-calendar-part=times]"));
            await page.ClickAsync("#single-box [data-ui-datetime-picker-select]");

            Assert.Equal(("0", false), held);
            await Expect(page.Locator("#single-value")).ToHaveTextAsync("2026-01-20T12:00");
        });
    }

    // A document of its own for the next step: about:blank first, so nothing the last step left on `window` reaches
    // it, and the page's values are the first render's again.
    private static async Task FreshAsync(HookSession session)
    {
        await session.Page.Mouse.MoveAsync(0, 0);
        await session.Page.GotoAsync("about:blank");
        await session.Page.GotoAsync(session.BaseUrl + "/");
        await session.HooksLoadedAsync();
    }
}

/// <summary>Datetime pickers whose page hears every value they take, and counts them.</summary>
public sealed partial class DatetimeHookPage : Component
{
    private static readonly DateOnly Jan15 = new(2026, 1, 15);

    private DateTime _single;
    private DateTime? _chosen = new DateTime(2026, 1, 15, 9, 30, 0);
    private UiDateTimeRange _range;
    private DateTime _limited;
    private DateTime _typed;
    private DateTime _confirmed;
    private readonly Dictionary<string, int> _heard = new(StringComparer.Ordinal);

    protected override Component? HeadAssets => [Markup.Title["datetime hook"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("padding:16px;padding-bottom:600px")[
            Box("single", Ui.DatetimePicker.Value(_single).Id("single").Locale("en-US").OpenTo(Jan15.ToDateTime(TimeOnly.MinValue)).OnChange(d => Heard("single", () => _single = d))),
            Said("single", Moment(_single)),
            Box("chosen", Ui.DatetimePicker.Value(_chosen ?? default).Id("chosen").Locale("en-US").Clearable()
                .OnChange(d => Heard("chosen", () => _chosen = d == default ? null : d))),
            Said("chosen", _chosen is { } c ? Moment(c) : string.Empty),
            Box("range", Ui.DatetimePicker.Range.Value(_range).Id("range").Locale("en-US").Months(1).OpenTo(Jan15.ToDateTime(TimeOnly.MinValue))
                .OnChange(r => Heard("range", () => _range = r))),
            Said("range", _range == default ? string.Empty : Moment(_range.Start) + "/" + Moment(_range.End)),
            Box("limited", Ui.DatetimePicker.Value(_limited).Id("limited").Locale("en-US")
                .Min(new DateTime(2026, 1, 15, 13, 0, 0)).MinTime(new TimeOnly(9, 0)).MaxTime(new TimeOnly(17, 0)).OpenTo(Jan15.ToDateTime(TimeOnly.MinValue))
                .OnChange(d => Heard("limited", () => _limited = d))),
            Box("typed", Ui.DatetimePicker.Value(_typed).Id("typed").Locale("en-US").Time(Ui.DatetimePickerTime.Input).OpenTo(Jan15.ToDateTime(TimeOnly.MinValue))
                .OnChange(d => Heard("typed", () => _typed = d))),
            Said("typed", Moment(_typed)),
            Box("confirmed", Ui.DatetimePicker.Value(_confirmed).Id("confirmed").Locale("en-US").WithConfirmation().OpenTo(Jan15.ToDateTime(TimeOnly.MinValue))
                .OnChange(d => Heard("confirmed", () => _confirmed = d))),
            Said("confirmed", Moment(_confirmed)),
            // No handler: what the button says after a pick is the browser's alone.
            Box("french", Ui.DatetimePicker.Value(default(DateTime)).Id("french").Locale("fr").OpenTo(Jan15.ToDateTime(TimeOnly.MinValue))),
            Box("japanese", Ui.DatetimePicker.Value(default(DateTime)).Id("japanese").Locale("ja").OpenTo(Jan15.ToDateTime(TimeOnly.MinValue)))
        ];

    private static Component Box(string name, Component picker) => Div.Id(name + "-box").Style("width:320px;margin-bottom:8px")[picker];

    private static string Moment(DateTime moment) =>
        moment == default ? string.Empty : moment.ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture);

    private void Heard(string name, Action take)
    {
        take();
        _heard[name] = _heard.GetValueOrDefault(name) + 1;
    }

    private Component Said(string name, string value) =>
        Div[
            Span.Id(name + "-value")[value],
            " ",
            Span.Id(name + "-heard")[_heard.GetValueOrDefault(name).ToString(CultureInfo.InvariantCulture)]
        ];
}
