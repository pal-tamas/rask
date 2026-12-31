using System.Globalization;
using System.Text.Json;
using Rask.Testing;
using Rask.Values;

namespace UiTests;

public sealed class Booking
{
    public DateOnly Day { get; set; } = new(2026, 11, 12);

    public DateOnly? Left { get; set; }

    public DateRange? Stay { get; set; }

    public List<DateOnly> Off { get; set; } = [];
}

public sealed partial class CalendarTests : ComponentTest
{
    private const string Field = "input[type=\"hidden\"]";

    private readonly Booking _booking = new();

    // What rask-calendar.ts writes into the calendar's one field once the reader has chosen.
    private static Task Announce(Rendered page, string text) => page.On(Field).Raise("change", "{\"value\":" + JsonSerializer.Serialize(text) + "}");

    [Fact]
    public void It_opens_on_the_chosen_days_month_and_marks_the_day()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Day));

        var chosen = Assert.Single(page.FindAll("td[data-selected]"));
        Assert.Equal("2026-11-12", chosen.Attribute("data-date"));
        Assert.Equal("true", chosen.Attribute("aria-selected"));
    }

    [Fact]
    public void A_month_the_page_says_is_the_one_it_opens_on_whatever_is_chosen()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Day).Month(new DateOnly(2027, 3, 20)));

        Assert.Empty(page.FindAll("td[data-selected]"));
        Assert.Single(page.FindAll("td[data-date=\"2027-03-20\"]"));
    }

    [Fact]
    public async Task What_the_page_draws_in_a_day_is_drawn_for_the_month_shown_and_for_the_one_turned_to()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Day).DayButton(day => Ui.CalendarDayButton.Class("own")[$"{day.Day}", Span["$" + (100 + day.Month)]]));
        var shown = page.Find("td[data-date=\"2026-11-12\"] button");
        var around = page.FindAll("td[data-outside] button")[0];

        await page.On("input[data-rask-calendar-part=\"turned\"]").Raise("change", "{\"value\":\"2027-01-01\"}");

        Assert.Equal("12$111", shown.TextContent);
        Assert.DoesNotContain("$", around.TextContent, StringComparison.Ordinal);
        var asked = page.Find("[data-rask-calendar-part=\"days\"] [data-day=\"2027-01-31\"]");
        Assert.Equal("31$101", asked.TextContent);
        Assert.EndsWith(" own", asked.Attribute("class"), StringComparison.Ordinal);
    }

    [Fact]
    public void A_day_has_the_classes_shadcns_day_button_has()
    {
        var page = Render(() => Fragment[Ui.Calendar.Bind(() => _booking.Day), Div.Id("alone")[Ui.CalendarDayButton["1"]]]);

        Assert.Equal(page.Find("#alone button").Attribute("class"), page.FindAll("td button")[0].Attribute("class"));
    }

    [Fact]
    public async Task A_day_announced_is_written()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Left));

        await Announce(page, "2026-11-20");

        Assert.Equal(new DateOnly(2026, 11, 20), _booking.Left);
    }

    [Fact]
    public async Task A_day_outside_the_limits_or_no_day_at_all_writes_nothing()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Left).Min(new DateOnly(2026, 11, 10)).Unavailable([new DateOnly(2026, 11, 15)]));

        await Announce(page, "2026-11-09");
        await Announce(page, "2026-11-15");
        await Announce(page, "tomorrow");

        Assert.Null(_booking.Left);
    }

    [Fact]
    public async Task A_range_member_takes_both_ends()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Stay).NumberOfMonths(2));

        await Announce(page, "2026-11-20/2026-12-02");

        Assert.Equal(DateRange.Create(new DateOnly(2026, 11, 20), new DateOnly(2026, 12, 2)), _booking.Stay);
        Assert.Equal(2, page.FindAll("[role=\"grid\"]").Count);
    }

    [Fact]
    public async Task A_collection_takes_several_days()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Off));

        await Announce(page, "2026-11-20,2026-11-22");

        Assert.Equal([new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 22)], _booking.Off);
    }

    [Theory]
    [InlineData("hu-HU", "2026. november", "hétfő")]
    [InlineData("en-US", "November 2026", "Sunday")]
    public void The_names_and_the_first_day_of_the_week_are_the_cultures(string culture, string month, string firstDay)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            var page = Render(() => Ui.Calendar.Bind(() => _booking.Day));

            Assert.Equal(month, page.TextOf("[role=\"status\"]"));
            Assert.Equal(firstDay, page.FindAll("th")[0].Attribute("aria-label"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public void A_far_day_is_reached_by_lists_of_months_and_years()
    {
        var page = Render(() => Ui.Calendar.Bind(() => _booking.Day).Dropdown());

        Assert.Equal(2, page.FindAll("select").Count);
        Assert.Equal(12, page.FindAll("select[data-rask-calendar-part=\"month\"] option").Count);
    }
}
