using System.Text.RegularExpressions;
using Rask.Site.Features.UiDocs;
using Rask.Site.Tests.Infrastructure;

namespace Rask.Site.Tests.Pages;

/// <summary>The datetime-picker page as a publish writes it: the same bytes whatever the minute.</summary>
public sealed class UiDatetimePickerPublishTests
{
    // A time list starts on the last time not after now, so a list that is not told where to open moves its start (and
    // the rows around it) with the clock — every picker on the page names where its list opens, whatever its interval (a clock an hour apart moves any list up to 60 minutes).
    private static readonly Regex Options = new("<button[^>]*role=\"option\"[^>]*>", RegexOptions.Compiled);

    private static async Task<List<string>> TimesAt(DateTimeOffset at)
    {
        using var clock = Clock.Fake(at: at);
        var html = await SiteDocument.At(UiDocsCatalog.DatetimePicker.Path);

        return Options.Matches(html).Select(m => m.Value).ToList();
    }

    [Fact]
    public async Task The_times_of_the_datetime_picker_page_do_not_depend_on_the_minute_it_is_published()
    {
        var early = await TimesAt(new DateTimeOffset(2026, 10, 12, 10, 7, 0, TimeSpan.Zero));
        var later = await TimesAt(new DateTimeOffset(2026, 10, 12, 11, 52, 0, TimeSpan.Zero));

        Assert.NotEmpty(early);
        Assert.Equal(early, later);
    }
}
