using System.Globalization;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The month a <c>Ui.Calendar</c> shows is the reader's: it moves when the reader turns it or a day is set, and stays where it is when the day is
///     cleared, by a press on it or by the page. shadcn's calendar keeps the month the reader is in when its day is pressed again.
/// </summary>
public sealed class CalendarMonthTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static string Day(string date) => "#free td[data-date='" + date + "'] button";

    private static Task<string> HeadingAsync(IPage page) => page.EvaluateAsync<string>("() => document.querySelector('#free [role=status]').textContent.trim()");

    private async Task<HookSession> OpenAsync()
    {
        var session = await HookSession.OpenAsync<CalendarMonthPage>(playwright, journey: nameof(CalendarMonthTests));
        await session.HooksLoadedAsync();
        return session;
    }

    [Fact]
    public async Task The_month_shown_stays_where_the_reader_is_when_the_day_is_cleared_by_a_press()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        Assert.Equal("January 2026", await HeadingAsync(page));
        await page.ClickAsync("#free [aria-label='Next month']");
        Assert.Equal("February 2026", await HeadingAsync(page));
        await page.ClickAsync(Day("2026-02-10"));
        await Expect(page.Locator("#value")).ToHaveTextAsync("2026-02-10");
        await page.ClickAsync(Day("2026-02-10"));

        await Expect(page.Locator("#value")).ToHaveTextAsync(string.Empty);
        Assert.Equal("February 2026", await HeadingAsync(page));
    }

    [Fact]
    public async Task The_month_shown_stays_where_the_reader_is_when_the_page_clears_the_day()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        await page.ClickAsync("#free [aria-label='Next month']");
        await page.ClickAsync("#free [aria-label='Next month']");
        Assert.Equal("March 2026", await HeadingAsync(page));
        await page.ClickAsync("#clear");

        await Expect(page.Locator("#value")).ToHaveTextAsync(string.Empty);
        Assert.Equal("March 2026", await HeadingAsync(page));
    }
}

/// <summary>A calendar with no month of its own, holding a day the page can take away.</summary>
public sealed partial class CalendarMonthPage : Component
{
    private DateOnly? _day = new(2026, 1, 15);

    protected override Component? HeadAssets => Markup.Title["calendar month"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("padding:16px")[
            Div.Id("free")[Ui.Calendar.Value(_day).OnChange(day => _day = day)],
            Span.Id("value")[_day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty],
            Button.Id("clear").OnClick(() => _day = null)["clear"]
        ];
}
