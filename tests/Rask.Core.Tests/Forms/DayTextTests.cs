using System.Globalization;
using Rask.Core.Forms;

namespace Rask.Core.Tests.Forms;

/// <summary>A day read from any way its reader types one, and from nothing else.</summary>
public sealed class DayTextTests
{
    private static readonly DateOnly Today = new(2026, 12, 30);

    private static string? Read(string text, string culture) =>
        DayText.Read(text, CultureInfo.GetCultureInfo(culture), Today)?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("hu-HU", "2027. 01. 05.")]
    [InlineData("hu-HU", "2027.01.05")]
    [InlineData("hu-HU", "2027-01-05")]
    [InlineData("hu-HU", "2027 1 5")]
    [InlineData("hu-HU", "2027. január 5.")]
    [InlineData("hu-HU", "20270105")]
    [InlineData("hu-HU", "27.1.5")]
    [InlineData("hu-HU", "270105")]
    [InlineData("hu-HU", "05.01.2027")]
    [InlineData("en-US", "1/5/2027")]
    [InlineData("en-US", "2027-01-05")]
    [InlineData("en-US", "01052027")]
    [InlineData("en-US", "20270105")]
    [InlineData("en-US", "010527")]
    [InlineData("en-US", "1/5/27")]
    [InlineData("en-US", "January 5, 2027")]
    [InlineData("en-GB", "5/1/2027")]
    [InlineData("en-GB", "05012027")]
    [InlineData("de-DE", "5.1.2027")]
    [InlineData("de-DE", "5. Januar 2027")]
    public void A_day_is_read_in_its_readers_order(string culture, string text) =>
        Assert.Equal("2027-01-05", Read(text, culture));

    [Theory]
    [InlineData("hu-HU", "0105")]
    [InlineData("hu-HU", "1.5")]
    [InlineData("hu-HU", "01. 05.")]
    [InlineData("en-US", "0105")]
    [InlineData("en-US", "1/5")]
    [InlineData("en-GB", "0501")]
    [InlineData("en-GB", "5/1")]
    public void A_day_with_no_year_is_this_years(string culture, string text) =>
        Assert.Equal("2026-01-05", Read(text, culture));

    [Theory]
    [InlineData("hu-HU", "2027. 02. 30.")]
    [InlineData("hu-HU", "2027. 13. 01.")]
    [InlineData("hu-HU", "2027")]
    [InlineData("hu-HU", "2027. 01.")]
    [InlineData("hu-HU", "5")]
    [InlineData("hu-HU", "0227-01-05")]
    [InlineData("hu-HU", "holnap")]
    [InlineData("hu-HU", "12:30")]
    [InlineData("hu-HU", "2027-01-05 10:30")]
    [InlineData("en-US", "13/5/2027")]
    [InlineData("en-US", "...")]
    [InlineData("en-US", "")]
    public void What_is_no_day_is_none(string culture, string text) =>
        Assert.Null(Read(text, culture));

    // Arabic digits, and a calendar that is not the Gregorian one: what a culture shows is read back in it.
    [Theory]
    [InlineData("hu-HU")]
    [InlineData("en-US")]
    [InlineData("en-GB")]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    [InlineData("ja-JP")]
    [InlineData("ar-EG")]
    [InlineData("fa-IR")]
    [InlineData("th-TH")]
    [InlineData("bg-BG")]
    [InlineData("lt-LT")]
    public void What_is_shown_is_read_back(string culture)
    {
        var day = new DateOnly(2027, 1, 5);

        var shown = DayText.Show(day, CultureInfo.GetCultureInfo(culture));

        Assert.Equal(day, DayText.Read(shown, CultureInfo.GetCultureInfo(culture), Today));
    }
}
