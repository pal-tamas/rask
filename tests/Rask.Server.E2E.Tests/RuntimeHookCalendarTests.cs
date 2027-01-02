using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A <c>Ui.Calendar</c> in a real browser, on a page a session drives: the arrows walk the days, the paging keys and the steps page the months,
///     a day picked is what the page hears, a range's first day waits unheard and its last writes it, and the month and year are chosen from lists.
///     What the page hears is counted beside each value (<c>#…-heard</c>).
/// </summary>
/// <remarks>
///     Each step starts from a document of its own (<see cref="FreshAsync" />), so the page's values and what it heard are the first render's again.
/// </remarks>
public sealed class RuntimeHookCalendarTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static string Day(string root, string date) => root + " td[data-date='" + date + "'] button";

    private static Task<string> FocusedDayAsync(IPage page) =>
        page.EvaluateAsync<string>("() => document.activeElement.closest('td') ? document.activeElement.closest('td').dataset.date : document.activeElement.tagName");

    private static Task<string> HeadingAsync(IPage page, string root) => page.EvaluateAsync<string>("s => document.querySelector(s + ' [role=status]').textContent.trim()", root);

    [Fact]
    public async Task The_calendar_walks_pages_and_picks_in_the_browser_and_tells_the_page_what_it_was_picked()
    {
        await using var session = await HookSession.OpenAsync<CalendarHookPage>(playwright, journey: nameof(RuntimeHookCalendarTests));
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("The arrows walk days and weeks over a day that cannot be picked and the page hears nothing", async () =>
        {
            await page.FocusAsync(Day("#single", "2026-01-15"));

            var walked = new List<string>();
            foreach (var key in new[] { "ArrowRight", "ArrowDown", "ArrowLeft", "ArrowUp" })
            {
                await page.Keyboard.PressAsync(key);
                walked.Add(await FocusedDayAsync(page));
            }

            Assert.Equal(["2026-01-17", "2026-01-24", "2026-01-23", "2026-01-09"], walked);
            Assert.Equal("0", await page.GetAttributeAsync(Day("#single", "2026-01-09"), "tabindex"));
            await page.WaitForTimeoutAsync(300);
            Assert.Equal("0", await page.TextContentAsync("#single-heard"));
        });

        await session.StepAsync("An arrow past the drawn weeks takes the month with it and the focus follows", async () =>
        {
            await FreshAsync(session);
            await page.FocusAsync(Day("#single", "2026-01-15"));

            foreach (var key in new[] { "ArrowDown", "ArrowDown", "ArrowDown" })
            {
                await page.Keyboard.PressAsync(key);
            }

            Assert.Equal("2026-02-05", await FocusedDayAsync(page));
            Assert.Equal("February 2026", await HeadingAsync(page, "#single"));
        });

        await session.StepAsync("A day picked is the pages and the same day picked again clears it", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync(Day("#single", "2026-01-20"));
            await Expect(page.Locator("#single-value")).ToHaveTextAsync("2026-01-20");
            var marked = await page.GetAttributeAsync("#single td[data-date='2026-01-20']", "aria-selected");
            await page.ClickAsync(Day("#single", "2026-01-20"));

            // shadcn's calendar, which holds a day that may be none, clears a day that is pressed again.
            Assert.Equal("true", marked);
            await Expect(page.Locator("#single-value")).ToHaveTextAsync(string.Empty);
            await Expect(page.Locator("#single-heard")).ToHaveTextAsync("2");
            Assert.Equal("false", await page.GetAttributeAsync("#single td[data-date='2026-01-20']", "aria-selected"));
        });

        await session.StepAsync("A ranges first day waits unheard and the last day writes it", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync(Day("#range", "2026-01-10"));
            await page.WaitForTimeoutAsync(300);
            var heard = await page.TextContentAsync("#range-heard");
            await page.ClickAsync(Day("#range", "2026-01-14"));

            Assert.Equal("0", heard);
            await Expect(page.Locator("#range-value")).ToHaveTextAsync("2026-01-10/2026-01-14");
            await Expect(page.Locator("#range-heard")).ToHaveTextAsync("1");
        });

        await session.StepAsync("Of several days a click adds one and a second takes it out", async () =>
        {
            await FreshAsync(session);
            await page.ClickAsync(Day("#days", "2026-01-12"));
            await Expect(page.Locator("#days-value")).ToHaveTextAsync("2026-01-05,2026-01-12");
            await page.ClickAsync(Day("#days", "2026-01-05"));

            await Expect(page.Locator("#days-value")).ToHaveTextAsync("2026-01-12");
            await Expect(page.Locator("#days-heard")).ToHaveTextAsync("2");
        });

        await session.StepAsync("The month and the year are chosen from lists and page the calendar to what they name", async () =>
        {
            await FreshAsync(session);
            await page.SelectOptionAsync("#header [data-rask-calendar-part=month]", "3");
            await page.SelectOptionAsync("#header [data-rask-calendar-part=year]", "2027");

            Assert.Equal("2027-03-01", await page.GetAttributeAsync("#header td[data-date]:not([data-outside])", "data-date"));
        });
    }

    [Fact]
    public async Task The_month_shown_stays_where_the_reader_is_when_the_day_is_cleared_by_a_press()
    {
        await using var session = await OpenFreshAsync();
        var page = session.Page;

        var opened = await HeadingAsync(page, "#free");
        await page.ClickAsync("#free [aria-label='Next month']");
        Assert.Equal(("January 2026", "February 2026"), (opened, await HeadingAsync(page, "#free")));
        await page.ClickAsync(Day("#free", "2026-02-10"));
        await Expect(page.Locator("#free-value")).ToHaveTextAsync("2026-02-10");
        await page.ClickAsync(Day("#free", "2026-02-10"));
        await Expect(page.Locator("#free-value")).ToHaveTextAsync(string.Empty);
        Assert.Equal("February 2026", await HeadingAsync(page, "#free"));

    }

    private async Task<HookSession> OpenFreshAsync()
    {
        var session = await HookSession.OpenAsync<CalendarHookPage>(playwright, journey: nameof(RuntimeHookCalendarTests) + ".Month");
        await session.HooksLoadedAsync();
        return session;
    }

    // A document of its own for the next step: about:blank first, so nothing the last step left on `window` reaches
    // it, and the page's values are the first render's again.
    private static async Task FreshAsync(HookSession session)
    {
        await session.LoadAgainAsync();
        await session.HooksLoadedAsync();
    }
}

/// <summary>Calendars whose page hears every value they take, and counts them.</summary>
public sealed partial class CalendarHookPage : Component
{
    private static readonly DateOnly Jan15 = new(2026, 1, 15);

    private DateOnly? _single = Jan15;
    private DateOnly? _free = Jan15;
    private Rask.Values.DateRange? _range;
    private List<DateOnly> _days = [new(2026, 1, 5)];
    private readonly Dictionary<string, int> _heard = new(StringComparer.Ordinal);

    protected override Component? HeadAssets => Markup.Title["calendar hook"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("padding:16px")[
            Div.Id("single")[Ui.Calendar.Value(_single).Month(Jan15).Unavailable([new(2026, 1, 16)]).Max(new DateOnly(2026, 2, 20)).OnChange(d => Heard("single", () => _single = d))],
            Said("single", _single?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty),
            Div.Id("range")[Ui.Calendar.Value(_range).Month(Jan15).OnChange(r => Heard("range", () => _range = r))],
            Said("range", _range is null ? string.Empty : _range.From.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "/" + _range.To.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            Div.Id("days")[Ui.Calendar.Value(_days).Month(Jan15).OnChange(d => Heard("days", () => _days = [.. d]))],
            Said("days", string.Join(',', _days.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))),
            Div.Id("free")[Ui.Calendar.Value(_free).OnChange(d => Heard("free", () => _free = d))],
            Said("free", _free?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty),
            Div.Id("header")[Ui.Calendar.Value(Jan15).Dropdown()]
        ];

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
